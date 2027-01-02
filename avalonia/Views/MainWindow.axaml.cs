using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using QuotaTray.Avalonia.Models;
using QuotaTray.Avalonia.Platform;

namespace QuotaTray.Avalonia.Views;

public partial class MainWindow : Window
{
    private const double PanelWidth = 424;
    private const double PanelMargin = 28;
    private const double PanelGap = 12;
    private const double ShadowRoom = 2 * PanelMargin;
    private const double CardContentWidth = 368 - 2;

    private readonly AppOptions _options;
    private readonly TranslateTransform _shellMove = new();
    private KimiPanelData _kimi;
    private DeepSeekPanelData _deepSeek;
    private ProviderTab _tab;
    private int _dwmCornerHr = int.MinValue;

    // Panel lifecycle. _panelShown stays true for the whole hide animation so the
    // tray toggle sees "still visible" (same as Tauri's is_visible during fade).
    private bool _realized;
    private bool _panelShown;
    private bool _hiding;
    private bool _allowClose;
    private bool _suppressAutoHide;
    private bool _childWindowOpen;
    private double _panelOpacity;
    private double _panelTranslate = 16;
    private DateTime _lastHideUtc = DateTime.MinValue;
    private int _panelAnimGen;
    private DispatcherTimer? _panelTimer;
    private Stopwatch? _panelClock;

    // Tab motion.
    private bool _tabSwitching;
    private int _tabAnimGen;
    private DispatcherTimer? _tabTimer;
    private Stopwatch? _tabClock;
    private double _tabP0;
    private double _tabEnd;
    private bool _tabGrow;
    private double _cardChrome;
    private double _naturalWindowHeight;
    private double _maxWindowHeight;
    private bool _clamped;
    private (KimiPanelData Kimi, DeepSeekPanelData DeepSeek)? _pendingData;

    public event Action? RefreshRequested;
    public event Action? ExitRequested;
    public event Action? ConsoleRequested;
    public event Action? SettingsRequested;
    public event Action<ProviderTab>? TabChanged;

    public bool IsPanelOpen => _panelShown;
    public bool IsHiding => _hiding;
    public DateTime LastHideUtc => _lastHideUtc;
    public ProviderTab CurrentTab => _tab;

    /// <summary>Designer / parameterless entry point: debug defaults only.</summary>
    public MainWindow() : this(AppOptions.Default)
    {
    }

    public MainWindow(AppOptions options)
    {
        _options = options;
        InitializeComponent();
        _suppressAutoHide = options.DisableAutoHide;
        Shell.RenderTransform = _shellMove;
        ApplyPanelVisual();

        if (options.Source == PanelDataSource.Sample)
        {
            _kimi = SampleData.Kimi(options.KimiState);
            _deepSeek = SampleData.DeepSeek(options.DeepSeekState);
        }
        else
        {
            _kimi = PanelDataFactory.EmptyKimi();
            _deepSeek = PanelDataFactory.EmptyDeepSeek();
        }

        _tab = options.Tab;
        DebugLog.Write($"MainWindow initial tab={_tab} theme={options.Theme}");
        KimiView.Render(_kimi);
        DeepSeekView.Render(_deepSeek);

        KimiTab.PointerPressed += (_, _) => SwitchTab(ProviderTab.Kimi);
        DeepSeekTab.PointerPressed += (_, _) => SwitchTab(ProviderTab.DeepSeek);
        ConsoleAction.PointerPressed += (_, _) => ConsoleRequested?.Invoke();
        RefreshAction.PointerPressed += (_, _) => RefreshRequested?.Invoke();
        SettingsAction.PointerPressed += (_, _) => SettingsRequested?.Invoke();
        ExitAction.PointerPressed += (_, _) => ExitRequested?.Invoke();

        Deactivated += (_, _) =>
        {
            if (!_allowClose && !_suppressAutoHide && _panelShown && !_hiding)
            {
                HidePanel();
            }
        };

        ApplyTabFinal();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        // PLAN §3.1 / T08: every window opts out of DWM auto-rounding; the card
        // paints its own 12px corners on the transparent window.
        DisableDwmRoundedCorners();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            HidePanel();
            return;
        }

