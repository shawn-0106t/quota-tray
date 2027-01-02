using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using QuotaTray.Avalonia.Controls;
using QuotaTray.Avalonia.Core;
using QuotaTray.Avalonia.Models;

namespace QuotaTray.Avalonia.Views;

public partial class KimiPane : UserControl
{
    // S12-NUM: TextBlock.num-placeholder carries a 40 DIP ink line box (the CSS
    // 31.5 DIP row would clip 30px digits). The placeholder absorbs the extra
    // 8.5 DIP in its own bottom margin, next to the field's 10/11 padding.
    // The 30 DIP readouts get the same ink box + compensation from the
    // `.num-big` class; the compact 16 DIP secondary value never does.
    private const double NumLineBoxCompensation = 8.5;

    public KimiPane()
    {
        InitializeComponent();
    }

    /// <summary>Draws one Kimi sample state. All text comes from the data record.</summary>
    public void Render(KimiPanelData data)
    {
        BuildQuota(data);

        CacheBlock.IsVisible = data.ShowCache;
        if (data.ShowCache)
        {
            SetCacheCell(CacheWeekValue, CacheWeekBar, CacheWeekNote, data.CacheWeek);
            SetCacheCell(CacheTodayValue, CacheTodayBar, CacheTodayNote, data.CacheToday);
        }

        SpeedRow.IsVisible = data.ShowSpeed;
        SpeedValue.Text = data.SpeedText;
        SpeedNote.Text = data.SpeedNote;

        ExtraBalance.Text = data.ExtraBalance;
        ExtraMeta.IsVisible = data.ExtraMonthly is not null;
        if (data.ExtraMonthly is { } monthly)
        {
            ExtraBar.Value = monthly.Percent;
            ExtraMonthlyText.Text = monthly.Caption;
        }

        CliBlock.IsVisible = data.ShowCli;
        CliVersion.Text = data.CliVersion;
        CliBadge.IsVisible = data.CliUpdateAvailable;
    }

    private static void SetCacheCell(TextBlock value, MeterBar bar, TextBlock note, CacheCellData? cell)
    {
        var rate = cell?.HitRatePercent;
        value.Text = Formats.FmtPct(rate) ?? "--";
        bar.Value = Math.Clamp(rate ?? 0, 0, 100);
        note.Text = cell?.Note ?? string.Empty;
        // PLAN §5.2: a cache hit rate under 60% is a failure, not a gradient.
        Toggle(value, "danger", Formats.IsLowCacheHit(rate));
    }

