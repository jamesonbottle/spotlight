using System.ComponentModel;
using System.Diagnostics;
using Spotlight.Core.Abstractions;

namespace Spotlight.Native.Shell;

/// <summary>Opens results through the Windows shell, exactly as double-clicking them in Explorer would.</summary>
public sealed class ShellLauncher : IShellLauncher
{
    private const int ErrorCancelled = 1223; // User declined the UAC prompt.

    public void Open(string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }

    public void Reveal(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // Explorer wants /select,"<path>" as a single argument, so build the command line ourselves.
        Start(new ProcessStartInfo("explorer.exe")
        {
            UseShellExecute = false,
            Arguments = $"/select,\"{path.Replace("\"", string.Empty, StringComparison.Ordinal)}\"",
        });
    }

    public void RunAsAdministrator(string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);

        try
        {
            Start(new ProcessStartInfo(target) { UseShellExecute = true, Verb = "runas" });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            // The user cancelled elevation; nothing to do.
        }
    }

    private static void Start(ProcessStartInfo info) => Process.Start(info)?.Dispose();
}
