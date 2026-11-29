namespace Spotlight.Native.Interop;

public static class Dpi
{
    private const double BaselineDpi = 96.0;

    /// <summary>Scale factor of the monitor the window is currently on (1.0 = 100%, 1.5 = 150%).</summary>
    public static double ScaleForWindow(nint windowHandle)
    {
        var dpi = NativeMethods.GetDpiForWindow(windowHandle);
        return dpi == 0 ? 1.0 : dpi / BaselineDpi;
    }
}
