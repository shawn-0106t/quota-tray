using QuotaTray.Avalonia.Core;
using Xunit;

namespace QuotaTray.Avalonia.Core.Tests;

/// <summary>
/// Last-good / failure-state semantics for the two result records, ported from
/// the Rust tests in deepseek/mod.rs and quota.rs (PLAN §5.1–§5.3).
/// </summary>
public class ResultSemanticsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 18, 0, 0, TimeSpan.FromHours(8));
    private static readonly DateTimeOffset Earlier = Now.AddHours(-6);

    // ---- DeepSeek ----

    private static DeepseekResult Good(DateTimeOffset at) => new()
    {
        Balance = new BalanceInfo { IsAvailable = true, Currency = "CNY", Total = 100.0 },
        Usage = new UsageInfo { MonthTokens = 1_000, MonthCost = 1.5 },
        FetchedAt = at,
    };

    [Fact]
    public void DeepSeek_total_failure_keeps_the_last_good_timestamp_and_both_halves()
    {
        DeepseekResult failed = DeepseekResult.Failure("network-error", Now);
        (DeepseekResult merged, Refilled refilled) = failed.FillMissingFrom(Good(Earlier));
        Assert.True(refilled.Balance);
        Assert.True(refilled.Usage);
        Assert.NotNull(merged.Balance);
        Assert.NotNull(merged.Usage);
        Assert.Equal(Earlier, merged.FetchedAt);
        Assert.Equal("network-error", merged.BalanceError);
        Assert.Equal("network-error", merged.UsageError);
        Assert.True(merged.IsFailure);
    }

    [Fact]
    public void DeepSeek_partial_success_keeps_its_own_timestamp_and_only_refills_the_missing_half()
    {
        // A fresh balance with a dead usage endpoint.
        DeepseekResult partial = new()
        {
            Balance = new BalanceInfo { IsAvailable = true, Currency = "CNY", Total = 5.0 },
            UsageError = "network-error",
            FetchedAt = Now,
        };
        (DeepseekResult merged, Refilled refilled) = partial.FillMissingFrom(Good(Earlier));
        Assert.False(refilled.Balance);
        Assert.True(refilled.Usage);
        Assert.Equal(Now, merged.FetchedAt);
        Assert.Equal(5.0, merged.Balance!.Total);
        Assert.Equal(1_000, merged.Usage!.MonthTokens);
        Assert.True(merged.IsFailure);
    }

    [Fact]
    public void DeepSeek_fresh_usage_with_missing_balance_refills_only_the_balance()
    {
        DeepseekResult partial = new()
        {
            Usage = new UsageInfo { MonthTokens = 42 },
            BalanceError = "network-error",
            FetchedAt = Now,
        };
        (DeepseekResult merged, Refilled refilled) = partial.FillMissingFrom(Good(Earlier));
        Assert.True(refilled.Balance);
        Assert.False(refilled.Usage);
        Assert.Equal(Now, merged.FetchedAt);
        Assert.Equal(100.0, merged.Balance!.Total);
        Assert.Equal(42, merged.Usage!.MonthTokens);
    }

    [Fact]
    public void DeepSeek_unconfigured_half_is_never_refilled_even_when_the_other_half_failed()
    {
        DeepseekResult failed = new()
        {
            BalanceError = "no-api-key",
            UsageError = "network-error",
            FetchedAt = Now,
        };
        (DeepseekResult merged, Refilled refilled) = failed.FillMissingFrom(Good(Earlier));
        Assert.Null(merged.Balance);
        Assert.False(refilled.Balance);
        Assert.True(refilled.Usage);
        Assert.NotNull(merged.Usage);
    }

    [Fact]
    public void DeepSeek_unconfigured_usage_half_is_never_refilled()
    {
        DeepseekResult failed = new()
        {
            BalanceError = "network-error",
            UsageError = "no-user-token",
            FetchedAt = Now,
        };
        (DeepseekResult merged, Refilled refilled) = failed.FillMissingFrom(Good(Earlier));
        Assert.True(refilled.Balance);
        Assert.False(refilled.Usage);
        Assert.Null(merged.Usage);
    }

    [Fact]
    public void DeepSeek_configuration_state_is_not_merged_with_last_good()
    {
        // Both halves are configuration states: polling.rs only calls
        // fill_missing_from when is_failure(), so the result replaces the
        // snapshot as-is. Stale numbers must never appear under "Not configured".
        DeepseekResult configOnly = new()
        {
            BalanceError = "no-api-key",
            UsageError = "no-user-token",
            FetchedAt = Now,
        };
        (DeepseekResult merged, Refilled refilled) = configOnly.FillMissingFrom(Good(Earlier));
        Assert.False(refilled.Balance);
        Assert.False(refilled.Usage);
        Assert.Equal(configOnly, merged);
        Assert.Equal(Now, merged.FetchedAt);
        Assert.Null(merged.Balance);
        Assert.Null(merged.Usage);
        Assert.False(merged.IsFailure);
    }

    [Fact]
    public void DeepSeek_success_is_never_merged_even_when_a_half_is_missing()
    {
        // A successful payload is returned untouched; only real failures replay.
        DeepseekResult freshBalanceOnly = new()
        {
            Balance = new BalanceInfo { IsAvailable = true, Currency = "CNY", Total = 5.0 },
            FetchedAt = Now,
        };
        (DeepseekResult merged, Refilled refilled) = freshBalanceOnly.FillMissingFrom(Good(Earlier));
        Assert.False(refilled.Balance);
        Assert.False(refilled.Usage);
        Assert.Null(merged.Usage);
        Assert.Equal(Now, merged.FetchedAt);
    }

    [Fact]
    public void DeepSeek_fill_without_last_good_is_a_no_op()
    {
        DeepseekResult failed = DeepseekResult.Failure("probe-timeout", Now);
        (DeepseekResult merged, Refilled refilled) = failed.FillMissingFrom(null);
        Assert.Equal(failed, merged);
        Assert.False(refilled.Balance);
        Assert.False(refilled.Usage);
    }

    [Fact]
    public void DeepSeek_is_failure_treats_only_the_matching_configuration_code_per_half_as_neutral()
    {
        Assert.False(new DeepseekResult { FetchedAt = Now }.IsFailure);
        Assert.False(new DeepseekResult { BalanceError = "no-api-key", FetchedAt = Now }.IsFailure);
        Assert.False(new DeepseekResult { UsageError = "no-user-token", FetchedAt = Now }.IsFailure);
        Assert.False(new DeepseekResult { BalanceError = "no-api-key", UsageError = "no-user-token", FetchedAt = Now }.IsFailure);
        Assert.True(new DeepseekResult { BalanceError = "key-invalid", FetchedAt = Now }.IsFailure);
        Assert.True(new DeepseekResult { UsageError = "token-expired", FetchedAt = Now }.IsFailure);
        Assert.True(new DeepseekResult { UsageError = "error", FetchedAt = Now }.IsFailure);
        // The "wrong" configuration code is still a failure (same as Rust closures).
        Assert.True(new DeepseekResult { BalanceError = "no-user-token", FetchedAt = Now }.IsFailure);
        Assert.True(new DeepseekResult { UsageError = "no-api-key", FetchedAt = Now }.IsFailure);
        Assert.True(new DeepseekResult { BalanceError = "probe-timeout", UsageError = "probe-timeout", FetchedAt = Now }.IsFailure);
        Assert.True(DeepseekResult.Failure("probe-exit-error", Now).HasError);
        Assert.False(new DeepseekResult { FetchedAt = Now }.HasError);
    }

    // ---- Kimi ----

    private static QuotaResult Snapshot(DateTimeOffset at) => new()
    {
        Windows =
        [
            new QuotaWindow { Kind = QuotaWindowKind.FiveHour, Percent = 10, ResetAt = Now.AddHours(5) },
            new QuotaWindow { Kind = QuotaWindowKind.Weekly, Percent = 20, ResetAt = Now.AddDays(7) },
            new QuotaWindow { Kind = QuotaWindowKind.Monthly, Percent = 30, ResetAt = null },
        ],
        Extra = new ExtraInfo { State = ExtraState.Ready, BalanceCents = 1000, MonthlyEnabled = true, MonthlyUsedCents = 1200, MonthlyLimitCents = 10000 },
        FetchedAt = at,
        Error = null,
    };

    [Fact]
    public void Kimi_is_failure_only_for_non_no_token_errors()
    {
        Assert.False(new QuotaResult { FetchedAt = Now }.IsFailure);
        Assert.False(new QuotaResult { Error = "no-token", FetchedAt = Now }.IsFailure);
        Assert.True(new QuotaResult { Error = "token-expired", FetchedAt = Now }.IsFailure);
        Assert.True(new QuotaResult { Error = "parse-error", FetchedAt = Now }.IsFailure);
        Assert.True(new QuotaResult { Error = "HttpRequestException", FetchedAt = Now }.IsFailure);
        Assert.True(new QuotaResult { Error = "probe-timeout", FetchedAt = Now }.IsFailure);
    }

    [Fact]
    public void Kimi_failure_copies_the_whole_last_snapshot_and_keeps_its_own_error()
    {
        QuotaResult old = Snapshot(Earlier);
        QuotaResult failed = QuotaResult.Failure("HttpRequestException", Now);
        Assert.Empty(failed.Windows);
        Assert.Null(failed.Extra);

        QuotaResult merged = failed.FillMissingFrom(old);
        Assert.Equal(old.Windows, merged.Windows);
        Assert.Equal(old.Extra, merged.Extra);
        Assert.Equal(Earlier, merged.FetchedAt);
        Assert.Equal("HttpRequestException", merged.Error);
        Assert.True(merged.IsFailure);
        // The original immutable records are untouched.
        Assert.Empty(failed.Windows);
        Assert.Equal(Now, failed.FetchedAt);
    }

    [Fact]
    public void Kimi_success_never_borrows_the_old_list_and_later_failure_replays_only_the_last_good()
    {
        QuotaResult old = Snapshot(Earlier);
        QuotaResult next = new()
        {
            Windows =
            [
                new QuotaWindow { Kind = QuotaWindowKind.FiveHour, Percent = 40 },
                new QuotaWindow { Kind = QuotaWindowKind.Monthly, Percent = 50 },
            ],
            Extra = old.Extra,
            FetchedAt = Now,
            Error = null,
        };

        QuotaResult merged = next.FillMissingFrom(old);
        Assert.Equal(next, merged); // a success never merges
        Assert.DoesNotContain(merged.Windows, w => w.Kind == QuotaWindowKind.Weekly);
        Assert.Equal(Now, merged.FetchedAt);

        QuotaResult later = QuotaResult.Failure("TaskCanceledException", Now.AddMinutes(5)).FillMissingFrom(merged);
        Assert.Equal([QuotaWindowKind.FiveHour, QuotaWindowKind.Monthly], later.Windows.Select(w => w.Kind));
        Assert.Equal(Now, later.FetchedAt);
        Assert.True(later.IsFailure);
        Assert.Equal("TaskCanceledException", later.Error);
    }

    [Fact]
    public void Kimi_no_token_is_configuration_and_never_replays_last_good()
    {
        QuotaResult old = Snapshot(Earlier);
        QuotaResult config = QuotaResult.Failure("no-token", Now);
        QuotaResult merged = config.FillMissingFrom(old);
        Assert.Empty(merged.Windows);
        Assert.Null(merged.Extra);
        Assert.Equal(Now, merged.FetchedAt);
        Assert.False(merged.IsFailure);
    }

    [Fact]
    public void Kimi_expired_token_is_a_failure_and_replays_last_good_under_the_marker()
    {
        QuotaResult old = Snapshot(Earlier);
        QuotaResult expired = QuotaResult.Failure("token-expired", Now);
        QuotaResult merged = expired.FillMissingFrom(old);
        Assert.Equal(old.Windows, merged.Windows);
        Assert.Equal(Earlier, merged.FetchedAt);
        Assert.True(merged.IsFailure);
        Assert.Equal("token-expired", merged.Error);
        // The tray tooltip shows last-good windows plus the failure suffix.
        Assert.Equal("Kimi 5h 10% · week 20% · month 30% (fetch failed)", TrayTooltip.KimiLine(merged));
        // Header says Fetch failed, not the last-good timestamp.
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.KimiHeader(merged, Now));
    }

    [Fact]
    public void Kimi_fill_without_last_good_is_a_no_op()
    {
        QuotaResult failed = QuotaResult.Failure("probe-invalid-json", Now);
        Assert.Equal(failed, failed.FillMissingFrom(null));
    }
}
