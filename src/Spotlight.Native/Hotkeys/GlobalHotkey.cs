using Spotlight.Native.Interop;

namespace Spotlight.Native.Hotkeys;

[Flags]
public enum HotkeyModifiers : uint
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Win = 0x8,
}

/// <summary>
/// System-wide hotkey. Registered against a dedicated thread's message queue (no window needed),
/// so it works regardless of which window has focus and never touches the UI thread.
/// </summary>
/// <remarks><see cref="Pressed"/> is raised on the hotkey thread: marshal to the UI thread before touching UI.</remarks>
public sealed class GlobalHotkey : IDisposable
{
    private const int HotkeyId = 0x5107;

    private Thread? _thread;
    private uint _threadId;

    public event EventHandler? Pressed;

    /// <summary>
    /// Registers the hotkey. Returns false (instead of throwing) when another app already owns the combination
    /// so the caller can surface it in settings.
    /// </summary>
    /// <param name="modifiers">Modifier keys.</param>
    /// <param name="virtualKey">Win32 virtual-key code, for example 0x20 for Space.</param>
    public bool TryRegister(HotkeyModifiers modifiers, uint virtualKey)
    {
        if (_thread is not null)
        {
            throw new InvalidOperationException("A hotkey is already registered; dispose it first.");
        }

        using var ready = new ManualResetEventSlim();
        var registered = false;

        var thread = new Thread(() =>
        {
            _threadId = NativeMethods.GetCurrentThreadId();
            registered = NativeMethods.RegisterHotKey(0, HotkeyId, (uint)modifiers | NativeMethods.ModNoRepeat, virtualKey);
            ready.Set();

            if (!registered)
            {
                return;
            }

            while (NativeMethods.GetMessage(out var message, 0, 0, 0) > 0)
            {
                if (message.Message == NativeMethods.WmHotkey)
                {
                    Pressed?.Invoke(this, EventArgs.Empty);
                }
            }

            NativeMethods.UnregisterHotKey(0, HotkeyId);
        })
        {
            IsBackground = true,
            Name = "Spotlight.Hotkey",
        };

        thread.Start();
        ready.Wait();

        if (registered)
        {
            _thread = thread;
        }

        return registered;
    }

    public void Dispose()
    {
        var thread = _thread;
        if (thread is null)
        {
            return;
        }

        _thread = null;
        NativeMethods.PostThreadMessage(_threadId, NativeMethods.WmQuit, 0, 0);
        thread.Join(TimeSpan.FromSeconds(1));
    }
}
