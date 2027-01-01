// S2 DPI spike: 424 logical px wide, content-measured height + 56 logical px
// of shadow room, transparent borderless window, BoxShadow (0 8 18 #1F000000),
// optional DwmSetWindowAttribute(hwnd, 33, DWMWCP_DONOTROUND=1), pinned to the
// bottom-right of the primary work area with panel.rs's formula.
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace DpiWindowProbe;

internal sealed class ProbeWindow : Window
{
    private const double PanelWidth = 424.0;
    private const double PanelMargin = 28.0;
    private const double PanelGap = 12.0;
    private const double ShadowRoom = 56.0;

    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpDoNotRound = 1;
    private const int DwmwaExtendedFrameBounds = 9;
    private const uint SpiGetWorkArea = 0x0030;

    private readonly ProbeOptions _options;
    private readonly Border _card;
    private double _windowHeight;
    private IntPtr _hwnd;
    private readonly StringBuilder _log = new();
    private readonly Dictionary<string, object?> _data = new();

    public ProbeWindow(ProbeOptions options)
    {
        _options = options;

        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        Width = PanelWidth;

        _card = BuildCard();
        // Provisional size only: the real content height is measured from the
        // attached visual tree at Loaded priority (font metrics are only final
        // once the control has been laid out inside the window).
        _windowHeight = 460.0;
        Height = _windowHeight;
        Content = _card;
        Position = new PixelPoint(-10000, -10000);
        Log("constructor: provisional height=460, provisional position=(-10000,-10000); final size/position applied after first layout");

        Opened += OnOpened;
    }

