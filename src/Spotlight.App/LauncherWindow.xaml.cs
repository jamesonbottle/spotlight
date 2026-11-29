using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Spotlight.App.ViewModels;
using Spotlight.Core.Models;
using Spotlight.Native.Interop;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.System;
using Windows.UI.Core;
using WinRT.Interop;

namespace Spotlight.App;

/// <summary>
/// The launcher surface: a borderless, always-on-top, acrylic window that is created once and then only shown
/// and hidden, so the hotkey feels instant.
/// </summary>
public sealed partial class LauncherWindow : Window
{
    private const int WidthDips = 680;
    private const int HeightDips = 460;
    private const double TopOffsetFraction = 0.2;

    public LauncherWindow(LauncherViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ViewModel = viewModel;
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SystemBackdrop = new DesktopAcrylicBackdrop();

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(hasBorder: false, hasTitleBar: false);
            presenter.IsAlwaysOnTop = true;
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
        }

        AppWindow.IsShownInSwitchers = false;

        Activated += OnActivated;
        ViewModel.ResultsChanged += (_, _) => ResultList.SelectedIndex = ViewModel.Results.Count > 0 ? 0 : -1;
        ViewModel.CopyRequested += (_, text) => CopyToClipboard(text);
        ViewModel.QuitRequested += (_, _) => Application.Current.Exit();
    }

    public LauncherViewModel ViewModel { get; }

    public void Toggle()
    {
        if (AppWindow.IsVisible)
        {
            HideLauncher();
        }
        else
        {
            ShowLauncher();
        }
    }

    public void ShowLauncher()
    {
        PositionOnActiveMonitor();
        AppWindow.Show();
        Activate();
        SearchBox.Focus(FocusState.Programmatic);
        SearchBox.SelectAll();
    }

    public void HideLauncher()
    {
        AppWindow.Hide();

        // Drop the query and results so a hidden launcher holds no UI state or search work.
        SearchBox.Text = string.Empty;
        ViewModel.Reset();
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated && AppWindow.IsVisible)
        {
            HideLauncher();
        }
    }

    private async void SearchBox_TextChanged(object sender, TextChangedEventArgs e) =>
        await ViewModel.UpdateQueryAsync(SearchBox.Text);

    private async void SearchBox_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Down:
                MoveSelection(1);
                e.Handled = true;
                break;

            case VirtualKey.Up:
                MoveSelection(-1);
                e.Handled = true;
                break;

            case VirtualKey.Escape:
                HideLauncher();
                e.Handled = true;
                break;

            case VirtualKey.Enter when ResultList.SelectedItem is SearchResult selected:
                e.Handled = true;
                await ActivateAsync(selected, ModeFromModifiers());
                break;
        }
    }

    private async void ResultList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SearchResult clicked)
        {
            await ActivateAsync(clicked, ActivationMode.Open);
        }
    }

    private async Task ActivateAsync(SearchResult result, ActivationMode mode)
    {
        if (await ViewModel.ActivateAsync(result, mode))
        {
            HideLauncher();
        }
    }

    private void MoveSelection(int delta)
    {
        var count = ViewModel.Results.Count;
        if (count == 0)
        {
            return;
        }

        var next = Math.Clamp(ResultList.SelectedIndex + delta, 0, count - 1);
        ResultList.SelectedIndex = next;
        ResultList.ScrollIntoView(ResultList.SelectedItem);
    }

    // Enter = open, Ctrl+Enter = reveal in Explorer, Ctrl+Shift+Enter = run as administrator.
    private static ActivationMode ModeFromModifiers()
    {
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
        var shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);

        return (ctrl, shift) switch
        {
            (true, true) => ActivationMode.RunAsAdministrator,
            (true, false) => ActivationMode.Reveal,
            _ => ActivationMode.Open,
        };
    }

    private static void CopyToClipboard(string text)
    {
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
    }

    /// <summary>Centers the window horizontally on the monitor under the cursor, in the upper part of its work area.</summary>
    private void PositionOnActiveMonitor()
    {
        var area = Cursor.TryGetPosition(out var x, out var y)
            ? DisplayArea.GetFromPoint(new PointInt32(x, y), DisplayAreaFallback.Nearest)
            : DisplayArea.Primary;
        var work = area.WorkArea;

        // Move first so the window's DPI reflects the target monitor, then size and place it using that scale.
        AppWindow.Move(new PointInt32(work.X, work.Y));
        var scale = Dpi.ScaleForWindow(WindowNative.GetWindowHandle(this));
        var width = (int)(WidthDips * scale);
        var height = (int)(HeightDips * scale);

        AppWindow.MoveAndResize(new RectInt32(
            work.X + ((work.Width - width) / 2),
            work.Y + (int)(work.Height * TopOffsetFraction),
            width,
            height));
    }
}
