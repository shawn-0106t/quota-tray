using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using QuotaTray.Avalonia.Platform;

namespace QuotaTray.Avalonia.Views;

/// <summary>
/// The custom 188px tray menu (S2). All five rows are wired since S4: Open,
/// Refresh, Settings, Skills and Exit. The menu closes on deactivation, Escape,
/// Alt+F4 and after any item click.
/// </summary>
public partial class MenuWindow : Window
{
    private const double MenuHeightDip = 220;

    private bool _allowClose;

    public event Action? OpenRequested;
    public event Action? RefreshRequested;
    public event Action? SettingsRequested;
    public event Action? SkillsRequested;
    public event Action? ExitRequested;

    public MenuWindow()
    {
        InitializeComponent();
        OpenItem.PointerPressed += (_, _) => Choose(OpenRequested);
        RefreshItem.PointerPressed += (_, _) => Choose(RefreshRequested);
        SettingsItem.PointerPressed += (_, _) => Choose(SettingsRequested);
        SkillsItem.PointerPressed += (_, _) => Choose(SkillsRequested);
        ExitItem.PointerPressed += (_, _) => Choose(ExitRequested);
        Deactivated += (_, _) =>
        {
            DebugLog.Write($"Menu Deactivated allowClose={_allowClose} visible={IsVisible}");
            if (!_allowClose)
            {
                HideMenu();
            }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                HideMenu();
            }
        };
    }

    private void Choose(Action? action)
    {
        HideMenu();
        action?.Invoke();
    }

    internal void ShowAtCursor(NativeMethods.Point cursorPhysical)
    {
        if (!NativeMethods.TryGetMonitorAtPoint(cursorPhysical, out var workArea, out var scale)
            && Screens.Primary is { } primary)
        {
            workArea = new NativeMethods.Rect
            {
                Left = primary.WorkingArea.X,
                Top = primary.WorkingArea.Y,
                Right = primary.WorkingArea.Right,
                Bottom = primary.WorkingArea.Bottom,
            };
            scale = primary.Scaling > 0 ? primary.Scaling : RenderScaling;
        }

        Height = MenuHeightDip;
        Position = ScreenPlacement.PlaceMenuAtCursor(cursorPhysical, workArea, scale, MenuHeightDip);
        Show();
        Activate();
        if (TryGetPlatformHandle() is { Handle: var hwnd } && hwnd != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(hwnd);
        }

        // Show+Activate can briefly report Deactivated before the window is the
        // foreground window; the native foreground call settles it in this turn.
        Dispatcher.UIThread.Post(() =>
        {
            if (IsVisible)
            {
                Focus();
            }
        }, DispatcherPriority.Input);
    }

    public void HideMenu()
    {
        DebugLog.Write($"Menu HideMenu visible={IsVisible}");
        if (IsVisible)
        {
            Hide();
        }
    }

    /// <summary>Application exit is the only close path; user close requests hide.</summary>
    public void AllowClose()
    {
        _allowClose = true;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            HideMenu();
            return;
        }

        base.OnClosing(e);
    }
}
