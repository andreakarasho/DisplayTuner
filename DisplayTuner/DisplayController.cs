using System.IO;
using static DisplayTuner.Lang;

namespace DisplayTuner;

/// <summary>Valori di uno schermo prima delle nostre modifiche.</summary>
sealed record OriginalState
{
    public ushort[] Ramp { get; init; } = [];
    public int? Vibrance { get; init; }
    public uint? Sharpness { get; init; }
}

sealed class Display
{
    public required string Id { get; init; }
    public required string DeviceName { get; init; }
    public required IntPtr Handle { get; init; }
    public required int Number { get; init; }
    public required bool Primary { get; init; }
    public required OriginalState Original { get; set; }
    public Nvidia.Vibrance? Vibrance { get; init; }
    public Nvidia.ColorSpace? ColorSpace { get; init; }
    public uint? MaxSharpness { get; set; }

    // Ultimi valori scritti: null = da riscrivere
    public ushort[]? RampReadBack;
    public int? VibranceLevel;
    public ColorFilter? Filter;
    public uint? SharpnessLevel;

    public override string ToString() => T("Schermo", "Display") + $" {Number}" + (Primary ? T(" (principale)", " (main)") : "");
}

/// <summary>
/// Applica le regolazioni agli schermi e ripristina gli originali. Gli originali stanno anche su disco finché
/// non vengono ripristinati: dopo un crash l'app non deve scambiare i propri valori per quelli dell'utente.
/// </summary>
sealed class DisplayController
{
    private readonly string _recoveryPath;
    private readonly Dictionary<string, OriginalState> _originals;
    private readonly HashSet<string> _crashed;
    private readonly HashSet<string> _filtered; // schermi di cui abbiamo toccato la matrice colore
    private readonly Dictionary<string, Nvidia.ColorSpace?> _colorSpaces = [];
    private Task _sharpnessQueue = Task.CompletedTask;

    public IReadOnlyList<Display> Displays { get; private set; } = [];

    public DisplayController(string? recoveryPath = null)
    {
        _recoveryPath = recoveryPath ?? Path.Combine(JsonFile.Folder, "recovery.json");
        _originals = JsonFile.Load<Dictionary<string, OriginalState>>(_recoveryPath) ?? [];
        foreach (var (id, state) in _originals.ToList())
            if (state?.Ramp is not { Length: ColorMath.Size * 3 }) _originals.Remove(id);
        _crashed = [.. _originals.Keys];
        _filtered = [.. _crashed];
    }

    /// <summary>Rilegge gli schermi collegati. Da chiamare all'avvio e quando cambiano.</summary>
    public void Refresh()
    {
        Displays = [.. Screens.All().Select((screen, index) =>
        {
            var vibrance = Nvidia.ReadVibrance(screen.DeviceName);
            if (!_colorSpaces.TryGetValue(screen.Id, out var colorSpace))
            {
                colorSpace = Nvidia.ReadColorSpace(screen.DeviceName);
                // Dopo un crash la matrice letta è la nostra: l'originale è quella spenta.
                if (colorSpace != null && _crashed.Contains(screen.Id)) colorSpace = Nvidia.MatrixColorSpace(null);
                _colorSpaces[screen.Id] = colorSpace;
            }
            if (!_originals.TryGetValue(screen.Id, out var original))
                _originals[screen.Id] = original = new()
                {
                    Ramp = GammaRamp.Read(screen.DeviceName) ?? ColorMath.IdentityRamp(),
                    Vibrance = vibrance?.Current,
                };
            return new Display
            {
                Id = screen.Id, DeviceName = screen.DeviceName, Handle = screen.Handle,
                Number = index + 1, Primary = screen.Primary,
                Original = original, Vibrance = vibrance, ColorSpace = colorSpace,
                // Se non l'abbiamo mai toccata non va riscritta: potrebbe averla impostata un altro programma.
                Filter = _filtered.Contains(screen.Id) ? null : ColorFilter.None,
            };
        })];
        SaveOriginals();
    }

