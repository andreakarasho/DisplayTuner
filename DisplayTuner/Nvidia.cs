using System.Runtime.InteropServices;

namespace DisplayTuner;

/// <summary>
/// Vividezza digitale e matrice colore del driver NVIDIA. Sono funzioni non documentate di NvAPI:
/// se il driver non le espone o le rifiuta, i metodi restituiscono null o false.
/// </summary>
static unsafe class Nvidia
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Vibrance { public uint Version; public int Current, Min, Max, Default; }

    [StructLayout(LayoutKind.Sequential)]
    public struct ColorSpace
    {
        public uint Version, Content, Monitor, Unknown1, Unknown2;
        public uint UseMatrix1;
        public fixed float Matrix1[12]; // 3 righe: R, G, B, scostamento
        public uint UseMatrix2;
        public fixed float Matrix2[12];
    }

    private const uint HdrOutput = 12;

    private static readonly bool Ready = Initialize();
    private static readonly delegate* unmanaged[Cdecl]<byte*, IntPtr*, int> GetHandle =
        (delegate* unmanaged[Cdecl]<byte*, IntPtr*, int>)Function(0x35C29134);
    private static readonly delegate* unmanaged[Cdecl]<byte*, uint*, int> GetDisplayId =
        (delegate* unmanaged[Cdecl]<byte*, uint*, int>)Function(0xAE457190);
    private static readonly delegate* unmanaged[Cdecl]<IntPtr, uint, Vibrance*, int> GetVibrance =
        (delegate* unmanaged[Cdecl]<IntPtr, uint, Vibrance*, int>)Function(0x0E45002D);
    private static readonly delegate* unmanaged[Cdecl]<IntPtr, uint, Vibrance*, int> SetVibrance =
        (delegate* unmanaged[Cdecl]<IntPtr, uint, Vibrance*, int>)Function(0x4A82C2B1);
    private static readonly delegate* unmanaged[Cdecl]<uint, ColorSpace*, int> GetColorSpace =
        (delegate* unmanaged[Cdecl]<uint, ColorSpace*, int>)Function(0x8159E87A);
    private static readonly delegate* unmanaged[Cdecl]<uint, ColorSpace*, int> SetColorSpace =
        (delegate* unmanaged[Cdecl]<uint, ColorSpace*, int>)Function(0xFCABD23A);

    public static Vibrance? ReadVibrance(string deviceName)
    {
        var info = new Vibrance { Version = Version<Vibrance>() };
        return GetVibrance != null && Handle(deviceName) is { } handle && GetVibrance(handle, 0, &info) == 0 ? info : null;
    }

    public static bool WriteVibrance(string deviceName, int level)
    {
        var info = new Vibrance { Version = Version<Vibrance>(), Current = level };
        return SetVibrance != null && Handle(deviceName) is { } handle && SetVibrance(handle, 0, &info) == 0;
    }

    /// <summary>Null anche con HDR attivo: lì la matrice rovinerebbe l'immagine.</summary>
    public static ColorSpace? ReadColorSpace(string deviceName)
    {
        var info = new ColorSpace { Version = Version<ColorSpace>() };
        return GetColorSpace != null && DisplayId(deviceName) is { } id && GetColorSpace(id, &info) == 0
            && info.Monitor != HdrOutput ? info : null;
    }

    public static bool WriteColorSpace(string deviceName, ColorSpace info)
    {
        info.Version = Version<ColorSpace>();
        return SetColorSpace != null && DisplayId(deviceName) is { } id && SetColorSpace(id, &info) == 0;
    }

    /// <summary>Matrice 3x3 in RGB lineare, oppure conversione spenta se è null.</summary>
    public static ColorSpace MatrixColorSpace(double[]? matrix)
    {
        var info = new ColorSpace { Content = 2 };
        if (matrix == null) return info;
        info.Monitor = 2;
        info.UseMatrix1 = 1;
        for (var row = 0; row < 3; row++)
            for (var column = 0; column < 3; column++)
                info.Matrix1[row * 4 + column] = (float)matrix[row * 3 + column];
        return info;
    }

    private static uint Version<T>() where T : unmanaged => (uint)sizeof(T) | 1 << 16;

    private static bool Initialize()
    {
        try
        {
            var initialize = (delegate* unmanaged[Cdecl]<int>)QueryInterface(0x0150E828);
            return initialize != null && initialize() == 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return false; // nessuna scheda NVIDIA
        }
    }

    private static IntPtr Function(uint id) => Ready ? QueryInterface(id) : IntPtr.Zero;

    private static IntPtr? Handle(string deviceName)
    {
        IntPtr handle;
        fixed (byte* name = Ascii(deviceName))
            return GetHandle != null && GetHandle(name, &handle) == 0 ? handle : null;
    }

    private static uint? DisplayId(string deviceName)
    {
        uint id;
        fixed (byte* name = Ascii(deviceName))
            return GetDisplayId != null && GetDisplayId(name, &id) == 0 ? id : null;
    }

    private static byte[] Ascii(string s) => System.Text.Encoding.ASCII.GetBytes(s + "\0");

    [DllImport("nvapi64", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr QueryInterface(uint id);
}
