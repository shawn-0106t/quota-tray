using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform;
using QuotaTray.Avalonia.Models;
using QuotaTray.Avalonia.Platform;

namespace QuotaTray.Avalonia.Views;

public partial class MainWindow : Window
{
    private const double PanelWidth = 424;
    private const double PanelMargin = 28;
    private const double PanelGap = 12;
    private const double ShadowRoom = 2 * PanelMargin;

    private readonly AppOptions _options;
    private readonly KimiPanelData _kimi;
    private readonly DeepSeekPanelData _deepSeek;
    private ProviderTab _tab;
    private int _dwmCornerHr = int.MinValue;

    /// <summary>Designer / parameterless entry point: debug defaults only.</summary>
    public MainWindow() : this(AppOptions.Default)
    {
    }

    public MainWindow(AppOptions options)
    {
        _options = options;
        InitializeComponent();

        _kimi = SampleData.Kimi(options.KimiState);
        _deepSeek = SampleData.DeepSeek(options.DeepSeekState);
        _tab = options.Tab;

        KimiView.Render(_kimi);
        DeepSeekView.Render(_deepSeek);

        KimiTab.PointerPressed += (_, _) => SelectTab(ProviderTab.Kimi);
        DeepSeekTab.PointerPressed += (_, _) => SelectTab(ProviderTab.DeepSeek);
        SizeChanged += (_, _) => PinToWorkArea();

        ApplyTab();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        // PLAN §3.1 / T08: every window opts out of DWM auto-rounding; the card
        // paints its own 12px corners on the transparent window.
        DisableDwmRoundedCorners();

        // Bottom-right anchor, re-pinned after every content-driven resize.
        PinToWorkArea();

        _ = ReportWhenSettledAsync();
    }

    private void SelectTab(ProviderTab tab)
    {
        if (_tab == tab)
        {
            return;
        }

        _tab = tab;
        ApplyTab();
        // SizeToContent changes the window height; the SizeChanged handler
        // re-pins the bottom-right corner after the new height lands.
    }

    private void ApplyTab()
    {
        var kimi = _tab == ProviderTab.Kimi;
        KimiView.IsVisible = kimi;
        DeepSeekView.IsVisible = !kimi;

        SetClass(KimiTab, "active", kimi);
        SetClass(KimiTabText, "selected", kimi);
        SetClass(DeepSeekTab, "active", !kimi);
        SetClass(DeepSeekTabText, "selected", !kimi);

        // The stamp belongs to the active provider (T13): flip it with the pane.
        Stamp.Text = kimi ? _kimi.StampText : _deepSeek.StampText;
        SetClass(Stamp, "bad", kimi ? _kimi.StampIsError : _deepSeek.StampIsError);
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

    /// <summary>
    /// Size stays logical (Avalonia DIPs) and the position is physical pixels,
    /// mirroring src-tauri/src/panel.rs apply_panel_size:
    ///   X = wa.right - (424 + 12 - 28) * scale
    ///   Y = wa.bottom - (h + 12 - 28) * scale
    /// where wa is the PRIMARY monitor work area in physical pixels and h is
    /// the reported window height (card + 56 DIP shadow room).
    /// </summary>
    private void PinToWorkArea()
    {
        var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        if (screen is null)
        {
            return;
        }

        var scale = screen.Scaling > 0 ? screen.Scaling : RenderScaling;
        var h = ClientSize.Height > 0 ? ClientSize.Height : Bounds.Height;
        if (scale <= 0 || h <= 0)
        {
            return;
        }

        var wa = screen.WorkingArea;
        var x = (int)Math.Round(wa.Right - (PanelWidth + PanelGap - PanelMargin) * scale);
        var y = (int)Math.Round(wa.Bottom - (h + PanelGap - PanelMargin) * scale);
        var target = new PixelPoint(x, y);
        if (Position != target)
        {
            Position = target;
        }
    }

    private async Task ReportWhenSettledAsync()
    {
        if (_options.ReportPath is not { } path)
        {
            return;
        }

        // Let layout, the content-driven resize and the bottom-right re-pin land.
        await Task.Delay(700);
        if (!IsVisible)
        {
            return;
        }

        UpdateLayout();
        WriteReport(path);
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
        var theme = _tab == ProviderTab.Kimi ? _kimi.StampText : _deepSeek.StampText;

        var report = new Dictionary<string, object?>
        {
            ["options"] = new Dictionary<string, object?>
            {
                ["theme"] = _options.Theme,
                ["tab"] = _options.Tab.ToString().ToLowerInvariant(),
                ["kimi"] = _options.KimiState.ToString().ToLowerInvariant(),
                ["deepseek"] = _options.DeepSeekState.ToString(),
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
                ["stamp"] = theme,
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
