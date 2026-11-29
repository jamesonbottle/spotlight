using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Spotlight.App.Services;
using Spotlight.Native.Hotkeys;

namespace Spotlight.App;

public partial class App : Application
{
    private const uint VkSpace = 0x20;

    private readonly ServiceProvider _services = ServiceConfiguration.Build();
    private GlobalHotkey? _hotkey;
    private LauncherWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => Debug.WriteLine($"Unhandled: {e.Exception}");
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        Exit += (_, _) => Shutdown();

        var dispatcher = DispatcherQueue.GetForCurrentThread();
        var window = _window = _services.GetRequiredService<LauncherWindow>();

        // The hotkey fires on its own thread; hop to the UI thread before touching the window.
        _hotkey = new GlobalHotkey();
        _hotkey.Pressed += (_, _) => dispatcher.TryEnqueue(window.Toggle);

        // A second launch redirects here instead of starting another copy.
        AppInstance.GetCurrent().Activated += (_, _) => dispatcher.TryEnqueue(window.ShowLauncher);

        var hotkeyRegistered = _hotkey.TryRegister(HotkeyModifiers.Alt, VkSpace);
        if (!hotkeyRegistered)
        {
            // Alt+Space is taken (the system window menu or another launcher). Show the window so the app is
            // still usable, and let the user re-launch the exe to bring it back until hotkey settings exist.
            Debug.WriteLine("Alt+Space could not be registered.");
        }

        window.ShowLauncher();

        try
        {
            await _services.GetRequiredService<IndexingService>().StartAsync();
        }
#pragma warning disable CA1031 // A broken index must not prevent launching apps.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Debug.WriteLine($"Index failed to start: {ex}");
        }
    }

    private void Shutdown()
    {
        _hotkey?.Dispose();
        _services.Dispose();
    }
}