    /// <summary>Chiede ai monitor se supportano la nitidezza. Lento, quindi separato da Refresh.</summary>
    public async Task ProbeSharpnessAsync()
    {
        foreach (var display in Displays)
        {
            (uint Current, uint Max)? sharpness = null;
            await Enqueue(() => sharpness = MonitorSharpness.Read(display.Handle));
            if (sharpness is not { } value) continue;
            display.Original = _originals[display.Id] = _originals[display.Id] with
            {
                Sharpness = _originals[display.Id].Sharpness ?? value.Current,
            };
            SaveOriginals(); // prima di rendere modificabile la nitidezza
            display.SharpnessLevel = value.Current;
            display.MaxSharpness = value.Max;
        }
    }

    /// <summary>Restituisce quanta parte della regolazione gamma è stata accettata da Windows (0..1).</summary>
    public double Apply(Display display, ColorSettings s, EyeCare eye)
    {
        var applied = GammaRamp.Write(display.DeviceName, ColorMath.BuildRamp(s, eye, display.Original.Ramp));
        display.RampReadBack = GammaRamp.Read(display.DeviceName);

        if (display.Vibrance is { } range)
        {
            var origin = display.Original.Vibrance ?? range.Default;
            var level = origin + (int)Math.Round(s.Vibrance / 100 * (s.Vibrance > 0 ? range.Max - origin : origin - range.Min));
            if (level != display.VibranceLevel && Nvidia.WriteVibrance(display.DeviceName, level)) display.VibranceLevel = level;
        }

        if (display.ColorSpace is { } colorSpace && s.Filter != display.Filter)
        {
            var target = s.Filter == ColorFilter.None ? colorSpace : Nvidia.MatrixColorSpace(ColorMath.FilterMatrix(s.Filter));
            _filtered.Add(display.Id);
            if (Nvidia.WriteColorSpace(display.DeviceName, target)) display.Filter = s.Filter;
        }

        if (display is { MaxSharpness: { } max, Original.Sharpness: { } original })
        {
            var level = s.Sharpness is { } percent ? (uint)Math.Round(percent / 100 * max) : original;
            if (level != display.SharpnessLevel)
            {
                display.SharpnessLevel = level;
                Enqueue(() =>
                {
                    // Trascinando il cursore si accodano molti valori: conta solo l'ultimo.
                    if (display.SharpnessLevel == level) MonitorSharpness.Write(display.Handle, level);
                });
            }
        }
        return applied;
    }

    /// <summary>Vero se un gioco o Windows ha sostituito la nostra rampa.</summary>
    public static bool WasOverwritten(Display display) =>
        display.RampReadBack is { } expected && GammaRamp.Read(display.DeviceName) is { } actual && !actual.SequenceEqual(expected);

    /// <summary>Rimette tutto com'era e aspetta che i monitor abbiano ricevuto i comandi.</summary>
    public void RestoreAll()
    {
        foreach (var display in Displays)
        {
            Apply(display, new(), new());
            // Monitor non ancora interrogato: la sua nitidezza resta da ripristinare al prossimo avvio.
            if (display.MaxSharpness != null || display.Original.Sharpness == null) _originals.Remove(display.Id);
        }
        _sharpnessQueue.Wait(TimeSpan.FromSeconds(3));
        SaveOriginals();
    }

    private Task Enqueue(Action action) => _sharpnessQueue = _sharpnessQueue.ContinueWith(_ => action(), TaskScheduler.Default);

    // Gli schermi scollegati prima del ripristino restano nel file e si sistemano quando tornano.
    private void SaveOriginals()
    {
        if (_originals.Count > 0) JsonFile.Save(_recoveryPath, _originals);
        else if (File.Exists(_recoveryPath)) File.Delete(_recoveryPath);
    }
}