        base.OnClosing(e);
    }

    /// <summary>Application exit is the only close path; user close requests hide.</summary>
    public void AllowClose()
    {
        _allowClose = true;
    }

    /// <summary>Suppress focus-loss hiding while a child window (S4) is open.</summary>
    public void SetChildWindowOpen(bool open)
    {
        _childWindowOpen = open;
        _suppressAutoHide = _options.DisableAutoHide || _childWindowOpen;
    }

    /// <summary>Replace the visible content (live probe results, or S1 samples).</summary>
    public void ApplyData(KimiPanelData kimi, DeepSeekPanelData deepSeek)
    {
        if (_tabSwitching)
        {
            _pendingData = (kimi, deepSeek);
            return;
        }

        _kimi = kimi;
        _deepSeek = deepSeek;
        RenderData();
        if (_panelShown && IsVisible && !_hiding && _realized)
        {
            UpdateLayout();
            RefreshNaturalLayout();
        }
    }

    private void RenderData()
    {
        KimiView.Render(_kimi);
        DeepSeekView.Render(_deepSeek);
        ApplyStamp();
    }

    // ------------------------------------------------------------------
    // Show / hide (PLAN §3.6)
    // ------------------------------------------------------------------

    /// <summary>Show and focus the panel, pre-sized before the first visible frame.</summary>
    public void ShowPanel()
    {
        DebugLog.Write($"ShowPanel enter shown={_panelShown} visible={IsVisible} hiding={_hiding}");
        if (_panelShown && IsVisible && !_hiding)
        {
            Activate();
            return;
        }

        if (_tabSwitching)
        {
            SettleTab();
        }

        var gen = ++_panelAnimGen;
        StopPanelTimer();
        var resumingFromHide = _hiding;
        _hiding = false;
        _panelShown = true;

        if (!resumingFromHide)
        {
            // A fresh show starts from the CSS initial state: opacity 0, 16px down.
            _panelOpacity = 0;
            _panelTranslate = 16;
            ApplyPanelVisual();
        }

        if (!_realized)
        {
            _realized = true;
            Show();
        }
        else if (!IsVisible)
        {
            Show();
        }

        // The shell is transparent at this point, so the layout pass and any
        // size correction cannot flash. After the first show, UpdateLayout also
        // sizes content that changed while the window was hidden.
        UpdateLayout();
        RefreshNaturalLayout();
        DebugLog.Write($"ShowPanel sized height={Height} pos={Position} natural={_naturalWindowHeight} max={_maxWindowHeight}");
        Activate();
        if (TryGetPlatformHandle() is { Handle: var hwnd } && hwnd != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(hwnd);
        }

        StartPanelShow(gen);
        _ = ReportWhenSettledAsync();
    }

    public void HidePanel()
    {
        if (!_panelShown || _hiding)
        {
            return;
        }

        if (_tabSwitching)
        {
            SettleTab();
        }

        _hiding = true;
        var gen = ++_panelAnimGen;
        StopPanelTimer();
        _panelClock = Stopwatch.StartNew();
        var fromOpacity = _panelOpacity;
        var fromTranslate = _panelTranslate;
        _panelTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
        _panelTimer.Tick += (_, _) => TickHide(gen, fromOpacity, fromTranslate);
        _panelTimer.Start();
        TickHide(gen, fromOpacity, fromTranslate);
    }

    private void TickHide(int gen, double fromOpacity, double fromTranslate)
    {
        if (gen != _panelAnimGen || !_hiding)
        {
            return;
        }

        var elapsed = _panelClock?.Elapsed.TotalMilliseconds ?? 0;
        _panelOpacity = Motion.Lerp(fromOpacity, 0, Motion.Clamp01(elapsed / Motion.PanelHideOpacityMs));
        var move = Motion.PanelExit.At(Motion.Clamp01(elapsed / Motion.PanelHideMoveMs));
        _panelTranslate = Motion.Lerp(fromTranslate, 12, move);
        ApplyPanelVisual();
        if (elapsed >= Motion.PanelHideFinishMs)
        {
            FinishHide(gen);
        }
    }

    private void FinishHide(int gen)
    {
        if (gen != _panelAnimGen || !_hiding)
        {
            return;
        }

        StopPanelTimer();
        _hiding = false;
        _panelShown = false;
        _panelOpacity = 0;
        _panelTranslate = 16;
        ApplyPanelVisual();
        Hide();
        _lastHideUtc = DateTime.UtcNow;
    }

    private void StartPanelShow(int gen)
    {
        StopPanelTimer();
        _panelClock = Stopwatch.StartNew();
        var startOpacity = _panelOpacity;
        var startTranslate = _panelTranslate;
        _panelTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
        _panelTimer.Tick += (_, _) =>
        {
            if (gen != _panelAnimGen || !_panelShown || _hiding || _panelClock is null)
            {
                return;
            }

            var elapsed = _panelClock.Elapsed.TotalMilliseconds;
            _panelOpacity = Motion.Lerp(startOpacity, 1, Motion.Clamp01(elapsed / Motion.PanelShowOpacityMs));
            var move = Motion.PanelEnter.At(Motion.Clamp01(elapsed / Motion.PanelShowMoveMs));
            _panelTranslate = Motion.Lerp(startTranslate, 0, move);
            ApplyPanelVisual();
            if (elapsed >= Motion.PanelShowMoveMs)
            {
                _panelOpacity = 1;
                _panelTranslate = 0;
                ApplyPanelVisual();
                DebugLog.Write($"Panel show complete height={Height}");
                StopPanelTimer();
            }
        };
        _panelTimer.Start();
    }

    private void StopPanelTimer()
    {
        if (_panelTimer is not null)
        {
            _panelTimer.Stop();
            _panelTimer = null;
        }

        _panelClock = null;
    }

    private void ApplyPanelVisual()
    {
        Shell.Opacity = _panelOpacity;
        _shellMove.Y = _panelTranslate;
    }

    // ------------------------------------------------------------------
    // Provider tabs and motion (PLAN §3.6)
    // ------------------------------------------------------------------

    private void SwitchTab(ProviderTab next)
    {
        if (_tabSwitching)
        {
            SettleTab();
        }

        if (next == _tab)
        {
            return;
        }

        if (!_realized || !IsVisible)
        {
            _tab = next;
            ApplyTabFinal();
            TabChanged?.Invoke(next);
            return;
        }

        // Make sure both natural heights are measured against the settled layout.
        UpdateLayout();
        RefreshNaturalLayout();
        var prev = _tab;
        Control prevPane = prev == ProviderTab.Kimi ? KimiView : DeepSeekView;
        Control nextPane = next == ProviderTab.Kimi ? KimiView : DeepSeekView;
        _tabP0 = MeasurePaneHeight(prevPane);
        _tabEnd = MeasurePaneHeight(nextPane);
        _tabGrow = _tabEnd > _tabP0 + 0.01;

        if (Math.Abs(_tabEnd - _tabP0) < 0.01)
        {
            _tab = next;
            ApplyTabFinal();
            RefreshNaturalLayout();
            TabChanged?.Invoke(next);
            return;
        }

        _tab = next;
        SetTabSelection(next);
        // The stamp belongs to the content, so it flips with the panes.
        ApplyStamp();
        TabChanged?.Invoke(next);

        var currentHeight = Height;
        var preWindow = Math.Min(
            _maxWindowHeight,
            Math.Max(currentHeight, _cardChrome + Math.Max(_tabP0, _tabEnd) + ShadowRoom));
        PaneScroller.MaxHeight = IsClampNeeded(_cardChrome + Math.Max(_tabP0, _tabEnd) + ShadowRoom)
            ? Math.Max(0, _maxWindowHeight - ShadowRoom - _cardChrome)
            : double.PositiveInfinity;
        PanesHost.Height = _tabP0;
        Height = preWindow;
        UpdateLayout();
        PinToWorkArea(preWindow);

        prevPane.IsVisible = true;
        nextPane.IsVisible = true;
        prevPane.Opacity = 1;
        nextPane.Opacity = 0;

        _tabSwitching = true;
        var gen = ++_tabAnimGen;
        StopTabTimer();
        _tabClock = Stopwatch.StartNew();
        var duration = _tabGrow ? Motion.TabGrowMs : Motion.TabShrinkMs;
        _tabTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
        _tabTimer.Tick += (_, _) =>
        {
            if (gen != _tabAnimGen || !_tabSwitching || _tabClock is null)
            {
                return;
            }

            var elapsed = _tabClock.Elapsed.TotalMilliseconds;
            var progress = Motion.Clamp01(elapsed / duration);
            var eased = (_tabGrow ? Motion.TabEnter : Motion.TabExit).At(progress);
            var height = Motion.Lerp(_tabP0, _tabEnd, eased);
            PanesHost.Height = height;

            var fade = Motion.Clamp01(elapsed / Motion.TabFadeMs);
            var outgoing = prevPane;
            var incoming = nextPane;
            outgoing.Opacity = 1 - Motion.TabExit.At(fade);
            incoming.Opacity = Motion.TabEnter.At(fade);

            if (elapsed >= Math.Max(duration, Motion.TabFadeMs))
            {
                SettleTab();
            }
        };
        _tabTimer.Start();
    }

    private bool IsClampNeeded(double naturalWindowHeight)
    {
        return naturalWindowHeight > _maxWindowHeight + 0.5;
    }

    /// <summary>Snap to the current tab and cancel the running motion generation.</summary>
    private void SettleTab()
    {
        if (!_tabSwitching)
        {
            return;
        }

        StopTabTimer();
        _tabAnimGen++;
        _tabSwitching = false;
        KimiView.Opacity = 1;
        DeepSeekView.Opacity = 1;
        ApplyTabFinal();

        if (_pendingData is { } pending)
        {
            _pendingData = null;
            _kimi = pending.Kimi;
            _deepSeek = pending.DeepSeek;
            KimiView.Render(_kimi);
            DeepSeekView.Render(_deepSeek);
        }

        if (_realized && IsVisible)
        {
            UpdateLayout();
            RefreshNaturalLayout();
            ApplyStamp();
        }
    }

    private void StopTabTimer()
    {
        if (_tabTimer is not null)
        {
            _tabTimer.Stop();
            _tabTimer = null;
        }

        _tabClock = null;
    }

    private void ApplyTabFinal()
    {
        var kimi = _tab == ProviderTab.Kimi;
        KimiView.IsVisible = kimi;
        DeepSeekView.IsVisible = !kimi;
        KimiView.Opacity = 1;
        DeepSeekView.Opacity = 1;
        SetTabSelection(_tab);
        ApplyStamp();
    }

    private void SetTabSelection(ProviderTab tab)
    {
        var kimi = tab == ProviderTab.Kimi;
        SetClass(KimiTab, "active", kimi);
        SetClass(KimiTabText, "selected", kimi);
        SetClass(DeepSeekTab, "active", !kimi);
        SetClass(DeepSeekTabText, "selected", !kimi);
    }

    private void ApplyStamp()
    {
        var kimi = _tab == ProviderTab.Kimi;
        Stamp.Text = kimi ? _kimi.StampText : _deepSeek.StampText;
        SetClass(Stamp, "bad", kimi ? _kimi.StampIsError : _deepSeek.StampIsError);
    }

    // ------------------------------------------------------------------
    // Content-driven height and bottom-right anchoring (PLAN §4)
    // ------------------------------------------------------------------

    private double MeasurePaneHeight(Control pane)
    {
        var wasVisible = pane.IsVisible;
        if (!wasVisible)
        {
            pane.IsVisible = true;
        }

        var width = PanesHost.Bounds.Width > 1 ? PanesHost.Bounds.Width : CardContentWidth;
        pane.InvalidateMeasure();
        pane.Measure(new Size(width, double.PositiveInfinity));
        var height = pane.DesiredSize.Height;
        if (!wasVisible)
        {
            pane.IsVisible = false;
        }

        return height;
    }

    /// <summary>
    /// Lay out the active pane at its natural height, clamp the window to the
    /// primary work area, cap the scrolling region when clamped, and pin the
    /// bottom-right corner. Mirrors reportHeight() + apply_panel_size().
    /// </summary>
    private void RefreshNaturalLayout()
    {
        DebugLog.Write("RefreshNaturalLayout enter");
        var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        if (screen is null)
        {
            return;
        }

        var scale = screen.Scaling > 0 ? screen.Scaling : RenderScaling;
        if (scale <= 0)
        {
            scale = 1;
        }

        var wa = screen.WorkingArea;
        _maxWindowHeight = wa.Height / scale - 2 * PanelGap;
        Control pane = _tab == ProviderTab.Kimi ? KimiView : DeepSeekView;
        var paneHeight = MeasurePaneHeight(pane);

        // The fixed chrome (border + header + footer) only changes with fonts/
        // DPI, so measure it once with the pane cell collapsed. Collapsing on
        // every refresh would clamp a scrolled pane's offset back to the top.
        if (_cardChrome <= 0)
        {
            PaneScroller.MaxHeight = double.PositiveInfinity;
            PanesHost.Height = 0;
            UpdateLayout();
            var fallbackChrome = Header.DesiredSize.Height + Footer.DesiredSize.Height + 2;
            var measuredChrome = Card.Bounds.Height > 0 ? Card.Bounds.Height : fallbackChrome;
            _cardChrome = Math.Max(0, measuredChrome >= fallbackChrome - 1 ? measuredChrome : fallbackChrome);
        }

        _naturalWindowHeight = _cardChrome + paneHeight + ShadowRoom;
        _clamped = _naturalWindowHeight > _maxWindowHeight + 0.5;
        var finalWindow = _clamped ? _maxWindowHeight : _naturalWindowHeight;

        if (_clamped)
        {
            PaneScroller.MaxHeight = Math.Max(0, _maxWindowHeight - ShadowRoom - _cardChrome);
        }
        else
        {
            PaneScroller.MaxHeight = double.PositiveInfinity;
        }

        PanesHost.Height = paneHeight;
        Height = finalWindow;
        UpdateLayout();
        PinToWorkArea(finalWindow);
        DebugLog.Write($"RefreshNaturalLayout done pane={paneHeight} card={Card.Bounds.Height} final={finalWindow}");
    }

    private void PinToWorkArea(double windowHeightDip)
    {
        var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        if (screen is null)
        {
            return;
        }

        var scale = screen.Scaling > 0 ? screen.Scaling : RenderScaling;
        if (scale <= 0 || windowHeightDip <= 0)
        {
            return;
        }

        var wa = screen.WorkingArea;
        var x = (int)Math.Round(wa.Right - (PanelWidth + PanelGap - PanelMargin) * scale);
        var y = (int)Math.Round(wa.Bottom - (windowHeightDip + PanelGap - PanelMargin) * scale);
        var target = new PixelPoint(x, y);
        if (Position != target)
        {
            Position = target;
        }
    }

    private void DisableDwmRoundedCorners()
    {
        var handle = TryGetPlatformHandle();
        if (handle is null || handle.Handle == IntPtr.Zero)
        {
            return;
        }

        _dwmCornerHr = NativeMethods.TryDisableRoundedCorners(handle.Handle);
    }

    private async Task ReportWhenSettledAsync()
    {
        if (_options.ReportPath is not { } path)
        {
            return;
        }

        DebugLog.Write("ReportWhenSettled waiting");
        try
        {
            // Let layout, the content-driven resize and the bottom-right re-pin land.
            await Task.Delay(700);
            DebugLog.Write("ReportWhenSettled awake");
            if (!IsVisible)
            {
                DebugLog.Write("ReportWhenSettled skipped (not visible)");
                return;
            }

            UpdateLayout();
            WriteReport(path);
            DebugLog.Write("ReportWhenSettled written " + path);
        }
        catch (Exception ex)
        {
            DebugLog.Write("ReportWhenSettled failed: " + ex);
        }
    }

    private void WriteReport(string path)
    {
        var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        var scale = RenderScaling > 0 ? RenderScaling : 1;
        var screenScale = screen?.Scaling ?? scale;
        var wa = screen?.WorkingArea ?? default;
        var h = ClientSize.Height;
        var card = Card.Bounds;
        var shell = Shell.Bounds;
        var position = Position;
        var handle = TryGetPlatformHandle();
        var hwnd = handle?.Handle ?? IntPtr.Zero;
        var windowDpi = NativeMethods.TryGetWindowDpi(hwnd, out var dpi) ? dpi : 0;
        var stamp = _tab == ProviderTab.Kimi ? _kimi.StampText : _deepSeek.StampText;

        var report = new Dictionary<string, object?>
        {
            ["options"] = new Dictionary<string, object?>
            {
                ["theme"] = _options.Theme,
                ["tab"] = _options.Tab.ToString().ToLowerInvariant(),
                ["kimi"] = _options.KimiState.ToString().ToLowerInvariant(),
                ["deepseek"] = _options.DeepSeekState.ToString(),
                ["source"] = _options.Source.ToString().ToLowerInvariant(),
            },
            ["themeVariants"] = new Dictionary<string, object?>
            {
                ["requested"] = _options.Theme,
                ["actual"] = ActualThemeVariant.ToString(),
            },
            ["screen"] = new Dictionary<string, object?>
            {
                ["scaling"] = screenScale,
                ["renderScaling"] = scale,
                ["bounds"] = Rect(screen?.Bounds),
                ["workArea"] = Rect(wa),
            },
            ["window"] = new Dictionary<string, object?>
            {
                ["handle"] = hwnd.ToInt64(),
                ["dpi"] = windowDpi,
                ["positionX"] = position.X,
                ["positionY"] = position.Y,
                ["clientWidthDip"] = ClientSize.Width,
                ["clientHeightDip"] = ClientSize.Height,
                ["clientWidthPx"] = Math.Round(ClientSize.Width * scale),
                ["clientHeightPx"] = Math.Round(ClientSize.Height * scale),
                ["shellWidthDip"] = shell.Width,
                ["shellHeightDip"] = shell.Height,
                ["expectedX"] = (int)Math.Round(wa.Right - (PanelWidth + PanelGap - PanelMargin) * screenScale),
                ["expectedY"] = (int)Math.Round(wa.Bottom - (h + PanelGap - PanelMargin) * screenScale),
                ["dwmDisableRoundHr"] = _dwmCornerHr,
                ["panelOpen"] = _panelShown,
                ["hiding"] = _hiding,
                ["tabSwitching"] = _tabSwitching,
                ["clamped"] = _clamped,
                ["naturalWindowHeightDip"] = _naturalWindowHeight,
                ["maxWindowHeightDip"] = _maxWindowHeight,
                ["paneHeightDip"] = PanesHost.Bounds.Height,
                ["cardChromeDip"] = _cardChrome,
                ["headerBoundsHeight"] = Header.Bounds.Height,
                ["headerDesiredHeight"] = Header.DesiredSize.Height,
                ["footerBoundsHeight"] = Footer.Bounds.Height,
                ["footerDesiredHeight"] = Footer.DesiredSize.Height,
                ["paneScrollerBoundsHeight"] = PaneScroller.Bounds.Height,
                ["scrollerMaxHeightDip"] = double.IsFinite(PaneScroller.MaxHeight) ? PaneScroller.MaxHeight : (double?)null,
                ["shellOpacity"] = Shell.Opacity,
                ["shellTranslateY"] = _shellMove.Y,
            },
            ["card"] = new Dictionary<string, object?>
            {
                ["x"] = card.X,
                ["y"] = card.Y,
                ["width"] = card.Width,
                ["height"] = card.Height,
                ["expectedWindowHeightDip"] = card.Height + ShadowRoom,
                ["shadowRoom"] = ShadowRoom,
            },
            ["state"] = new Dictionary<string, object?>
            {
                ["tab"] = _tab.ToString().ToLowerInvariant(),
                ["stamp"] = stamp,
            },
        };

        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(full, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static Dictionary<string, double> Rect(PixelRect? rect) => rect is { } r
        ? new Dictionary<string, double> { ["x"] = r.X, ["y"] = r.Y, ["width"] = r.Width, ["height"] = r.Height }
        : new Dictionary<string, double>();

    private static void SetClass(StyledElement element, string name, bool on)
    {
        if (on)
        {
            if (!element.Classes.Contains(name))
            {
                element.Classes.Add(name);
            }
        }
        else
        {
            element.Classes.Remove(name);
        }
    }
}
