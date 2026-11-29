namespace Spotlight.Native.Interop;

/// <summary>Mouse cursor position in physical screen pixels, used to open the launcher on the active monitor.</summary>
public static class Cursor
{
    public static bool TryGetPosition(out int x, out int y)
    {
        var ok = NativeMethods.GetCursorPos(out var point);
        x = point.X;
        y = point.Y;
        return ok;
    }
}
