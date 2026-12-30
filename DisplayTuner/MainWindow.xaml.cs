using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using static DisplayTuner.Lang;

namespace DisplayTuner;

public partial class MainWindow : Window
{
    private static string PresetFiles => T("Preset Display Tuner", "Display Tuner presets") + " (*.json)|*.json";

    private readonly Engine _engine;
    private readonly List<(SliderRow Row, Func<ColorSettings, double> Get)> _sliders = [];
    private readonly SliderRow _vibrance, _sharpness, _dim;
    private bool _loading;
    private Preset? _capturing;

    internal event Action? Hidden;

    internal MainWindow(Engine engine)
    {
        _engine = engine;
        InitializeComponent();

        LightSliders.ItemsSource = new[]
        {
            Slider(new("Gamma", "Gamma"), 0.3, 4, s => s.Gamma, (s, v) => s with { Gamma = v }, 0.05, "0.00"),
            Slider(new("Esposizione", "Exposure"), -100, 100, s => s.Exposure, (s, v) => s with { Exposure = v }),
            Slider(new("Luminosità", "Brightness"), -100, 100, s => s.Brightness, (s, v) => s with { Brightness = v }),
            Slider(new("Contrasto", "Contrast"), -100, 100, s => s.Contrast, (s, v) => s with { Contrast = v }),
            Slider(new("Punto di nero", "Black point"), -100, 100, s => s.BlackPoint, (s, v) => s with { BlackPoint = v }),
            Slider(new("Ombre", "Shadows"), -100, 100, s => s.Shadows, (s, v) => s with { Shadows = v }),
            Slider(new("Alte luci", "Highlights"), -100, 100, s => s.Highlights, (s, v) => s with { Highlights = v }),
        };
        _vibrance = Slider(new("Vividezza", "Vibrance"), -100, 100, s => s.Vibrance, (s, v) => s with { Vibrance = v },
            hint: new("0 = il valore che avevi nel pannello NVIDIA", "0 = the value you had in the NVIDIA control panel"));
        ColorSliders.ItemsSource = new[]
        {
            _vibrance,
            Slider(new("Temperatura", "Temperature"), 1000, 10000, s => s.Temperature, (s, v) => s with { Temperature = v }, 100, "0 K"),
            Slider(new("Tinta", "Tint"), -100, 100, s => s.Tint, (s, v) => s with { Tint = v }, hint: new("Verso il verde o verso il magenta", "Towards green or towards magenta")),
            Slider(new("Rosso", "Red"), 50, 150, s => s.Red, (s, v) => s with { Red = v }, 1, "0'%'"),
            Slider(new("Verde", "Green"), 50, 150, s => s.Green, (s, v) => s with { Green = v }, 1, "0'%'"),
            Slider(new("Blu", "Blue"), 50, 150, s => s.Blue, (s, v) => s with { Blue = v }, 1, "0'%'"),
        };
        _sharpness = new(new("Nitidezza", "Sharpness"), 0, 100, 50, v => Edit(s => s with { Sharpness = v }), 1, "0'%'");
        SharpnessSliders.ItemsSource = new[] { _sharpness };
        _dim = new(new("Attenua schermo", "Dim screen"), 0, 80, 0, v => _engine.SetEyeCare(_engine.Settings.EyeCare with { Dim = v }), 1, "0'%'");
        DimSliders.ItemsSource = new[] { _dim };
        FillPickers();
        Curve.PointsChanged += points => Edit(s => s with { Curve = points });

        Lang.Changed += OnLanguageChanged;
        _engine.Changed += Reload;
        _engine.Message += text => Status.Text = text;
        Deactivated += (_, _) => EndCapture(null);
        Reload();
    }

    private SliderRow Slider(Text label, double min, double max, Func<ColorSettings, double> get,
        Func<ColorSettings, double, ColorSettings> set, double step = 1, string format = "+0;-0;0", Text? hint = null)
    {
        var row = new SliderRow(label, min, max, get(new()), v => Edit(s => set(s, v)), step, format, hint);
        _sliders.Add((row, get));
        return row;
    }

    private void Edit(Func<ColorSettings, ColorSettings> change)
    {
        if (!_loading) _engine.Edit(change);
    }

    // Liste con testi creati dal codice: vanno rifatte quando cambia la lingua.
    private void FillPickers()
    {
        _loading = true;
        // Stesso ordine di ColorFilter
        FilterPicker.ItemsSource = new[]
        {
            T("Nessuno", "None"), T("Bianco e nero", "Black and white"),
            T("Daltonismo: protanopia (rosso)", "Color blindness: protanopia (red)"),
            T("Daltonismo: deuteranopia (verde)", "Color blindness: deuteranopia (green)"),
            T("Daltonismo: tritanopia (blu)", "Color blindness: tritanopia (blue)"),
        };
        // Stesso ordine di Language
        LanguagePicker.ItemsSource = new[] { T("Automatica (come Windows)", "Automatic (same as Windows)"), "Italiano", "English" };
        _loading = false;
    }

