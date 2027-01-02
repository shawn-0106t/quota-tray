using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform;
using QuotaTray.Avalonia.Core;
using QuotaTray.Avalonia.Platform;

namespace QuotaTray.Avalonia.Views;

/// <summary>
/// S4 settings sheet (404 wide; PLAN §4): Theme / Refresh interval /
/// Auto-start plus the local-only IME test box and the WebView2 sign-in PoC
/// entry. Save writes only the experiment's isolated settings.json through
/// AppController; this window owns layout and the 90% work-area cap.
/// </summary>
public partial class SettingsWindow : Window
{
    private const double WindowWidth = 404;
    private const double PanelMargin = 28;
    private const double ShadowRoom = 2 * PanelMargin;
    private const double MinWindowHeight = 120;

    public event Action<ExperimentSettings>? SaveRequested;
    public event Action? CloseRequested;
    public event Action? OpenLoginRequested;

    private readonly double? _maxHeightOverride;
    private readonly Border[] _themeCells;
    private readonly Border[] _intervalCells;
    private readonly int[] _intervalValues = [1, 5, 10, 30];
    private bool _allowClose;
    private string _theme = ExperimentSettings.SystemTheme;
    private int _interval = ExperimentSettings.DefaultRefreshMinutes;
    private bool _autoStart;
    private double? _appliedHeight;
    private bool _everPlaced;
    private int _dwmCornerHr = int.MinValue;

    /// <summary>Designer / parameterless entry point: no cap override.</summary>
    public SettingsWindow() : this(null)
    {
    }

