namespace DisplayTuner;

public enum ColorFilter { None, BlackWhite, Protanopia, Deuteranopia, Tritanopia }

public enum NightMode { Off, SoftWhite, Night }

public sealed record CurvePoint(double X, double Y);

/// <summary>Regolazioni di uno schermo. I valori predefiniti lasciano l'immagine com'è.</summary>
public sealed record ColorSettings
{
    public static readonly IReadOnlyList<CurvePoint> StraightCurve = [new(0, 0), new(1, 1)];

    public double Gamma { get; init; } = 1;           // 0.3 .. 4
    public double Exposure { get; init; }             // -100 .. 100, come tutti quelli senza nota
    public double Brightness { get; init; }
    public double Contrast { get; init; }
    public double BlackPoint { get; init; }
    public double Shadows { get; init; }
    public double Highlights { get; init; }
    public double Tint { get; init; }                 // negativo = verde, positivo = magenta
    public double Temperature { get; init; } = 6500;  // 1000 .. 10000 K
    public double Red { get; init; } = 100;           // 50 .. 150 %
    public double Green { get; init; } = 100;
    public double Blue { get; init; } = 100;
    public double Vibrance { get; init; }
    public ColorFilter Filter { get; init; }
    public double? Sharpness { get; init; }           // 0 .. 100 %, null = lascia il valore del monitor
    public IReadOnlyList<CurvePoint> Curve { get; init; } = StraightCurve;

    /// <summary>Riporta nei limiti i valori letti da file modificabili o ricevuti da altri.</summary>
    public ColorSettings Sanitized() => this with
    {
        Gamma = Math.Clamp(Gamma, 0.3, 4),
        Exposure = Percent(Exposure),
        Brightness = Percent(Brightness),
        Contrast = Percent(Contrast),
        BlackPoint = Percent(BlackPoint),
        Shadows = Percent(Shadows),
        Highlights = Percent(Highlights),
        Tint = Percent(Tint),
        Temperature = Math.Clamp(Temperature, 1000, 10000),
        Red = Math.Clamp(Red, 50, 150),
        Green = Math.Clamp(Green, 50, 150),
        Blue = Math.Clamp(Blue, 50, 150),
        Vibrance = Percent(Vibrance),
        Filter = Enum.IsDefined(Filter) ? Filter : ColorFilter.None,
        Sharpness = Sharpness is { } s ? Math.Clamp(s, 0, 100) : null,
        Curve = SanitizeCurve(Curve),
    };

    private static double Percent(double v) => Math.Clamp(v, -100, 100);

    private static IReadOnlyList<CurvePoint> SanitizeCurve(IReadOnlyList<CurvePoint>? curve)
    {
        var points = (curve ?? []).Where(p => p is not null)
            .Select(p => new CurvePoint(Math.Clamp(p.X, 0, 1), Math.Clamp(p.Y, 0, 1)))
            .DistinctBy(p => Math.Round(p.X, 3)).OrderBy(p => p.X).Take(32).ToList();
        if (points.Count < 2) return StraightCurve;
        points[0] = points[0] with { X = 0 };
        points[^1] = points[^1] with { X = 1 };
        return points;
    }
}

/// <summary>Riposo occhi: si somma a qualsiasi regolazione, su tutti gli schermi.</summary>
public sealed record EyeCare
{
    public NightMode Mode { get; init; }
    public double Dim { get; init; }                  // 0 .. 80 %

    public EyeCare Sanitized() => new()
    {
        Mode = Enum.IsDefined(Mode) ? Mode : NightMode.Off,
        Dim = Math.Clamp(Dim, 0, 80),
    };
}