    private void OnLanguageChanged()
    {
        FillPickers();
        DisplayPicker.ItemsSource = null;
        PresetList.Items.Refresh(); // nomi dei tasti
        Reload();
    }

    private void Reload()
    {
        _loading = true;
        var settings = _engine.Settings;
        var current = _engine.Current;
        var display = _engine.Selected;

        if (!ReferenceEquals(DisplayPicker.ItemsSource, _engine.Displays)) DisplayPicker.ItemsSource = _engine.Displays;
        DisplayPicker.SelectedItem = display;
        AllDisplays.IsChecked = settings.AllDisplays;
        AllDisplays.Visibility = _engine.Displays.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var (row, get) in _sliders) row.Show(get(current));
        _vibrance.Enabled = display?.Vibrance != null;
        FilterPicker.SelectedIndex = (int)current.Filter;
        FilterPicker.IsEnabled = display?.ColorSpace != null;
        Curve.Load(current.Curve);

        UseSharpness.IsEnabled = display?.MaxSharpness != null;
        UseSharpness.IsChecked = current.Sharpness != null;
        _sharpness.Enabled = UseSharpness.IsEnabled && current.Sharpness != null;
        _sharpness.Show(current.Sharpness ?? OriginalSharpness());

        NightOff.IsChecked = settings.EyeCare.Mode == NightMode.Off;
        NightSoft.IsChecked = settings.EyeCare.Mode == NightMode.SoftWhite;
        NightFull.IsChecked = settings.EyeCare.Mode == NightMode.Night;
        _dim.Show(settings.EyeCare.Dim);

        Fill(PresetList, settings.Presets, (a, b) => a.Name == b.Name);
        Fill(ProfilePreset, settings.Presets, (a, b) => a.Name == b.Name);
        Fill(ProfileList, settings.Profiles, (a, b) => a == b);

        LanguagePicker.SelectedIndex = (int)Lang.Choice;
        Autostart.IsChecked = WindowsOptions.StartsWithWindows;
        var unlocked = WindowsOptions.FullGammaRange;
        RangeText.Text = unlocked
            ? T("Attivo (dopo il riavvio del PC). Windows accetta anche le regolazioni più estreme.", "On (after restarting the PC). Windows also accepts the most extreme adjustments.")
            : T("Windows può rifiutare le regolazioni estreme. Lo sblocco modifica il registro: servono i permessi di amministratore e un riavvio.",
                "Windows may reject extreme adjustments. Unlocking edits the registry: it needs administrator rights and a restart.");
        RangeButton.Content = unlocked ? T("Ripristina il limite di Windows", "Restore the Windows limit") : T("Sblocca", "Unlock");

