using QuotaTray.Avalonia.Core;
using Xunit;

namespace QuotaTray.Avalonia.Core.Tests;

/// <summary>Card layout rules, asserted 1:1 against src/view.ts quotaLayout().</summary>
public class QuotaLayoutTests
{
    private static QuotaWindow W(QuotaWindowKind kind) => new() { Kind = kind, Percent = 0 };

    private static string[][] Shape(QuotaLayout layout) =>
        layout.Rows.Select(row => row.Select(c => QuotaWindowKinds.WireName(c.Kind)).ToArray()).ToArray();

    [Fact]
    public void No_windows_renders_one_placeholder_and_no_cards()
    {
        foreach (QuotaLayout layout in new[] { QuotaLayouts.Build(null), QuotaLayouts.Build(Array.Empty<QuotaWindow>()) })
        {
            Assert.True(layout.Placeholder);
            Assert.Empty(layout.Rows);
            Assert.False(layout.HasSecondaryRow);
        }
    }

    [Fact]
    public void Managed_plan_puts_five_hour_left_and_monthly_right()
    {
        QuotaLayout layout = QuotaLayouts.Build([W(QuotaWindowKind.FiveHour), W(QuotaWindowKind.Monthly)]);
        Assert.False(layout.Placeholder);
        Assert.False(layout.HasSecondaryRow);
        Assert.Equal([["five_hour", "monthly"]], Shape(layout));
        Assert.Equal("5-hour", layout.Rows[0][0].Label);
        Assert.Equal("Monthly", layout.Rows[0][1].Label);
    }

    [Fact]
    public void Legacy_plan_keeps_weekly_left_and_five_hour_right()
    {
        QuotaLayout layout = QuotaLayouts.Build([W(QuotaWindowKind.Weekly), W(QuotaWindowKind.FiveHour)]);
        Assert.False(layout.Placeholder);
        Assert.False(layout.HasSecondaryRow);
        Assert.Equal([["weekly", "five_hour"]], Shape(layout));
        Assert.Equal("Weekly", layout.Rows[0][0].Label);
        Assert.Equal("5-hour", layout.Rows[0][1].Label);
        // Input order does not matter: the layout order is fixed.
        QuotaLayout reversed = QuotaLayouts.Build([W(QuotaWindowKind.FiveHour), W(QuotaWindowKind.Weekly)]);
        Assert.Equal([["weekly", "five_hour"]], Shape(reversed));
    }

    [Fact]
    public void Weekly_alongside_monthly_is_a_compact_full_width_secondary_row_below_the_top_pair()
    {
        QuotaLayout layout = QuotaLayouts.Build(
            [W(QuotaWindowKind.Weekly), W(QuotaWindowKind.Monthly), W(QuotaWindowKind.FiveHour)]);
        Assert.False(layout.Placeholder);
        Assert.True(layout.HasSecondaryRow);
        Assert.Equal([["five_hour", "monthly"], ["weekly"]], Shape(layout));
        Assert.Equal("Weekly", layout.Rows[1][0].Label);
    }

    [Fact]
    public void Monthly_without_five_hour_puts_monthly_in_the_top_row_and_weekly_below()
    {
        QuotaLayout layout = QuotaLayouts.Build([W(QuotaWindowKind.Monthly), W(QuotaWindowKind.Weekly)]);
        Assert.Equal([["monthly"], ["weekly"]], Shape(layout));
        Assert.True(layout.HasSecondaryRow);
    }

    [Fact]
    public void Single_window_kinds_never_reserve_an_empty_column()
    {
        Assert.Equal([["monthly"]], Shape(QuotaLayouts.Build([W(QuotaWindowKind.Monthly)])));
        Assert.Equal([["five_hour"]], Shape(QuotaLayouts.Build([W(QuotaWindowKind.FiveHour)])));
        Assert.Equal([["weekly"]], Shape(QuotaLayouts.Build([W(QuotaWindowKind.Weekly)])));
        Assert.False(QuotaLayouts.Build([W(QuotaWindowKind.Monthly)]).HasSecondaryRow);
        Assert.False(QuotaLayouts.Build([W(QuotaWindowKind.FiveHour)]).HasSecondaryRow);
        Assert.False(QuotaLayouts.Build([W(QuotaWindowKind.Weekly)]).HasSecondaryRow);
    }

    [Fact]
    public void Duplicate_kinds_collapse_and_never_produce_a_second_card()
    {
        QuotaLayout layout = QuotaLayouts.Build(
        [
            W(QuotaWindowKind.Monthly), W(QuotaWindowKind.FiveHour), W(QuotaWindowKind.FiveHour),
            W(QuotaWindowKind.Monthly), W(QuotaWindowKind.Weekly), W(QuotaWindowKind.Weekly),
        ]);
        Assert.Equal([["five_hour", "monthly"], ["weekly"]], Shape(layout));
        Assert.All(layout.Rows.SelectMany(r => r), card => Assert.NotNull(card.Label));
    }

    [Fact]
    public void Window_kind_labels_match_view_ts_and_tray_rs()
    {
        Assert.Equal("5-hour", QuotaWindowKinds.CardLabel(QuotaWindowKind.FiveHour));
        Assert.Equal("Weekly", QuotaWindowKinds.CardLabel(QuotaWindowKind.Weekly));
        Assert.Equal("Monthly", QuotaWindowKinds.CardLabel(QuotaWindowKind.Monthly));
        Assert.Equal("5h", QuotaWindowKinds.TooltipLabel(QuotaWindowKind.FiveHour));
        Assert.Equal("week", QuotaWindowKinds.TooltipLabel(QuotaWindowKind.Weekly));
        Assert.Equal("month", QuotaWindowKinds.TooltipLabel(QuotaWindowKind.Monthly));
        Assert.Equal("five_hour", QuotaWindowKinds.WireName(QuotaWindowKind.FiveHour));
        Assert.Equal("weekly", QuotaWindowKinds.WireName(QuotaWindowKind.Weekly));
        Assert.Equal("monthly", QuotaWindowKinds.WireName(QuotaWindowKind.Monthly));
        Assert.True(QuotaWindowKinds.TryParseWireName("five_hour", out QuotaWindowKind parsed));
        Assert.Equal(QuotaWindowKind.FiveHour, parsed);
        Assert.False(QuotaWindowKinds.TryParseWireName("FiveHour", out _));
        Assert.False(QuotaWindowKinds.TryParseWireName(null, out _));
    }
}
