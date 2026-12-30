using System.Drawing;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;
using static DisplayTuner.Lang;

namespace DisplayTuner;

public partial class App : Application
{
    private EventWaitHandle? _showRequest;
    private Engine? _engine;
    private Forms.NotifyIcon? _tray;
    private MainWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Una sola istanza: due si contenderebbero gli stessi colori. La seconda fa solo aprire la finestra della prima.
        _showRequest = new(false, EventResetMode.AutoReset, "DisplayTuner.Show", out var first);
        if (!first)
        {
            _showRequest.Set();
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(_showRequest, (_, _) => Dispatcher.BeginInvoke(ShowWindow), null, -1, false);

        AppDomain.CurrentDomain.UnhandledException += (_, _) => _engine?.Dispose();
        _engine = new();
        using var bitmap = DrawIcon();
        var icon = Icon.FromHandle(bitmap.GetHicon());
        _window = new(_engine)
        {
            Icon = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()),
        };
        _window.Hidden += NotifyHidden;

        _tray = new() { Icon = icon, Text = "Display Tuner", Visible = true, ContextMenuStrip = new() };
        _tray.ContextMenuStrip.Opening += (_, args) => { FillMenu(_tray.ContextMenuStrip.Items); args.Cancel = false; };
        _tray.MouseClick += (_, args) => { if (args.Button == Forms.MouseButtons.Left) ShowWindow(); };

        _engine.Start();
        if (!e.Args.Contains("--tray")) ShowWindow();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _engine?.Dispose();
        _tray?.Dispose();
        base.OnExit(e);
    }

    private void ShowWindow()
    {
        if (_window == null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void NotifyHidden()
    {
        _window!.Hidden -= NotifyHidden; // basta una volta per avvio
        _tray?.ShowBalloonTip(4000, T("Display Tuner è ancora attivo", "Display Tuner is still running"),
            T("Per chiuderlo e tornare ai colori originali: clic destro sull'icona, Esci.", "To quit and restore the original colors, right-click the icon and choose Exit."), Forms.ToolTipIcon.Info);
    }

    private void FillMenu(Forms.ToolStripItemCollection items)
    {
        items.Clear();
        items.Add(T("Apri", "Open"), null, (_, _) => ShowWindow());
        items.Add(new Forms.ToolStripSeparator());
        foreach (var preset in _engine!.Settings.Presets) items.Add(preset.Name.Replace("&", "&&"), null, (_, _) => _engine.ApplyPreset(preset));
        items.Add(new Forms.ToolStripSeparator());
        foreach (var (mode, name) in new[] { (NightMode.SoftWhite, T("Bianco caldo", "Soft white")), (NightMode.Night, T("Modalità notte", "Night mode")) })
        {
            var active = _engine.Settings.EyeCare.Mode == mode;
            items.Add(new Forms.ToolStripMenuItem(name, null,
                (_, _) => _engine.SetEyeCare(_engine.Settings.EyeCare with { Mode = active ? NightMode.Off : mode })) { Checked = active });
        }
        items.Add(new Forms.ToolStripSeparator());
        items.Add(T("Esci", "Exit"), null, (_, _) => Shutdown());
    }

    private static Bitmap DrawIcon()
    {
        var bitmap = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.FillEllipse(Brushes.White, 2, 2, 28, 28);
        g.FillPie(Brushes.DarkOrange, 2, 2, 28, 28, 90, 180);
        g.DrawEllipse(new Pen(Color.DimGray, 2), 2, 2, 28, 28);
        return bitmap;
    }
}