        if (_capturing == null)
            Status.Text = _engine.ActiveProfile is { } profile ? T($"Profilo attivo: {profile.Exe} → {profile.Preset}. Le modifiche valgono finché il gioco è aperto.",
                    $"Active profile: {profile.Exe} → {profile.Preset}. Changes last while the game is open.")
                : _engine.Applied < 1 ? T($"Windows ha accettato solo il {_engine.Applied:P0} di questa regolazione. Puoi sbloccare il gamma esteso nelle Opzioni.",
                    $"Windows accepted only {_engine.Applied:P0} of this adjustment. You can unlock extended gamma in Options.")
                : _engine.RefusedHotkeys.Count > 0 ? T("Scorciatoia già usata da un altro programma: ", "Shortcut already used by another program: ") + string.Join(", ", _engine.RefusedHotkeys)
                : "";
        _loading = false;
    }

    private static void Fill<T>(System.Windows.Controls.Primitives.Selector list, List<T> items, Func<T, T, bool> same)
    {
        if (list.ItemsSource is IEnumerable<T> old && old.SequenceEqual(items)) return;
        var selected = list.SelectedItem;
        list.ItemsSource = items.ToList();
        if (selected is T s) list.SelectedItem = items.Find(i => same(i, s));
    }

    private double OriginalSharpness() =>
        _engine.Selected is { MaxSharpness: { } max, Original.Sharpness: { } value } ? Math.Round(100.0 * value / max) : 50;

    private void PickDisplay(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && DisplayPicker.SelectedItem is Display display) _engine.Select(display);
    }

    private void ToggleAllDisplays(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _engine.Settings.AllDisplays = AllDisplays.IsChecked == true;
        _engine.SettingsChanged();
    }

    private void ResetAll(object sender, RoutedEventArgs e) => Edit(_ => new());
    private void ResetCurve(object sender, RoutedEventArgs e) => Edit(s => s with { Curve = ColorSettings.StraightCurve });
    private void PickFilter(object sender, SelectionChangedEventArgs e) => Edit(s => s with { Filter = (ColorFilter)Math.Max(0, FilterPicker.SelectedIndex) });

    private void ToggleSharpness(object sender, RoutedEventArgs e)
    {
        double? value = UseSharpness.IsChecked == true ? OriginalSharpness() : null;
        Edit(s => s with { Sharpness = value });
    }

    private void ResetSlider(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is SliderRow row) row.Value = row == _sharpness ? OriginalSharpness() : row.Neutral;
    }

    // ---- Preset ----

    private void PickPreset(object sender, SelectionChangedEventArgs e)
    {
        if (PresetList.SelectedItem is Preset preset) PresetName.Text = preset.Name;
    }

    private void ApplyPreset(object sender, RoutedEventArgs e)
    {
        if (PresetList.SelectedItem is Preset preset) _engine.ApplyPreset(preset);
    }

    private void SavePreset(object sender, RoutedEventArgs e)
    {
        var name = PresetName.Text.Trim();
        if (name == "") { Status.Text = T("Scrivi un nome per il preset.", "Type a name for the preset."); return; }
        var presets = _engine.Settings.Presets;
        var index = presets.FindIndex(p => p.Name == name);
        if (index < 0) presets.Add(new(name, _engine.Current));
        else if (Confirm(T($"Sostituire il preset \"{name}\" con le regolazioni attuali?", $"Replace preset \"{name}\" with the current adjustments?"))) presets[index] = presets[index] with { Settings = _engine.Current };
        else return;
        PresetsChanged(T($"Preset \"{name}\" salvato.", $"Preset \"{name}\" saved."));
    }

    private void DeletePreset(object sender, RoutedEventArgs e)
    {
        if (PresetList.SelectedItem is not Preset preset) return;
        var games = _engine.Settings.Profiles.Where(p => p.Preset == preset.Name).Select(p => p.Exe).ToList();
        var warning = games.Count > 0 ? T("\n\nVerranno rimossi anche i profili di: ", "\n\nProfiles for these programs will also be removed: ") + string.Join(", ", games) : "";
        if (!Confirm(T($"Eliminare il preset \"{preset.Name}\"?", $"Delete preset \"{preset.Name}\"?") + warning)) return;
        _engine.Settings.Presets.RemoveAll(p => p.Name == preset.Name);
        _engine.Settings.Profiles.RemoveAll(p => p.Preset == preset.Name);
        PresetsChanged(T($"Preset \"{preset.Name}\" eliminato.", $"Preset \"{preset.Name}\" deleted."));
    }

    private void ExportPreset(object sender, RoutedEventArgs e)
    {
        if (PresetList.SelectedItem is not Preset preset) return;
        var name = string.Concat(preset.Name.Split(Path.GetInvalidFileNameChars()));
        var dialog = new SaveFileDialog { Filter = PresetFiles, FileName = name };
        if (dialog.ShowDialog(this) != true) return;
        TryFile(() =>
        {
            JsonFile.Save(dialog.FileName, preset);
            Status.Text = T("Preset esportato in ", "Preset exported to ") + dialog.FileName;
        });
    }

    private void ImportPreset(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = PresetFiles };
        if (dialog.ShowDialog(this) != true) return;
        TryFile(() =>
        {
            if (_engine.Settings.Import(dialog.FileName) is { } preset) PresetsChanged(T($"Preset \"{preset.Name}\" importato.", $"Preset \"{preset.Name}\" imported."));
            else Status.Text = InvalidPreset;
        });
    }

    private static string InvalidPreset => T("Il file non contiene un preset valido.", "The file does not contain a valid preset.");

    private void TryFile(Action action)
    {
        try { action(); }
        catch (JsonException) { Status.Text = InvalidPreset; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Status.Text = e.Message; }
    }

    private void PresetsChanged(string message)
    {
        _engine.UpdateHotkeys();
        _engine.SettingsChanged();
        if (Status.Text == "") Status.Text = message;
    }

    private bool Confirm(string question) =>
        MessageBox.Show(this, question, Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    // ---- Scorciatoie ----

    private void CaptureHotkey(object sender, RoutedEventArgs e)
    {
        if (PresetList.SelectedItem is not Preset preset) return;
        _engine.SuspendHotkeys(); // altrimenti quelle esistenti non arriverebbero qui
        _capturing = preset;
        Status.Text = T(
            $"Premi la scorciatoia per \"{preset.Name}\": tasti o pulsante del mouse (centrale o laterale). Canc la toglie, Esc annulla.",
            $"Press the shortcut for \"{preset.Name}\": keys or a mouse button (middle or side). Delete removes it, Esc cancels.");
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (_capturing == null) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        if (Keyboard.Modifiers == 0 && key == Key.Escape) EndCapture(null);
        else if (Keyboard.Modifiers == 0 && key is Key.Delete or Key.Back) EndCapture(p => p with { Hotkey = null });
        else TryHotkey(new(Keyboard.Modifiers, key));
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        if (_capturing == null) return;
        if (e.ChangedButton is MouseButton.Left or MouseButton.Right) { EndCapture(null); return; }
        e.Handled = true;
        TryHotkey(new(Keyboard.Modifiers, Key.None, e.ChangedButton));
    }

    private void TryHotkey(Hotkey hotkey)
    {
        if (hotkey.IsValid) EndCapture(p => p with { Hotkey = hotkey });
        else Status.Text = T($"{hotkey} non va bene da solo: aggiungi Ctrl, Alt o Win, oppure usa un tasto funzione.",
            $"{hotkey} cannot be used alone: add Ctrl, Alt or Win, or use a function key.");
    }

    private void EndCapture(Func<Preset, Preset>? change)
    {
        if (_capturing is not { } preset) return;
        _capturing = null;
        var presets = _engine.Settings.Presets;
        if (change != null && presets.FindIndex(p => p.Name == preset.Name) is var index and >= 0)
        {
            var updated = change(preset);
            // La stessa scorciatoia passa dal vecchio preset a quello nuovo
            for (var i = 0; i < presets.Count; i++)
                if (updated.Hotkey != null && presets[i].Hotkey == updated.Hotkey) presets[i] = presets[i] with { Hotkey = null };
            presets[index] = updated;
        }
        PresetsChanged("");
    }

    // ---- Giochi ----

    private void ListRunning(object? sender, EventArgs e)
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
            using (process)
                if (process.MainWindowHandle != 0) names.Add(process.ProcessName + ".exe");
        var text = ExePicker.Text;
        ExePicker.ItemsSource = names;
        ExePicker.Text = text;
    }

    private void BrowseExe(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = T("Programmi", "Programs") + " (*.exe)|*.exe" };
        if (dialog.ShowDialog(this) == true) ExePicker.Text = Path.GetFileName(dialog.FileName);
    }

    private void AddProfile(object sender, RoutedEventArgs e)
    {
        var name = Session.ProcessName(ExePicker.Text);
        if (name == "" || ProfilePreset.SelectedItem is not Preset preset) { Status.Text = T("Scegli un programma e un preset.", "Choose a program and a preset."); return; }
        _engine.Settings.Profiles.RemoveAll(p => Session.ProcessName(p.Exe) == name);
        _engine.Settings.Profiles.Add(new(name + ".exe", preset.Name));
        ExePicker.Text = "";
        _engine.SettingsChanged();
    }

    private void RemoveProfile(object sender, RoutedEventArgs e)
    {
        if (ProfileList.SelectedItem is not GameProfile profile) return;
        _engine.Settings.Profiles.Remove(profile);
        _engine.SettingsChanged();
    }

    // ---- Riposo occhi e opzioni ----

    private void PickNight(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var mode = sender == NightFull ? NightMode.Night : sender == NightSoft ? NightMode.SoftWhite : NightMode.Off;
        _engine.SetEyeCare(_engine.Settings.EyeCare with { Mode = mode });
    }

    private void PickLanguage(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && LanguagePicker.SelectedIndex >= 0) _engine.SetLanguage((Language)LanguagePicker.SelectedIndex);
    }

    private void ToggleAutostart(object sender, RoutedEventArgs e)
    {
        if (!_loading) WindowsOptions.StartsWithWindows = Autostart.IsChecked == true;
    }

    private void ToggleRange(object sender, RoutedEventArgs e)
    {
        var done = WindowsOptions.SetFullGammaRange(!WindowsOptions.FullGammaRange);
        Reload();
        Status.Text = done ? T("Fatto. Riavvia il PC per rendere effettiva la modifica.", "Done. Restart the PC for the change to take effect.")
            : T("Modifica non eseguita.", "The change was not made.");
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Chiudere la finestra lascia attive regolazioni e profili: si esce dall'icona di notifica.
        if (Application.Current is { Dispatcher.HasShutdownStarted: false })
        {
            e.Cancel = true;
            Hide();
            Hidden?.Invoke();
        }
        base.OnClosing(e);
    }
}