    public SettingsWindow(double? maxHeightOverride)
    {
        _maxHeightOverride = maxHeightOverride;
        InitializeComponent();
        _themeCells = [ThemeSystemCell, ThemeLightCell, ThemeDarkCell];
        _intervalCells = [Interval1Cell, Interval5Cell, Interval10Cell, Interval30Cell];

        WireButton(CloseButton, () => CloseRequested?.Invoke());
        TitleBar.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                try
                {
                    BeginMoveDrag(e);
                }
                catch (Exception)
                {
                    // A drag that cannot start is harmless.
                }
            }
        };

        ThemeSystemCell.PointerPressed += (_, _) => SelectTheme(ExperimentSettings.SystemTheme);
        ThemeLightCell.PointerPressed += (_, _) => SelectTheme(ExperimentSettings.LightTheme);
        ThemeDarkCell.PointerPressed += (_, _) => SelectTheme(ExperimentSettings.DarkTheme);
        string[] themes = [ExperimentSettings.SystemTheme, ExperimentSettings.LightTheme, ExperimentSettings.DarkTheme];
        WireSegmentKeys(_themeCells, index => SelectTheme(themes[index]));
        for (int i = 0; i < _intervalCells.Length; i++)
        {
            int value = _intervalValues[i];
            _intervalCells[i].PointerPressed += (_, _) => SelectInterval(value);
        }
        WireSegmentKeys(_intervalCells, index => SelectInterval(_intervalValues[index]));

        WireButton(AutoStartRow, ToggleAutoStart);
        WireButton(OpenLoginButton, () => OpenLoginRequested?.Invoke());
        WireButton(SaveButton, SubmitSave);
        ImeBox.TextChanged += (_, _) =>
        {
            UpdateImeEcho();
            LogImeBoxState();
        };
    }

    /// <summary>
    /// DEBUG-only evidence trail for the IME test box. Never writes the raw
    /// text: a user might paste something sensitive into any text field, so
    /// the log carries only length, whether any non-ASCII character is present
    /// and a short SHA-256 prefix for correlating the same content across
    /// edits.
    /// </summary>
    private void LogImeBoxState()
    {
        string text = ImeBox.Text ?? string.Empty;
        bool nonAscii = false;
        foreach (char ch in text)
        {
            if (ch > 0x7F)
            {
                nonAscii = true;
                break;
            }
        }

        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))
            .ToLowerInvariant()[..8];
        DebugLog.Write($"ImeBox length={text.Length} nonAscii={nonAscii} sha256_8={digest}");
    }

    /// <summary>
    /// Arrow keys / Home / End move the segmented selection and focus together;
    /// Space/Enter select the focused cell (radio-group behaviour).
    /// </summary>
    private static void WireSegmentKeys(Border[] cells, Action<int> choose)
    {
        for (int i = 0; i < cells.Length; i++)
        {
            int index = i;
            cells[i].KeyDown += (_, e) =>
            {
                int next;
                switch (e.Key)
                {
                    case Key.Left:
                    case Key.Up:
                        next = (index - 1 + cells.Length) % cells.Length;
                        break;
                    case Key.Right:
                    case Key.Down:
                        next = (index + 1) % cells.Length;
                        break;
                    case Key.Home:
                        next = 0;
                        break;
                    case Key.End:
                        next = cells.Length - 1;
                        break;
                    case Key.Space:
                    case Key.Enter:
                        choose(index);
                        e.Handled = true;
                        return;
                    default:
                        return;
                }

                choose(next);
                cells[next].Focus();
                e.Handled = true;
            };
        }
    }

    public bool IsOpen => IsVisible;

    private void WireButton(Border target, Action action)
    {
        target.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                e.Handled = true;
                action();
            }
        };
        target.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Space or Key.Enter)
            {
                e.Handled = true;
                action();
            }
        };
    }

    /// <summary>Open the sheet with the current persisted settings (every open).</summary>
    public void ShowSettings(ExperimentSettings settings)
    {
        Backfill(settings);
        Show();
        UpdateLayout();
        ApplyLayout();
        Activate();
        if (TryGetPlatformHandle() is { Handle: var hwnd } && hwnd != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(hwnd);
        }
    }

    public void HideWindow()
    {
        if (IsVisible)
        {
            Hide();
        }
    }

    public void AllowClose()
    {
        _allowClose = true;
    }

    public void ShowSaveError(string message)
    {
        SaveNote.Text = message;
        if (!SaveNote.Classes.Contains("bad"))
        {
            SaveNote.Classes.Add("bad");
        }

        SaveNote.IsVisible = true;
        UpdateLayout();
        ApplyLayout();
        // The note sits at the end of the scrolling pane; when the failed save
        // pushes the sheet against the work-area cap, bring it into view so the
        // failure is not hidden below the fold.
        PaneScroller.ScrollToEnd();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (TryGetPlatformHandle() is { Handle: var hwnd } && hwnd != IntPtr.Zero)
        {
            _dwmCornerHr = NativeMethods.TryDisableRoundedCorners(hwnd);
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            CloseRequested?.Invoke();
            return;
        }

        base.OnClosing(e);
    }

    private void Backfill(ExperimentSettings settings)
    {
        ExperimentSettings normalized = settings.Normalized();
        _theme = normalized.Theme;
        _interval = normalized.RefreshMinutes;
        _autoStart = normalized.AutoStart;
        SaveNote.IsVisible = false;
        SaveNote.Text = string.Empty;
        SaveNote.Classes.Remove("bad");
        ImeBox.Text = string.Empty;
        UpdateSelection();
        DebugLog.Write($"SettingsWindow backfill theme={_theme} interval={_interval} autostart={_autoStart}");
    }

    private void UpdateSelection()
    {
        string[] themes = [ExperimentSettings.SystemTheme, ExperimentSettings.LightTheme, ExperimentSettings.DarkTheme];
        for (int i = 0; i < _themeCells.Length; i++)
        {
            SetSegmentActive(_themeCells[i], themes[i] == _theme, "active", "selected");
        }

        for (int i = 0; i < _intervalCells.Length; i++)
        {
            SetSegmentActive(_intervalCells[i], _intervalValues[i] == _interval, "active", "selected");
        }

        SetClass(AutoStartTrack, "on", _autoStart);
    }

    private static void SetSegmentActive(Border cell, bool active, string cellClass, string textClass)
    {
        SetClass(cell, cellClass, active);
        if (cell.Child is TextBlock text)
        {
            SetClass(text, textClass, active);
        }
    }

    private void SelectTheme(string theme)
    {
        _theme = ExperimentSettings.NormalizeTheme(theme);
        UpdateSelection();
    }

    private void SelectInterval(int minutes)
    {
        _interval = ExperimentSettings.NormalizeInterval(minutes);
        UpdateSelection();
    }

    private void ToggleAutoStart()
    {
        _autoStart = !_autoStart;
        UpdateSelection();
    }

    private void UpdateImeEcho()
    {
        string text = ImeBox.Text ?? string.Empty;
        ImeEcho.Text = text.Length == 0
            ? "0 characters"
            : $"{text.Length} characters: {text}";
    }

    private void SubmitSave()
    {
        SaveRequested?.Invoke(new ExperimentSettings
        {
            Theme = _theme,
            RefreshMinutes = _interval,
            AutoStart = _autoStart,
        });
    }

    // ------------------------------------------------------------------
    // Content-sized geometry (PLAN §4 / panel.rs::apply_settings_size)
    // ------------------------------------------------------------------

    private void ApplyLayout()
    {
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

        double workAreaHeightDip = screen.WorkingArea.Height / scale;
        double maxWindow = _maxHeightOverride ?? workAreaHeightDip * 0.9;
        maxWindow = Math.Max(MinWindowHeight, maxWindow);

        double naturalCard = MeasureNaturalCardHeight();
        // +1: physical-pixel rounding of the window height can otherwise leave
        // the viewport a fraction shorter than the content (panel.rs applies
        // the same spare pixel to the settings sheet).
        double naturalWindow = naturalCard + ShadowRoom + 1;
        bool clamped = naturalWindow > maxWindow + 0.5;
        double height = clamped ? maxWindow : Math.Max(MinWindowHeight, naturalWindow);
        Height = height;
        UpdateLayout();

        bool heightChanged = _appliedHeight is null || Math.Abs(_appliedHeight.Value - height) >= 0.5;
        if (heightChanged)
        {
            // First open and every height change re-centre; a same-height
            // reopen keeps a position the user dragged the sheet to.
            _appliedHeight = height;
            CenterInWorkArea(screen, scale, height);
            _everPlaced = true;
        }

        DebugLog.Write(
            $"SettingsWindow layout naturalCard={naturalCard:F2} naturalWindow={naturalWindow:F2} " +
            $"height={height:F2} maxWindow={maxWindow:F2} clamped={clamped} heightChanged={heightChanged} " +
            $"card={Card.Bounds.Width:F2}x{Card.Bounds.Height:F2} pos={Position} placed={_everPlaced} dwmHr={_dwmCornerHr}");
    }

    private double MeasureNaturalCardHeight()
    {
        // Card inner width: window 404 - 2*28 margin - 2*1 border.
        double innerWidth = WindowWidth - ShadowRoom - 2;
        PaneContent.Measure(new Size(innerWidth, double.PositiveInfinity));
        double pane = PaneContent.DesiredSize.Height;

        double header = TitleBar.Bounds.Height > 0 ? TitleBar.Bounds.Height : TitleBar.DesiredSize.Height;
        double footer = FooterBar.Bounds.Height > 0 ? FooterBar.Bounds.Height : FooterBar.DesiredSize.Height;
        return header + pane + footer + 2;
    }

    private void CenterInWorkArea(Screen screen, double scale, double heightDip)
    {
        var wa = screen.WorkingArea;
        double waLeft = wa.X / scale;
        double waTop = wa.Y / scale;
        double waWidth = wa.Width / scale;
        double waHeight = wa.Height / scale;
        double xDip = waLeft + (waWidth - WindowWidth) / 2.0;
        double yDip = waTop + (waHeight - heightDip) / 2.0;
        Position = new PixelPoint((int)Math.Round(xDip * scale), (int)Math.Round(yDip * scale));
    }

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
