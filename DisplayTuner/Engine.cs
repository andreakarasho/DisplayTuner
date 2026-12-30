using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using Microsoft.Win32;
using static DisplayTuner.Lang;

namespace DisplayTuner;

/// <summary>Collega impostazioni, profili, scorciatoie e schermi. Vive sul thread dell'interfaccia.</summary>
sealed class Engine : IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DisplayController _controller;
    private readonly string? _settingsPath;
    private readonly HotkeyListener _hotkeys = new();
    private readonly Session _session;
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _applyPending, _polling, _disposed;

    public AppSettings Settings { get; }
    public IReadOnlyList<Display> Displays => _controller.Displays;
    public Display? Selected { get; private set; }
    public GameProfile? ActiveProfile => _session.Active;
    /// <summary>Quanta parte della regolazione Windows ha accettato, da 0 a 1.</summary>
    public double Applied { get; private set; } = 1;
    /// <summary>Scorciatoie già occupate da un altro programma.</summary>
    public IReadOnlyList<Hotkey> RefusedHotkeys { get; private set; } = [];
    public ColorSettings Current => Selected is { } d ? _session[d.Id] : new();

    /// <summary>Le regolazioni o gli schermi sono cambiati.</summary>
    public event Action? Changed;
    public event Action<string>? Message;

    /// <param name="folder">Cartella dei dati, se diversa da quella dell'utente.</param>
    public Engine(string? folder = null)
    {
        _settingsPath = folder == null ? null : Path.Combine(folder, "settings.json");
        _controller = new(folder == null ? null : Path.Combine(folder, "recovery.json"));
        Settings = AppSettings.Load(_settingsPath);
        Lang.Choice = Settings.Language;
        _session = new(Settings.Monitors);
        _poll.Tick += (_, _) => Poll();
        _save.Tick += (_, _) => SaveNow();
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    public void Start()
    {
        RefreshDisplays();
        UpdateHotkeys();
        _poll.Start();
    }

    public void Select(Display display)
    {
        Selected = display;
        Changed?.Invoke();
    }

    /// <summary>Modifica lo schermo selezionato, o tutti se l'opzione è attiva.</summary>
    public void Edit(Func<ColorSettings, ColorSettings> change)
    {
        foreach (var display in Displays)
            if (Settings.AllDisplays || display == Selected)
                _session[display.Id] = change(_session[display.Id]);
        SettingsChanged();
    }

    public void ApplyPreset(Preset preset) => Edit(_ => preset.Settings);

    public void SetEyeCare(EyeCare eyeCare)
    {
        Settings.EyeCare = eyeCare;
        SettingsChanged();
    }

    public void SetLanguage(Language language)
    {
        Settings.Language = language;
        Lang.Choice = language;
        SettingsChanged();
    }

    /// <summary>Da chiamare dopo aver modificato preset, scorciatoie, profili od opzioni.</summary>
    public void SettingsChanged()
    {
        ScheduleApply();
        _save.Stop();
        _save.Start();
        Changed?.Invoke();
    }

    public void UpdateHotkeys()
    {
        RefusedHotkeys = _hotkeys.Set(Settings.Presets.Where(p => p.Hotkey != null)
            .Select(p => (p.Hotkey!, (Action)(() => ApplyPreset(p)))));
        Changed?.Invoke();
    }

    public void SuspendHotkeys() => _hotkeys.Clear();

    // Trascinando un cursore arrivano decine di modifiche: se ne applica una per giro.
    private void ScheduleApply()
    {
        if (_applyPending) return;
        _applyPending = true;
        _dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _applyPending = false;
            if (_disposed) return;
            var before = Applied;
            Applied = Displays.Select(d => _controller.Apply(d, _session[d.Id], Settings.EyeCare)).DefaultIfEmpty(1).Min();
            if (Applied != before) Changed?.Invoke();
        });
    }

    private async void RefreshDisplays()
    {
        _controller.Refresh();
        Selected = Displays.FirstOrDefault(d => d.Id == Selected?.Id) ?? Displays.FirstOrDefault();
        ScheduleApply();
        Changed?.Invoke();
        await _controller.ProbeSharpnessAsync();
        ScheduleApply();
        Changed?.Invoke();
    }

    private async void Poll()
    {
        if (_polling) return;
        _polling = true;
        try
        {
            var running = await Task.Run(RunningProcesses);
            if (_disposed) return;
            if (_session.Update(running, Settings, Displays.Select(d => d.Id)))
            {
                ScheduleApply();
                Changed?.Invoke();
            }
            else if (Displays.Any(d => IsAdjusted(d) && DisplayController.WasOverwritten(d))) ScheduleApply();
        }
        finally { _polling = false; }
    }

    // Con tutto neutro non c'è nulla da difendere da altri programmi che cambiano la gamma.
    private bool IsAdjusted(Display d) => _session[d.Id] != new ColorSettings() || Settings.EyeCare != new EyeCare();

    private static HashSet<string> RunningProcesses()
    {
        var names = new HashSet<string>();
        foreach (var process in Process.GetProcesses())
            using (process) names.Add(process.ProcessName.ToLowerInvariant());
        return names;
    }

    // Subito dopo la ripresa il driver sovrascrive ancora la gamma: meglio aspettare un momento.
    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) RefreshSoon();
    }

    private void OnDisplaysChanged(object? sender, EventArgs e) => RefreshSoon();

    private async void RefreshSoon()
    {
        await Task.Delay(1500);
        _ = _dispatcher.BeginInvoke(() => { if (!_disposed) RefreshDisplays(); });
    }

    private void SaveNow()
    {
        _save.Stop();
        Settings.Monitors = new(_session.Persistent);
        try { Settings.Save(_settingsPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message?.Invoke(T("Impostazioni non salvate: ", "Settings not saved: ") + e.Message);
        }
    }

    /// <summary>Salva e rimette i colori originali.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _poll.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SaveNow();
        _hotkeys.Dispose();
        _controller.RestoreAll();
    }
}
