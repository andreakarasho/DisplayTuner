namespace DisplayTuner;

/// <summary>
/// Regolazioni attive. Un profilo le sostituisce finché il gioco è aperto; alla chiusura torna lo stato di prima,
/// anche se nel frattempo sono state modificate.
/// </summary>
sealed class Session(Dictionary<string, ColorSettings> saved)
{
    private Dictionary<string, ColorSettings> _current = new(saved);
    private Dictionary<string, ColorSettings>? _beforeProfile;

    public GameProfile? Active { get; private set; }

    /// <summary>Ciò che va salvato su disco: mai le regolazioni temporanee di un profilo.</summary>
    public Dictionary<string, ColorSettings> Persistent => _beforeProfile ?? _current;

    public ColorSettings this[string displayId]
    {
        get => _current.GetValueOrDefault(displayId) ?? new();
        set => _current[displayId] = value;
    }

    /// <summary>Attiva il primo profilo il cui programma è aperto. Restituisce vero se qualcosa è cambiato.</summary>
    public bool Update(IReadOnlySet<string> running, AppSettings settings, IEnumerable<string> displayIds)
    {
        var next = settings.Profiles.FirstOrDefault(p => running.Contains(ProcessName(p.Exe)));
        if (next == Active) return false;

        if (_beforeProfile != null) _current = _beforeProfile;
        _beforeProfile = null;
        Active = next;
        if (next != null && settings.Presets.Find(p => p.Name == next.Preset) is { } preset)
        {
            _beforeProfile = _current;
            _current = new(_current);
            foreach (var id in displayIds) _current[id] = preset.Settings;
        }
        return true;
    }

    /// <summary>Nome del processo senza percorso né .exe, in minuscolo.</summary>
    public static string ProcessName(string exe)
    {
        var name = exe.Trim()[(exe.Trim().LastIndexOfAny(['\\', '/']) + 1)..].ToLowerInvariant();
        return name.EndsWith(".exe") ? name[..^4] : name;
    }
}
