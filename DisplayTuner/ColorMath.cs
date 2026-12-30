namespace DisplayTuner;

/// <summary>Calcoli puri: dalle regolazioni alla tabella gamma e alla matrice colore.</summary>
public static class ColorMath
{
    public const int Size = 256;

    /// <summary>768 valori: 256 per il rosso, poi verde, poi blu.</summary>
    public static ushort[] IdentityRamp() =>
        [.. Enumerable.Range(0, Size * 3).Select(i => (ushort)(i % Size * 257))];

    /// <summary>La rampa passa attraverso quella originale, così la calibrazione dello schermo resta valida.</summary>
    public static ushort[] BuildRamp(ColorSettings s, EyeCare eye, ushort[] original)
    {
        var curve = Interpolator(s.Curve);
        var gains = Gains(s, eye);
        var dim = 1 - eye.Dim / 100;
        var output = new double[Size * 3];

        for (var i = 0; i < Size; i++)
        {
            var v = Tone(curve(i / 255.0), s);
            for (var c = 0; c < 3; c++) output[c * Size + i] = Math.Clamp(v * gains[c], 0, 1) * dim;
        }

        // Combinazioni estreme renderebbero lo schermo nero o uniforme, e l'app stessa illeggibile.
        var readable = Enumerable.Range(0, 3)
            .Any(c => Math.Abs(output[c * Size + 255] - output[c * Size]) >= 0.15);
        if (!readable)
            for (var i = 0; i < output.Length; i++) output[i] = i % Size / 255.0 * 0.2;

        var ramp = new ushort[Size * 3];
        for (var i = 0; i < ramp.Length; i++) ramp[i] = Sample(original, i / Size, output[i]);
        return ramp;
    }

    private static double Tone(double v, ColorSettings s)
    {
        v = Math.Clamp(v * Math.Pow(2, s.Exposure / 100), 0, 1);

        // I coefficienti sono i massimi che mantengono la curva crescente (derivata >= 0 su 0..1).
        v += s.Shadows / 100 * (s.Shadows > 0 ? 2 : 1) * v * (1 - v) * (1 - v);
        v += s.Highlights / 100 * (s.Highlights > 0 ? 1 : 2) * v * v * (1 - v);

        v = 0.5 + (v - 0.5) * Math.Pow(2, s.Contrast / 100) + s.Brightness / 100 * 0.25;

        var black = Math.Abs(s.BlackPoint) / 100 * 0.25;
        v = s.BlackPoint > 0 ? (v - black) / (1 - black) : black + v * (1 - black);

        return Math.Pow(Math.Clamp(v, 0, 1), 1 / s.Gamma);
    }

    private static double[] Gains(ColorSettings s, EyeCare eye)
    {
        var temperature = TemperatureGains(s.Temperature);
        var night = TemperatureGains(eye.Mode switch { NightMode.Night => 3400, NightMode.SoftWhite => 5000, _ => 6500 });
        var tint = Math.Abs(s.Tint) / 100 * 0.3;
        double[] tints = s.Tint > 0 ? [1, 1 - tint, 1] : [1 - tint, 1, 1 - tint];
        double[] channels = [s.Red / 100, s.Green / 100, s.Blue / 100];
        return [.. Enumerable.Range(0, 3).Select(c => temperature[c] * night[c] * tints[c] * channels[c])];
    }

    /// <summary>Moltiplicatori RGB per una temperatura: 6500K è neutro, nessun canale supera 1.</summary>
    public static double[] TemperatureGains(double kelvin)
    {
        var white = BlackBody(6500);
        var gains = BlackBody(kelvin).Zip(white, (a, b) => a / b).ToArray();
        var max = gains.Max();
        return [.. gains.Select(g => g / max)];
    }

