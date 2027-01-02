using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using QuotaTray.Avalonia.Core;
using QuotaTray.Avalonia.Platform;

namespace QuotaTray.Avalonia.Views;

/// <summary>
/// S4 Kimi Skills sheet: read-only scan of the three skill roots (Kimi Code,
/// Agents, managed plugins), rendered as a grouped list. Text is data only —
/// every user-supplied string goes into a TextBlock, never markup. The scan is
/// lazy (first open) and cached; Refresh rescans like get_skills(refresh=true).
/// </summary>
public partial class SkillsWindow : Window
{
    private const double WindowWidth = 404;
    private const double WindowHeight = 520;

    public event Action? CloseRequested;

    private bool _allowClose;
    private bool _placed;
    private bool _loading;
    private bool _pendingRefresh;
    private IReadOnlyList<SkillInfo>? _cache;
    private int _dwmCornerHr = int.MinValue;

    public SkillsWindow()
    {
        InitializeComponent();
        CloseButton.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            CloseRequested?.Invoke();
        };
        CloseButton.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Space or Key.Enter)
            {
                e.Handled = true;
                CloseRequested?.Invoke();
            }
        };
        RefreshButton.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            Load(refresh: true);
        };
        RefreshButton.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Space or Key.Enter)
            {
                e.Handled = true;
                Load(refresh: true);
            }
        };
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
    }

    public bool IsOpen => IsVisible;

    public IReadOnlyList<SkillInfo>? CachedSkills => _cache;

    /// <summary>Show the window (centering the first time only) and load/display skills.</summary>
    public void ShowSkills()
    {
        if (!_placed)
        {
            CenterInWorkArea();
            _placed = true;
        }

        Show();
        UpdateLayout();
        Activate();
        if (TryGetPlatformHandle() is { Handle: var hwnd } && hwnd != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(hwnd);
        }

        Load(refresh: false);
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

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (TryGetPlatformHandle() is { Handle: var hwnd } && hwnd != IntPtr.Zero)
        {
            _dwmCornerHr = NativeMethods.TryDisableRoundedCorners(hwnd);
        }

        DebugLog.Write($"SkillsWindow opened hwnd=0x{TryGetPlatformHandle()?.Handle.ToInt64() ?? 0:X} dwmHr={_dwmCornerHr}");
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

    private void CenterInWorkArea()
    {
        var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        if (screen is null)
        {
            return;
        }

        var scale = screen.Scaling > 0 ? screen.Scaling : 1;
        var wa = screen.WorkingArea;
        double xDip = (wa.X + (wa.Width - WindowWidth * scale) / 2.0) / scale;
        double yDip = (wa.Y + (wa.Height - WindowHeight * scale) / 2.0) / scale;
        Position = new PixelPoint((int)Math.Round(xDip * scale), (int)Math.Round(yDip * scale));
    }

    private void Load(bool refresh)
    {
        if (_loading)
        {
            // A Refresh clicked while a scan is in flight is remembered and
            // served once it lands (same single-flight rule as skills.ts).
            if (refresh)
            {
                _pendingRefresh = true;
            }

            return;
        }

        if (!refresh && _cache is not null)
        {
            Render(_cache);
            return;
        }

        _loading = true;
        if (_cache is null)
        {
            SummaryText.Text = "Loading…";
        }

        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        IReadOnlyList<SkillInfo>? result = null;
        try
        {
            result = await Task.Run(() => SkillsScanner.Scan());
        }
        catch (Exception ex)
        {
            DebugLog.Write("Skills scan failed: " + ex.GetType().Name + ": " + ex.Message);
        }

        _loading = false;
        if (result is not null)
        {
            _cache = result;
        }

        if (IsVisible)
        {
            if (result is null)
            {
                ListHost.Children.Clear();
                SummaryText.Text = "Failed to load skills";
            }
            else
            {
                Render(result);
            }
        }

        if (_pendingRefresh)
        {
            _pendingRefresh = false;
            Load(refresh: true);
        }
    }

    private void Render(IReadOnlyList<SkillInfo> skills)
    {
        SummaryText.Text = skills.Count == 0 ? "No skills found" : $"{skills.Count} skills";
        ListHost.Children.Clear();

        string? lastSource = null;
        bool firstGroup = true;
        foreach (SkillInfo skill in skills)
        {
            if (!string.Equals(skill.Source, lastSource, StringComparison.Ordinal))
            {
                lastSource = skill.Source;
                var group = new TextBlock
                {
                    Text = skill.Source.ToUpperInvariant(),
                    Margin = new Thickness(0, firstGroup ? 2 : 14, 0, 2),
                };
                group.Classes.Add("group-title");
                ListHost.Children.Add(group);
                firstGroup = false;
            }

            var name = new TextBlock { Text = skill.Name };
            name.Classes.Add("skill-name");
            var description = new TextBlock
            {
                Text = string.IsNullOrEmpty(skill.Description) ? "(no description)" : skill.Description,
                Margin = new Thickness(0, 4, 0, 0),
            };
            description.Classes.Add("skill-desc");

            var stack = new StackPanel();
            stack.Children.Add(name);
            stack.Children.Add(description);
            var row = new Border { Child = stack };
            row.Classes.Add("skill-row");
            if (!string.IsNullOrEmpty(skill.Description))
            {
                ToolTip.SetTip(row, skill.Description);
            }

            ListHost.Children.Add(row);
        }

        DebugLog.Write($"SkillsWindow rendered count={skills.Count}");
    }
}
