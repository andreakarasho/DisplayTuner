using System.IO;
using static DisplayTuner.Lang;

namespace DisplayTuner;

sealed record Preset(string Name, ColorSettings Settings, Hotkey? Hotkey = null);

/// <summary>Quando il programma Exe è in esecuzione si applica il preset indicato.</summary>
sealed record GameProfile(string Exe, string Preset);

sealed class AppSettings
{
    public Dictionary<string, ColorSettings> Monitors { get; set; } = [];
    public List<Preset> Presets { get; set; } = [.. DefaultPresets];
    public List<GameProfile> Profiles { get; set; } = [];
    public EyeCare EyeCare { get; set; } = new();
    public bool AllDisplays { get; set; } = true;
    public Language Language { get; set; }

    private static readonly string DefaultPath = Path.Combine(JsonFile.Folder, "settings.json");

    // Nella lingua del primo avvio: poi i nomi appartengono all'utente e i profili vi fanno riferimento.
    private static Preset[] DefaultPresets =>
    [
        new(T("Neutro", "Neutral"), new()),
        new(T("Contrasto alto", "High contrast"), new() { Contrast = 30, BlackPoint = 12, Highlights = 15, Vibrance = 10 }),
        new(T("Tono caldo", "Warm tone"), new() { Temperature = 5200, Gamma = 1.05, Vibrance = 10 }),
        new(T("Tono freddo", "Cool tone"), new() { Temperature = 7800, Contrast = 8 }),
        new(T("Vivido", "Vivid"), new() { Vibrance = 45, Contrast = 12 }),
        new(T("Bosco", "Forest"), new() { Gamma = 1.25, Shadows = 40, Green = 94, Vibrance = 25 }),
        new(T("Colori accesi", "Bold colors"), new() { Vibrance = 70, Exposure = 5 }),
        new(T("Visione al buio", "Dark vision"), new() { Gamma = 1.6, Shadows = 60, BlackPoint = -5, Vibrance = 15 }),
    ];

    public static AppSettings Load(string? path = null)
    {
        var s = JsonFile.Load<AppSettings>(path ?? DefaultPath) ?? new();
        s.Monitors = (s.Monitors ?? []).Where(m => m.Value is not null).ToDictionary(m => m.Key, m => m.Value.Sanitized());
        s.Presets = [.. (s.Presets ?? []).Where(IsUsable).DistinctBy(p => p.Name)
            .Select(p => p with { Settings = p.Settings.Sanitized(), Hotkey = p.Hotkey is { IsValid: true } ? p.Hotkey : null })];
        s.Profiles = [.. (s.Profiles ?? []).Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Exe) && s.Presets.Any(x => x.Name == p.Preset))];
        s.EyeCare = (s.EyeCare ?? new()).Sanitized();
        return s;
    }

    public void Save(string? path = null) => JsonFile.Save(path ?? DefaultPath, this);

    /// <summary>Legge un preset ricevuto da altri: senza scorciatoia e con un nome libero.</summary>
    public Preset? Import(string path)
    {
        var preset = JsonFile.Parse<Preset>(path);
        if (!IsUsable(preset)) return null;
        var name = preset!.Name;
        for (var n = 2; Presets.Any(p => p.Name == name); n++) name = $"{preset.Name} ({n})";
        preset = new(name, preset.Settings.Sanitized());
        Presets.Add(preset);
        return preset;
    }

    private static bool IsUsable(Preset? p) => p is { Settings: not null } && !string.IsNullOrWhiteSpace(p.Name);
}