    // Approssimazione del corpo nero di Tanner Helland, valida da 1000 a 40000 K.
    private static double[] BlackBody(double kelvin)
    {
        var t = kelvin / 100;
        var r = t <= 66 ? 255 : 329.698727446 * Math.Pow(t - 60, -0.1332047592);
        var g = t <= 66 ? 99.4708025861 * Math.Log(t) - 161.1195681661 : 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
        var b = t >= 66 ? 255 : t <= 19 ? 0 : 138.5177312231 * Math.Log(t - 10) - 305.0447927307;
        return [Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255)];
    }

    /// <summary>Interpolazione cubica monotona: passa per i punti senza creare gobbe tra l'uno e l'altro.</summary>
    public static Func<double, double> Interpolator(IReadOnlyList<CurvePoint> p)
    {
        var n = p.Count;
        var slope = new double[n - 1];
        for (var i = 0; i < n - 1; i++) slope[i] = (p[i + 1].Y - p[i].Y) / (p[i + 1].X - p[i].X);

        var tangent = new double[n];
        tangent[0] = slope[0];
        tangent[n - 1] = slope[n - 2];
        for (var i = 1; i < n - 1; i++)
            tangent[i] = slope[i - 1] * slope[i] <= 0 ? 0 : 2 * slope[i - 1] * slope[i] / (slope[i - 1] + slope[i]);

        return x =>
        {
            var i = 0;
            while (i < n - 2 && x > p[i + 1].X) i++;
            var h = p[i + 1].X - p[i].X;
            var t = (x - p[i].X) / h;
            double t2 = t * t, t3 = t2 * t;
            return (2 * t3 - 3 * t2 + 1) * p[i].Y + (t3 - 2 * t2 + t) * h * tangent[i]
                 + (3 * t2 - 2 * t3) * p[i + 1].Y + (t3 - t2) * h * tangent[i + 1];
        };
    }

    private static ushort Sample(ushort[] ramp, int channel, double v)
    {
        var position = v * 255;
        var low = (int)position;
        var high = Math.Min(low + 1, 255);
        double a = ramp[channel * Size + low], b = ramp[channel * Size + high];
        return (ushort)Math.Round(a + (b - a) * (position - low));
    }

    public static ushort[] Blend(ushort[] from, ushort[] to, double amount) =>
        [.. from.Zip(to, (a, b) => (ushort)Math.Round(a + (b - a) * amount))];

    /// <summary>Matrice 3x3 (per righe) in RGB lineare, oppure null se il filtro è spento.</summary>
    public static double[]? FilterMatrix(ColorFilter filter) => filter switch
    {
        ColorFilter.BlackWhite => [0.2126, 0.7152, 0.0722, 0.2126, 0.7152, 0.0722, 0.2126, 0.7152, 0.0722],
        ColorFilter.Protanopia => Daltonize(
            [0.152286, 1.052583, -0.204868, 0.114503, 0.786281, 0.099216, -0.003882, -0.048116, 1.051998],
            [0, 0, 0, 0.7, 1, 0, 0.7, 0, 1]),
        ColorFilter.Deuteranopia => Daltonize(
            [0.367322, 0.860646, -0.227968, 0.280085, 0.672501, 0.047413, -0.011820, 0.042940, 0.968881],
            [0, 0, 0, 0.7, 1, 0, 0.7, 0, 1]),
        ColorFilter.Tritanopia => Daltonize(
            [1.255528, -0.076749, -0.178779, -0.078411, 0.930809, 0.147602, 0.004733, 0.691367, 0.303900],
            [1, 0, 0.7, 0, 1, 0.7, 0, 0, 0]),
        _ => null,
    };

    /// <summary>
    /// Sposta sui canali visibili ciò che l'occhio perde: I + shift * (I - simulazione).
    /// Le simulazioni sono quelle di Machado et al. (2009), severità massima.
    /// </summary>
    private static double[] Daltonize(double[] simulation, double[] shift)
    {
        var result = new double[9];
        for (var r = 0; r < 3; r++)
            for (var c = 0; c < 3; c++)
            {
                result[r * 3 + c] = r == c ? 1 : 0;
                for (var k = 0; k < 3; k++)
                    result[r * 3 + c] += shift[r * 3 + k] * ((k == c ? 1 : 0) - simulation[k * 3 + c]);
            }
        return result;
    }
}