    private static Border BuildCard()
    {
        var ink1 = new SolidColorBrush(Color.Parse("#1B1A1F"));
        var ink2 = new SolidColorBrush(Color.Parse("#6B6875"));
        var hair = new SolidColorBrush(Color.Parse("#E7E5EC"));
        var accent = new SolidColorBrush(Color.Parse("#8C74B1"));

        TextBlock Text(string text, double size, IBrush brush, FontWeight? weight = null)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = size,
                Foreground = brush,
                FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI, Microsoft YaHei"),
                FontWeight = weight ?? FontWeight.Normal,
            };
            return tb;
        }

        var stack = new StackPanel { Spacing = 10 };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(Text("Quota Tray", 13, ink1, FontWeight.SemiBold));
        var stamp = Text("Updated 22:41", 10.5, ink2);
        Grid.SetColumn(stamp, 1);
        header.Children.Add(stamp);
        stack.Children.Add(header);

        var tab = new Border
        {
            Height = 30,
            CornerRadius = new CornerRadius(9),
            Background = new SolidColorBrush(Color.Parse("#F1EFF5")),
            Child = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Children =
                {
                    Text("Kimi", 11, ink1, FontWeight.SemiBold),
                    Text("   ·   ", 11, ink2),
                    Text("DeepSeek", 11, ink2),
                },
            },
        };
        stack.Children.Add(tab);

        for (var i = 1; i <= 4; i++)
        {
            var row = new Border
            {
                Height = 46,
                CornerRadius = new CornerRadius(10),
                BorderBrush = hair,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 0, 12, 0),
                Child = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                    Children =
                    {
                        Text(i == 1 ? "5-hour window" : i == 2 ? "Monthly window" : i == 3 ? "DeepSeek balance" : "Placeholder row " + i, 11, ink1),
                        PlaceRight(Text(i == 1 ? "5%" : i == 2 ? "2%" : i == 3 ? "¥12.34" : "—", 11, i == 4 ? ink2 : accent, FontWeight.SemiBold)),
                    },
                },
            };
            stack.Children.Add(row);
        }

        stack.Children.Add(Text("S2 DPI spike placeholder content (no real data)", 10.5, ink2));

        return new Border
        {
            Width = 368.0,
            Margin = new Thickness(PanelMargin),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            CornerRadius = new CornerRadius(12),
            BorderBrush = hair,
            BorderThickness = new Thickness(1),
            Background = Brushes.White,
            BoxShadow = new BoxShadows(new BoxShadow
            {
                OffsetX = 0,
                OffsetY = 8,
                Blur = 18,
                Spread = 0,
                Color = Color.FromArgb(0x1F, 0x00, 0x00, 0x00),
            }),
            Padding = new Thickness(16, 14, 16, 14),
            Child = stack,
        };
    }

    private static Control PlaceRight(Control control)
    {
        Grid.SetColumn(control, 1);
        control.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
        control.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        return control;
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        _hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        Log($"opened: hwnd=0x{_hwnd.ToInt64():X}; waiting for first layout pass");
        Dispatcher.UIThread.Post(AfterFirstLayout, DispatcherPriority.Loaded);
    }

    private void AfterFirstLayout()
    {
        // Content height = the card's laid-out border box (margin excluded).
        var contentHeight = _card.Bounds.Height;
        if (contentHeight <= 0)
        {
            _card.Measure(new Size(368.0, double.PositiveInfinity));
            contentHeight = _card.DesiredSize.Height - 2 * PanelMargin;
        }

        _windowHeight = contentHeight + ShadowRoom;
        Height = _windowHeight;
        var dpi = GetDpiForSystem();
        var scale = dpi / 96.0;
        var wa = GetWorkArea();
        var left = (int)Math.Round(wa.Right - (PanelWidth + PanelGap - PanelMargin) * scale);
        var top = (int)Math.Round(wa.Bottom - (_windowHeight + PanelGap - PanelMargin) * scale);
        Position = new PixelPoint(left, top);
        Log($"afterFirstLayout: cardBounds={_card.Bounds}; contentHeight={contentHeight:F4}; finalWindowHeight={_windowHeight:F4}; scale={scale:F4}; workArea=({wa.Left},{wa.Top},{wa.Right},{wa.Bottom}); position=({left},{top})");
        LayoutUpdated += OnFinalLayoutUpdated;
    }

    private void OnFinalLayoutUpdated(object? sender, EventArgs e)
    {
        LayoutUpdated -= OnFinalLayoutUpdated;
        Dispatcher.UIThread.Post(FinalizeMeasurements, DispatcherPriority.Background);
    }

    private void FinalizeMeasurements()
    {
        try
        {
            MeasureAndLog(_hwnd);
        }
        catch (Exception ex)
        {
            Log("EXCEPTION during measurement: " + ex);
        }

        // Let Avalonia paint a few frames, then publish ready.json and wait for
        // the capture script to save its screenshot and write the exit flag.
        var readyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        readyTimer.Tick += (_, _) =>
        {
            readyTimer.Stop();
            var ready = new Dictionary<string, object?>
            {
                ["mode"] = _options.Mode,
                ["hwnd"] = "0x" + _hwnd.ToInt64().ToString("X"),
                ["windowRect"] = _data.GetValueOrDefault("win32.windowRect"),
                ["screen"] = _data.GetValueOrDefault("win32.screen"),
                ["captureRegion"] = BuildCaptureRegion(_hwnd),
                ["display"] = _data.GetValueOrDefault("display"),
            };
            if (!string.IsNullOrEmpty(_options.ReadyPath))
            {
                File.WriteAllText(_options.ReadyPath, JsonSerializer.Serialize(ready, JsonOpts));
            }

            var deadline = Environment.TickCount64 + 15000;
            var waitTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            waitTimer.Tick += (_, _) =>
            {
                var stopRequested = !string.IsNullOrEmpty(_options.ExitFlagPath) && File.Exists(_options.ExitFlagPath);
                if (stopRequested || Environment.TickCount64 > deadline)
                {
                    waitTimer.Stop();
                    Log($"closing: stopRequested={stopRequested} timeout={Environment.TickCount64 > deadline}");
                    WriteOutput();
                    Close();
                }
            };
            waitTimer.Start();
        };
        readyTimer.Start();
    }

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private void MeasureAndLog(IntPtr hwnd)
    {
        var dpiSystem = GetDpiForSystem();
        var dpiWindow = GetDpiForWindow(hwnd);
        var scaleWin = dpiWindow / 96.0;
        var renderScaling = RenderScaling;
        var primary = Screens.Primary;
        var wa = GetWorkArea();
        var waAv = primary?.WorkingArea ?? default;

        Log($"os={RuntimeInformation.OSDescription}; version={Environment.OSVersion.Version}");
        Log($"hwnd=0x{hwnd.ToInt64():X}");
        Log($"dpi.GetDpiForSystem={dpiSystem} ({(dpiSystem / 96.0):F4}); dpi.GetDpiForWindow={dpiWindow} ({scaleWin:F4}); RenderScaling={renderScaling:F4}; Screens.Primary.Scaling={(primary?.Scaling.ToString("F4") ?? "null")}");
        Log($"avalonia.Screens.Primary.Bounds={primary?.Bounds}; WorkingArea={waAv}");
        Log($"win32.SPI_GETWORKAREA=({wa.Left},{wa.Top},{wa.Right},{wa.Bottom}); GetSystemMetrics screen={GetSystemMetrics(0)}x{GetSystemMetrics(1)}");
        Log($"avalonia.Position={Position}; Bounds={Bounds}; ClientSize={ClientSize}; FrameSize={FrameSize}");

        // DWM corner preference.
        var setHr = "skipped";
        if (_options.Mode == "donotround")
        {
            var pref = DwmwcpDoNotRound;
            var hr = DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref pref, sizeof(int));
            setHr = $"0x{hr:X8}";
        }

        var readPref = -1;
        var getPrefHr = DwmGetWindowAttribute(hwnd, DwmwaWindowCornerPreference, out readPref, sizeof(int));
        Log($"dwm.mode={_options.Mode}; DwmSetWindowAttribute(33, DONOTROUND=1) hr={setHr}; read-back cornerPreference={readPref} hr=0x{getPrefHr:X8}");

        // Win32 rectangles.
        GetWindowRect(hwnd, out var wr);
        var extHr = DwmGetWindowAttributeRect(hwnd, DwmwaExtendedFrameBounds, out var ext, Marshal.SizeOf<RECT>());
        GetClientRect(hwnd, out var cr);
        var origin = new POINT { X = 0, Y = 0 };
        ClientToScreen(hwnd, ref origin);

        Log($"win32.GetWindowRect=({wr.Left},{wr.Top},{wr.Right},{wr.Bottom}) size={wr.Right - wr.Left}x{wr.Bottom - wr.Top}");
        Log($"dwm.extendedFrameBounds=({ext.Left},{ext.Top},{ext.Right},{ext.Bottom}) hr=0x{extHr:X8}");
        Log($"win32.GetClientRect=({cr.Left},{cr.Top},{cr.Right},{cr.Bottom}) clientScreenOrigin=({origin.X},{origin.Y})");

        // Avalonia card placement.
        var cardOrigin = _card.TranslatePoint(new Point(0, 0), this) ?? new Point(double.NaN, double.NaN);
        Log($"avalonia.card: desired=({_card.DesiredSize.Width:F4}x{_card.DesiredSize.Height:F4}) bounds={_card.Bounds} originInWindow=({cardOrigin.X:F4},{cardOrigin.Y:F4})");

        // Expected placement (panel.rs formula).
        var s = scaleWin;
        var idealLeft = wa.Right - (PanelWidth + PanelGap - PanelMargin) * s;
        var idealTop = wa.Bottom - (_windowHeight + PanelGap - PanelMargin) * s;
        var idealWindowRight = idealLeft + PanelWidth * s;
        var idealWindowBottom = idealTop + _windowHeight * s;
        var idealCardRight = wa.Right - PanelGap * s;
        var idealCardBottom = wa.Bottom - PanelGap * s;
        var actualCardRight = wr.Left + (cardOrigin.X + _card.Bounds.Width) * renderScaling;
        var actualCardBottom = wr.Top + (cardOrigin.Y + _card.Bounds.Height) * renderScaling;

        var sizeErrW = (wr.Right - wr.Left) - PanelWidth * s;
        var sizeErrH = (wr.Bottom - wr.Top) - _windowHeight * s;
        var windowRightErr = wr.Right - idealWindowRight;
        var windowBottomErr = wr.Bottom - idealWindowBottom;
        var cardRightErr = actualCardRight - idealCardRight;
        var cardBottomErr = actualCardBottom - idealCardBottom;

        Log($"expected: windowLeft={idealLeft:F2} top={idealTop:F2} right={idealWindowRight:F2} bottom={idealWindowBottom:F2}; cardRight={idealCardRight:F2} cardBottom={idealCardBottom:F2}");
        Log($"errors(px): sizeW={sizeErrW:F2} sizeH={sizeErrH:F2} windowRight={windowRightErr:F2} windowBottom={windowBottomErr:F2} cardRight={cardRightErr:F2} cardBottom={cardBottomErr:F2}");
        Log($"physical size: actual={wr.Right - wr.Left}x{wr.Bottom - wr.Top}; ideal={PanelWidth * s:F2}x{_windowHeight * s:F2}; logical-from-rect={(wr.Right - wr.Left) / s:F4}x{(wr.Bottom - wr.Top) / s:F4}");

        var capture = BuildCaptureRegion(hwnd);
        _data["display"] = new Dictionary<string, object?>
        {
            ["os"] = RuntimeInformation.OSDescription,
            ["osVersion"] = Environment.OSVersion.Version.ToString(),
            ["dpiSystem"] = dpiSystem,
            ["dpiWindow"] = dpiWindow,
            ["scaleWin32"] = scaleWin,
            ["renderScaling"] = renderScaling,
            ["avaloniaPrimaryScaling"] = primary?.Scaling,
            ["avaloniaBounds"] = RectDict(primary?.Bounds),
            ["avaloniaWorkingArea"] = RectDict(primary?.WorkingArea),
            ["win32WorkArea"] = RectDict(wa),
            ["screenWidth"] = GetSystemMetrics(0),
            ["screenHeight"] = GetSystemMetrics(1),
            ["captureRegion"] = capture,
        };
        _data["mode"] = _options.Mode;
        _data["hwnd"] = "0x" + hwnd.ToInt64().ToString("X");
        _data["cornerPreference"] = new Dictionary<string, object?>
        {
            ["setHr"] = setHr,
            ["readBack"] = readPref,
            ["getHr"] = $"0x{getPrefHr:X8}",
        };
        _data["win32.windowRect"] = RectDict(wr);
        _data["win32.clientRect"] = RectDict(cr);
        _data["win32.clientScreenOrigin"] = new Dictionary<string, object?> { ["x"] = origin.X, ["y"] = origin.Y };
        _data["dwm.extendedFrameBounds"] = RectDict(ext);
        _data["avalonia"] = new Dictionary<string, object?>
        {
            ["position"] = new Dictionary<string, object?> { ["x"] = Position.X, ["y"] = Position.Y },
            ["bounds"] = new Dictionary<string, object?> { ["x"] = Bounds.X, ["y"] = Bounds.Y, ["width"] = Bounds.Width, ["height"] = Bounds.Height },
            ["clientSize"] = new Dictionary<string, object?> { ["width"] = ClientSize.Width, ["height"] = ClientSize.Height },
            ["frameSize"] = FrameSize is { } fs ? new Dictionary<string, object?> { ["width"] = fs.Width, ["height"] = fs.Height } : null,
            ["cardDesired"] = new Dictionary<string, object?> { ["width"] = _card.DesiredSize.Width, ["height"] = _card.DesiredSize.Height },
            ["cardBounds"] = new Dictionary<string, object?> { ["x"] = _card.Bounds.X, ["y"] = _card.Bounds.Y, ["width"] = _card.Bounds.Width, ["height"] = _card.Bounds.Height },
            ["cardOriginInWindow"] = new Dictionary<string, object?> { ["x"] = cardOrigin.X, ["y"] = cardOrigin.Y },
            ["windowHeightSetting"] = _windowHeight,
            ["widthSetting"] = PanelWidth,
            ["shadowRoom"] = ShadowRoom,
            ["panelMargin"] = PanelMargin,
            ["panelGap"] = PanelGap,
        };
        _data["expected"] = new Dictionary<string, object?>
        {
            ["windowLeft"] = Math.Round(idealLeft, 4),
            ["windowTop"] = Math.Round(idealTop, 4),
            ["windowRight"] = Math.Round(idealWindowRight, 4),
            ["windowBottom"] = Math.Round(idealWindowBottom, 4),
            ["cardRight"] = Math.Round(idealCardRight, 4),
            ["cardBottom"] = Math.Round(idealCardBottom, 4),
        };
        _data["errorsPx"] = new Dictionary<string, object?>
        {
            ["sizeW"] = Math.Round(sizeErrW, 4),
            ["sizeH"] = Math.Round(sizeErrH, 4),
            ["windowRight"] = Math.Round(windowRightErr, 4),
            ["windowBottom"] = Math.Round(windowBottomErr, 4),
            ["cardRight"] = Math.Round(cardRightErr, 4),
            ["cardBottom"] = Math.Round(cardBottomErr, 4),
            ["maxAbsAnchor"] = Math.Round(new[] { windowRightErr, windowBottomErr, cardRightErr, cardBottomErr }.Max(Math.Abs), 4),
        };
        _data["physicalSize"] = new Dictionary<string, object?>
        {
            ["actualWidth"] = wr.Right - wr.Left,
            ["actualHeight"] = wr.Bottom - wr.Top,
            ["idealWidth"] = Math.Round(PanelWidth * s, 4),
            ["idealHeight"] = Math.Round(_windowHeight * s, 4),
        };
    }

    private Dictionary<string, object?>? BuildCaptureRegion(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out var wr))
        {
            return null;
        }

        // Clip the capture region to the primary work area: this keeps the
        // taskbar (and the user's tray) out of the evidence screenshot; the
        // transparent 16-logical-px overlap into the taskbar strip is recorded
        // numerically in win32.windowRect vs win32.workArea instead.
        var pad = 36;
        var wa = GetWorkArea();
        var x = Math.Max(wa.Left, wr.Left - pad);
        var y = Math.Max(wa.Top, wr.Top - pad);
        var right = Math.Min(wa.Right, wr.Right + pad);
        var bottom = Math.Min(wa.Bottom, wr.Bottom + pad);
        return new Dictionary<string, object?> { ["x"] = x, ["y"] = y, ["width"] = right - x, ["height"] = bottom - y };
    }

    private static Dictionary<string, object?> RectDict(RECT r) => new()
    {
        ["left"] = r.Left,
        ["top"] = r.Top,
        ["right"] = r.Right,
        ["bottom"] = r.Bottom,
        ["width"] = r.Right - r.Left,
        ["height"] = r.Bottom - r.Top,
    };

    private static Dictionary<string, object?>? RectDict(PixelRect? r) => r is { } v
        ? new Dictionary<string, object?>
        {
            ["x"] = v.X,
            ["y"] = v.Y,
            ["width"] = v.Width,
            ["height"] = v.Height,
            ["right"] = v.Right,
            ["bottom"] = v.Bottom,
        }
        : null;

    private void WriteOutput()
    {
        _data["log"] = _log.ToString();
        if (!string.IsNullOrEmpty(_options.OutPath))
        {
            File.WriteAllText(_options.OutPath, JsonSerializer.Serialize(_data, JsonOpts));
        }

        Console.WriteLine(_log.ToString());
    }

    private void Log(string message)
    {
        _log.AppendLine(message);
    }

    private static RECT GetWorkArea()
    {
        var ok = SystemParametersInfoW(SpiGetWorkArea, 0, out var rect, 0);
        if (!ok)
        {
            return default;
        }

        return rect;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, out RECT pvParam, uint fWinIni);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int DwmGetWindowAttributeRect(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);
}
