using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using SiSCLOUD.Pos.Domain;

namespace SiSCLOUD.Pos.Desktop;

public static class ComandaProcess
{
    public static void EnsureStarted()
    {
        if (IsListening())
            return;

        var path = Path.Combine(AppContext.BaseDirectory, "Comanda", "SiSCLOUD.Comanda.exe");
        if (!File.Exists(path))
            return;

        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            WorkingDirectory = Path.GetDirectoryName(path)!,
            UseShellExecute = false,
            CreateNoWindow = true
        });
    }

    private static bool IsListening()
    {
        try
        {
            return IPGlobalProperties.GetIPGlobalProperties()
                .GetActiveTcpListeners()
                .Any(end => end.Port == ComandaHost.Port);
        }
        catch (NetworkInformationException)
        {
            return false;
        }
    }
}
