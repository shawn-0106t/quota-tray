using QuotaTray.Avalonia.Core;
using QuotaTray.Avalonia.Models;
using Xunit;

namespace QuotaTray.Avalonia.Tests;

/// <summary>
/// S12-FIX2: the inert all-three sample (Weekly beside 5-hour + Monthly)
/// exercises the two-row QuotaLayout through the real pane: primary pair on
/// top, compact full-width Weekly card below.
/// </summary>
public class SampleDataTests
{
    [Fact]
    public void All_three_sample_puts_weekly_below_the_five_hour_and_monthly_pair()
    {
        var data = SampleData.Kimi(KimiSampleState.AllThree);

        Assert.False(data.Quota.Placeholder);
        Assert.True(data.Quota.HasSecondaryRow);
        Assert.Equal(2, data.Quota.Rows.Count);
        Assert.Equal(new[] { "5-hour", "Monthly" }, data.Quota.Rows[0].Select(c => c.Label));
        Assert.Equal(new[] { QuotaWindowKind.FiveHour, QuotaWindowKind.Monthly }, data.Quota.Rows[0].Select(c => c.Kind));
        Assert.Equal(new[] { "Weekly" }, data.Quota.Rows[1].Select(c => c.Label));
        Assert.Equal(QuotaWindowKind.Weekly, data.Quota.Rows[1][0].Kind);

        Assert.Equal(3, data.Windows.Count);
        var five = data.Windows.Single(w => w.Kind == QuotaWindowKind.FiveHour);
        Assert.Equal(31, five.Percent);
        Assert.Equal("Resets in 3h 33m", five.ResetText);
        var monthly = data.Windows.Single(w => w.Kind == QuotaWindowKind.Monthly);
        Assert.Equal(12, monthly.Percent);
        Assert.Equal("Resets in 17d 16h", monthly.ResetText);
        var weekly = data.Windows.Single(w => w.Kind == QuotaWindowKind.Weekly);
        Assert.Equal(73, weekly.Percent);
        Assert.Equal("Resets in 2d 18h", weekly.ResetText);

        // It is the managed sample plus the Weekly card: the cache / decode /
        // Extra usage / CLI content stays the managed one.
        Assert.Equal("Updated 16:42", data.StampText);
        Assert.False(data.StampIsError);
        Assert.True(data.ShowCache);
        Assert.Equal(99.5, data.CacheWeek!.HitRatePercent);
        Assert.Equal(99.7, data.CacheToday!.HitRatePercent);
        Assert.True(data.ShowSpeed);
        Assert.Equal("135.8 tok/s", data.SpeedText);
        Assert.Equal("No data", data.ExtraBalance);
        Assert.Null(data.ExtraMonthly);
        Assert.True(data.ShowCli);
        Assert.Equal("0.39.1", data.CliVersion);
    }

    [Fact]
    public void Only_all_three_has_a_secondary_row_and_every_kimi_state_builds()
    {
        foreach (var state in Enum.GetValues<KimiSampleState>())
        {
            var data = SampleData.Kimi(state);
            Assert.NotNull(data);
            Assert.Equal(state == KimiSampleState.AllThree, data.Quota.HasSecondaryRow);
        }

        // Existing states keep their single-row shapes (managed/wallet are the
        // same 5-hour + Monthly pair; legacy stays Weekly + 5-hour).
        Assert.Equal(new[] { "5-hour", "Monthly" }, SampleData.Kimi(KimiSampleState.Managed).Quota.Rows.Single().Select(c => c.Label));
        Assert.Equal(new[] { "5-hour", "Monthly" }, SampleData.Kimi(KimiSampleState.Wallet).Quota.Rows.Single().Select(c => c.Label));
        Assert.Equal(new[] { "Weekly", "5-hour" }, SampleData.Kimi(KimiSampleState.Legacy).Quota.Rows.Single().Select(c => c.Label));
        Assert.True(SampleData.Kimi(KimiSampleState.Empty).Quota.Placeholder);
    }
}
