using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using System.Windows.Input;
using System.Windows.Interop;
using static DisplayTuner.Lang;

namespace DisplayTuner;

/// <summary>Tasto con modificatori, oppure pulsante del mouse (centrale o laterale) se Mouse non è null.</summary>
sealed record Hotkey(ModifierKeys Modifiers, Key Key, MouseButton? Mouse = null)
{
    // Una lettera senza Ctrl, Alt o Win non sarebbe più digitabile in nessun programma.
    [JsonIgnore]
    public bool IsValid => Mouse is { } button
        ? button is MouseButton.Middle or MouseButton.XButton1 or MouseButton.XButton2
        : KeyInterop.VirtualKeyFromKey(Key) != 0
          && ((Modifiers & ~ModifierKeys.Shift) != 0 || Key is >= Key.F1 and <= Key.F24 or Key.Pause or Key.Scroll);

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add(T("Maiusc", "Shift"));
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(Mouse switch
        {
            MouseButton.Middle => T("Mouse centrale", "Middle mouse"),
            MouseButton.XButton1 => "Mouse 4",
            MouseButton.XButton2 => "Mouse 5",
            _ => Key is >= Key.D0 and <= Key.D9 ? ((int)Key - (int)Key.D0).ToString() : Key.ToString(),
        });
        return string.Join(" + ", parts);
    }
}

/// <summary>
/// Scorciatoie attive anche mentre un gioco è in primo piano. Per il mouse usa Raw Input e non un hook globale,
/// che aggiungerebbe ritardo a ogni movimento.
/// </summary>
sealed class HotkeyListener : IDisposable
{
    private const int WmInput = 0x00FF, WmHotkey = 0x0312;
    private const uint NoRepeat = 0x4000, InputSink = 0x100, Remove = 1, RidInput = 0x10000003;
    private static readonly IntPtr MessageOnly = -3;

    private readonly HwndSource _window = new(new HwndSourceParameters("DisplayTuner.Hotkeys") { ParentWindow = MessageOnly, WindowStyle = 0 });
    private readonly List<(Hotkey Hotkey, Action Action)> _bindings = [];
    private bool _mouseRegistered;

    public HotkeyListener() => _window.AddHook(OnMessage);

    /// <summary>Sostituisce tutte le scorciatoie. Restituisce quelle già occupate da un altro programma.</summary>
    public List<Hotkey> Set(IEnumerable<(Hotkey Hotkey, Action Action)> bindings)
    {
        Clear();
        _bindings.AddRange(bindings);
        var refused = new List<Hotkey>();
        for (var i = 0; i < _bindings.Count; i++)
        {
            var hotkey = _bindings[i].Hotkey;
            if (hotkey.Mouse == null
                && !RegisterHotKey(_window.Handle, i, (uint)hotkey.Modifiers | NoRepeat, (uint)KeyInterop.VirtualKeyFromKey(hotkey.Key)))
                refused.Add(hotkey);
        }
        if (_bindings.Any(b => b.Hotkey.Mouse != null)) _mouseRegistered = RegisterMouse(InputSink, _window.Handle);
        return refused;
    }

    public void Clear()
    {
        for (var i = 0; i < _bindings.Count; i++) UnregisterHotKey(_window.Handle, i);
        _bindings.Clear();
        if (_mouseRegistered) RegisterMouse(Remove, IntPtr.Zero);
        _mouseRegistered = false;
    }

    public void Dispose()
    {
        Clear();
        _window.Dispose();
    }

    private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmHotkey && (int)wParam < _bindings.Count) _bindings[(int)wParam].Action();
        if (message == WmInput && PressedButton(lParam) is { } button)
        {
            var modifiers = CurrentModifiers();
            _bindings.Find(b => b.Hotkey.Mouse == button && b.Hotkey.Modifiers == modifiers).Action?.Invoke();
        }
        return IntPtr.Zero;
    }

    private static MouseButton? PressedButton(IntPtr input)
    {
        // RAWINPUT a 64 bit: intestazione di 24 byte, poi RAWMOUSE con usButtonFlags allo scostamento 4
        var data = new byte[48];
        var size = (uint)data.Length;
        if (GetRawInputData(input, RidInput, data, ref size, 24) == uint.MaxValue || BitConverter.ToInt32(data, 0) != 0) return null;
        var flags = BitConverter.ToUInt16(data, 28);
        return (flags & 0x10) != 0 ? MouseButton.Middle
            : (flags & 0x40) != 0 ? MouseButton.XButton1
            : (flags & 0x100) != 0 ? MouseButton.XButton2 : null;
    }

    private static ModifierKeys CurrentModifiers()
    {
        static bool Down(int key) => GetAsyncKeyState(key) < 0;
        return (Down(0x11) ? ModifierKeys.Control : 0) | (Down(0x12) ? ModifierKeys.Alt : 0)
             | (Down(0x10) ? ModifierKeys.Shift : 0) | (Down(0x5B) || Down(0x5C) ? ModifierKeys.Windows : 0);
    }

    private static bool RegisterMouse(uint flags, IntPtr window) => RegisterRawInputDevices(
        [new RawInputDevice { UsagePage = 1, Usage = 2, Flags = flags, Window = window }], 1, (uint)Marshal.SizeOf<RawInputDevice>());

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice { public ushort UsagePage, Usage; public uint Flags; public IntPtr Window; }

    [DllImport("user32")] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32")] private static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("user32")] private static extern bool RegisterRawInputDevices(RawInputDevice[] devices, uint count, uint size);
    [DllImport("user32")]
    private static extern uint GetRawInputData(IntPtr input, uint command, [Out] byte[] data, ref uint size, uint headerSize);
    [DllImport("user32")] private static extern short GetAsyncKeyState(int key);
}
