using DisplayTuner;

Lang.Choice = Language.Italian; // i test usano i nomi italiani dei preset, qualunque sia la lingua di Windows

var failures = 0;
void Check(string name, bool ok)
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}");
    if (!ok) failures++;
}

if (args is ["hw"]) { Hardware.Run(Check); return failures; }

var identity = ColorMath.IdentityRamp();
var calibrated = identity.Select((v, i) => (ushort)(v * (i < 256 ? 0.9 : 1))).ToArray();
ushort[] Ramp(ColorSettings s, EyeCare? e = null) => ColorMath.BuildRamp(s, e ?? new(), identity);
bool Rising(ushort[] r) => Enumerable.Range(0, 768).All(i => i % 256 == 0 || r[i] >= r[i - 1]);

// Motore colore
Check("neutro = originale", Ramp(new()).SequenceEqual(identity));
Check("neutro conserva la calibrazione", ColorMath.BuildRamp(new(), new(), calibrated).SequenceEqual(calibrated));
Check("gamma 2 schiarisce i mezzitoni", Ramp(new() { Gamma = 2 })[64] > identity[64] * 1.5);
Check("gamma 2 lascia nero e bianco", Ramp(new() { Gamma = 2 }) is var g2 && g2[0] == 0 && g2[255] == 65535);
Check("ombre schiariscono i toni scuri più dei chiari", Ramp(new() { Shadows = 100 }) is var sh
    && sh[64] - identity[64] > 3 * (sh[210] - identity[210]));
Check("caldo riduce il blu, freddo il rosso", Ramp(new() { Temperature = 3000 })[767] < 40000
    && Ramp(new() { Temperature = 10000 })[255] < 60000);
Check("6500K è neutro", ColorMath.TemperatureGains(6500).All(g => Math.Abs(g - 1) < 1e-9));
Check("attenuazione 80% porta il bianco al 20%", Math.Abs(Ramp(new(), new() { Dim = 80 })[255] / 65535.0 - 0.2) < 0.001);

var rng = new Random(1);
double R(double lo, double hi) => rng.Next(4) == 0 ? (rng.Next(2) == 0 ? lo : hi) : lo + rng.NextDouble() * (hi - lo);
bool rising = true, visible = true;
for (var n = 0; n < 5000; n++)
{
    var s = new ColorSettings
    {
        Gamma = R(0.3, 4), Exposure = R(-100, 100), Brightness = R(-100, 100), Contrast = R(-100, 100),
        BlackPoint = R(-100, 100), Shadows = R(-100, 100), Highlights = R(-100, 100), Tint = R(-100, 100),
        Temperature = R(1000, 10000), Red = R(50, 150), Green = R(50, 150), Blue = R(50, 150),
        Curve = new ColorSettings { Curve = [new(0, 0), new(R(0.1, 0.9), 0.5), new(1, 1)] }.Sanitized().Curve,
    };
    var r = Ramp(s, new() { Mode = (NightMode)rng.Next(3), Dim = R(0, 80) });
    rising &= Rising(r);
    visible &= Enumerable.Range(0, 3).Any(c => r[c * 256 + 255] - r[c * 256] > 0.14 * 65535);
}
Check("5000 combinazioni: rampa sempre crescente", rising);
Check("5000 combinazioni: schermo mai nero o uniforme", visible);
Check("curva piatta a zero resta leggibile", Ramp(new() { Curve = [new(0, 0), new(1, 0)] })[255] > 10000);

var bump = ColorMath.Interpolator([new(0, 0), new(0.4, 0.8), new(0.5, 0.8), new(1, 1)]);
Check("la curva passa per i punti e non fa gobbe", Math.Abs(bump(0.4) - 0.8) < 1e-9 && Math.Abs(bump(0.45) - 0.8) < 1e-9);

foreach (var f in Enum.GetValues<ColorFilter>().Skip(1))
    Check($"filtro {f} conserva i grigi", ColorMath.FilterMatrix(f)!.Chunk(3).All(row => Math.Abs(row.Sum() - 1) < 1e-4));

var bad = new ColorSettings { Gamma = 0, Red = 9999, Filter = (ColorFilter)42, Curve = [new(0.5, 9), new(0.5, 1)] }.Sanitized();
Check("valori fuori limite corretti", bad is { Gamma: 0.3, Red: 150, Filter: ColorFilter.None } && bad.Curve.Count == 2 && bad.Curve[1].X == 1);

StateTests.Run(Check);

Console.WriteLine(failures == 0 ? "TUTTO OK" : $"{failures} FALLITI");
return failures;
