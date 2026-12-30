using System.Runtime.InteropServices;

namespace DisplayTuner;

/// <summary>Tabella gamma di Windows.</summary>
static class GammaRamp
{
    public static ushort[]? Read(string deviceName)
    {
        var ramp = new ushort[ColorMath.Size * 3];
        return WithDc(deviceName, dc => GetDeviceGammaRamp(dc, ramp)) ? ramp : null;
    }

    /// <summary>
    /// Applica la rampa. Se Windows la rifiuta perché troppo lontana da quella lineare, applica la più vicina accettata.
    /// Restituisce quanta parte dell'effetto è stata applicata: 1 = tutta, 0 = niente.
    /// </summary>
    public static double Write(string deviceName, ushort[] ramp)
    {
        var applied = 0.0;
        var identity = ColorMath.IdentityRamp();
        WithDc(deviceName, dc =>
        {
            for (var step = 20; step > 0; step--)
            {
                if (!SetDeviceGammaRamp(dc, step == 20 ? ramp : ColorMath.Blend(identity, ramp, step / 20.0))) continue;
                applied = step / 20.0;
                return true;
            }
            return false;
        });
        return applied;
    }

    private static bool WithDc(string deviceName, Func<IntPtr, bool> action)
    {
        var dc = CreateDC(null, deviceName, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return false;
        try { return action(dc); }
        finally { DeleteDC(dc); }
    }

    [DllImport("gdi32", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateDC(string? driver, string device, string? port, IntPtr mode);
    [DllImport("gdi32")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")] private static extern bool GetDeviceGammaRamp(IntPtr dc, [Out] ushort[] ramp);
    [DllImport("gdi32")] private static extern bool SetDeviceGammaRamp(IntPtr dc, ushort[] ramp);
}

/// <summary>Nitidezza interna del monitor, tramite DDC/CI (codice VCP 0x87). Ogni chiamata può durare decine di ms.</summary>
static class MonitorSharpness
{
    private const byte Code = 0x87;

    public static (uint Current, uint Max)? Read(IntPtr monitor)
    {
        (uint, uint)? result = null;
        WithPhysicalMonitor(monitor, handle =>
        {
            if (GetVCPFeatureAndVCPFeatureReply(handle, Code, IntPtr.Zero, out var current, out var max) && max > 0)
                result = (current, max);
        });
        return result;
    }

    public static void Write(IntPtr monitor, uint value) =>
        WithPhysicalMonitor(monitor, handle => SetVCPFeature(handle, Code, value));

    private static void WithPhysicalMonitor(IntPtr monitor, Action<IntPtr> action)
    {
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out var count) || count == 0) return;
        var monitors = new PhysicalMonitor[count];
        if (!GetPhysicalMonitorsFromHMONITOR(monitor, count, monitors)) return;
        try { action(monitors[0].Handle); }
        finally { DestroyPhysicalMonitors(count, monitors); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    private struct PhysicalMonitor
    {
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
    }

    [DllImport("dxva2")] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
    [DllImport("dxva2", CharSet = CharSet.Unicode)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] PhysicalMonitor[] monitors);
    [DllImport("dxva2", CharSet = CharSet.Unicode)]
    private static extern bool DestroyPhysicalMonitors(uint count, PhysicalMonitor[] monitors);
    [DllImport("dxva2")]
    private static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr handle, byte code, IntPtr type, out uint current, out uint max);
    [DllImport("dxva2")] private static extern bool SetVCPFeature(IntPtr handle, byte code, uint value);
}

/// <summary>Elenco degli schermi attivi.</summary>
static class Screens
{
    public sealed record Info(string Id, string DeviceName, IntPtr Handle, bool Primary);

    public static List<Info> All()
    {
        var result = new List<Info>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (handle, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(handle, ref info)) return true;
            // 1 = EDD_GET_DEVICE_INTERFACE_NAME: un ID che resta uguale anche se \\.\DISPLAYn cambia
            var device = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
            var id = EnumDisplayDevices(info.DeviceName, 0, ref device, 1) && device.DeviceId != "" ? device.DeviceId : info.DeviceName;
            result.Add(new(id, info.DeviceName, handle, (info.Flags & 1) != 0));
            return true;
        }, IntPtr.Zero);
        return [.. result.OrderBy(s => s.DeviceName, StringComparer.Ordinal)];
    }

    private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public int Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [DllImport("user32")]
    private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice result, uint flags);
}