    private void BuildQuota(KimiPanelData data)
    {
        QuotaHost.Children.Clear();
        if (data.Quota.Placeholder)
        {
            // No window at all: one neutral `--` placeholder, no labelled cards.
            // TextBlock.num-placeholder carries a 40 DIP line box (S12-NUM: a
            // 31.5 DIP box clips the 30px digits' ink), so the 8.5 DIP it adds
            // comes off the bottom margin: 10 top / 11 bottom padding and the
            // resulting 52.5 DIP row height match the CSS field placeholder.
            var placeholder = new TextBlock { Text = "--", Margin = new Thickness(0, 10, 0, 11 - NumLineBoxCompensation) };
            placeholder.Classes.Add("num-placeholder");
            QuotaHost.Children.Add(placeholder);
            return;
        }

        var byKind = new Dictionary<QuotaWindowKind, QuotaWindowData>();
        foreach (var window in data.Windows)
        {
            byKind.TryAdd(window.Kind, window);
        }

        for (var rowIndex = 0; rowIndex < data.Quota.Rows.Count; rowIndex++)
        {
            var row = data.Quota.Rows[rowIndex];
            var secondaryRow = rowIndex > 0;
            var grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,*"),
                ColumnSpacing = 24,
            };

            var column = 0;
            foreach (var card in row)
            {
                if (!byKind.TryGetValue(card.Kind, out var window))
                {
                    continue;
                }

                if (secondaryRow)
                {
                    var secondary = BuildSecondaryCard(card, window);
                    Grid.SetColumn(secondary, 0);
                    Grid.SetColumnSpan(secondary, 2);
                    grid.Children.Add(secondary);
                }
                else
                {
                    var primary = BuildPrimaryCard(card, window);
                    Grid.SetColumn(primary, column);
                    grid.Children.Add(primary);
                    column++;
                }
            }

            QuotaHost.Children.Add(grid);
        }
    }

    /// <summary>Readout column: label, 30/600 number + 15/500 unit, 4px bar, countdown note.</summary>
    private static Control BuildPrimaryCard(QuotaCard card, QuotaWindowData window)
    {
        var field = new StackPanel { Margin = new Thickness(0, 10, 0, 11) };

        var label = new TextBlock { Text = card.Label.ToUpperInvariant() };
        label.Classes.Add("label");
        field.Children.Add(label);

        var num = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Margin = new Thickness(0, 6, 0, 0),
        };
        var value = new TextBlock
        {
            Text = Formats.PercentText(window.Percent),
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        value.Classes.Add("num");
        // 30 DIP readout: `.num-big` adds the 40 DIP ink box and the -8.5 DIP
        // bottom margin that keep the row at the CSS 31.5 DIP line-height
        // (S12-NUM). `.num` itself is typography only (review H-1).
        value.Classes.Add("num-big");
        var unit = new TextBlock { Text = "%", VerticalAlignment = VerticalAlignment.Bottom };
        unit.Classes.Add("num-unit");
        num.Children.Add(value);
        num.Children.Add(unit);
        field.Children.Add(num);

        var bar = new MeterBar { Height = 4, Margin = new Thickness(0, 9, 0, 0), Value = Math.Clamp(window.Percent, 0, 100) };
        bar.Classes.Add("meter");
        field.Children.Add(bar);

        var note = new TextBlock { Text = window.ResetText ?? string.Empty, Margin = new Thickness(0, 7, 0, 0) };
        note.Classes.Add("note");
        field.Children.Add(note);

        return field;
    }

    /// <summary>
    /// A Weekly that still arrives beside Monthly is a compact full-width row:
    /// hair top line, inline label + 16/600 value + right-aligned countdown,
    /// then its own bar (src/main.css .field.secondary). Reachable from live
    /// managed responses that also carry limit_7d, and from the all-three
    /// sample; it stacks below the primary pair in QuotaHost (H-2).
    /// </summary>
    private static Control BuildSecondaryCard(QuotaCard card, QuotaWindowData window)
    {
        var border = new Border { BorderThickness = new Thickness(0, 1, 0, 0) };
        border.Classes.Add("row-sep");

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 10,
            Margin = new Thickness(0, 9, 0, 10),
        };

        var label = new TextBlock { Text = card.Label.ToUpperInvariant(), VerticalAlignment = VerticalAlignment.Bottom };
        label.Classes.Add("label");
        Grid.SetRow(label, 0);
        Grid.SetColumn(label, 0);
        grid.Children.Add(label);

        var num = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 1,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        var value = new TextBlock
        {
            Text = Formats.PercentText(window.Percent),
            FontSize = 16,
            // Compact 16/600 value: `.num` typography only — never `num-big`.
            // Its box is the CSS line-height 1.2 = 19.2 DIP; the 16px ink ends
            // at ~16.9 DIP from the box top, inside that box, so it needs no
            // ink-box compensation (S12-NUM probe). `.num-big`'s 40 DIP box and
            // -8.5 DIP bottom margin belong to the 30 DIP readouts only; adding
            // them here (or in `.num`) shrinks this box and collides with the
            // bar (review H-1). Keep LineHeight local and no top/bottom margin
            // on this value so the gap to the bar stays the CSS 7 DIP.
            LineHeight = 19.2,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        value.Classes.Add("num");
        var unit = new TextBlock { Text = "%", VerticalAlignment = VerticalAlignment.Bottom };
        unit.Classes.Add("num-unit-small");
        num.Children.Add(value);
        num.Children.Add(unit);
        Grid.SetRow(num, 0);
        Grid.SetColumn(num, 1);
        grid.Children.Add(num);

        var note = new TextBlock
        {
            Text = window.ResetText ?? string.Empty,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        note.Classes.Add("note");
        Grid.SetRow(note, 0);
        Grid.SetColumn(note, 2);
        grid.Children.Add(note);

        var bar = new MeterBar { Height = 4, Margin = new Thickness(0, 7, 0, 0), Value = Math.Clamp(window.Percent, 0, 100) };
        bar.Classes.Add("meter");
        Grid.SetRow(bar, 1);
        Grid.SetColumn(bar, 0);
        Grid.SetColumnSpan(bar, 3);
        grid.Children.Add(bar);

        border.Child = grid;
        return border;
    }

    private static void Toggle(StyledElement element, string name, bool on)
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
