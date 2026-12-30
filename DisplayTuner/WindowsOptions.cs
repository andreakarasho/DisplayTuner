using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;

namespace DisplayTuner;

static class WindowsOptions
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string IcmKey = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ICM";

    public static bool StartsWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("DisplayTuner") is string command && command.Contains(Environment.ProcessPath!, StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("DisplayTuner", $"\"{Environment.ProcessPath}\" --tray");
            else key.DeleteValue("DisplayTuner", throwOnMissingValue: false);
        }
    }

    public static bool FullGammaRange
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(IcmKey[5..]);
            return key?.GetValue("GdiIcmGammaRange") is 256;
        }
    }

    /// <summary>Chiede i permessi di amministratore. Falso se l'utente rifiuta. Ha effetto dopo il riavvio.</summary>
    public static bool SetFullGammaRange(bool enabled)
    {
        var arguments = enabled
            ? $"add \"{IcmKey}\" /v GdiIcmGammaRange /t REG_DWORD /d 256 /f"
            : $"delete \"{IcmKey}\" /v GdiIcmGammaRange /f";
        try
        {
            using var process = Process.Start(new ProcessStartInfo("reg.exe", arguments)
            {
                Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden,
            });
            process!.WaitForExit();
            return process.ExitCode == 0;
        }
        catch (Win32Exception) { return false; }
    }
}
