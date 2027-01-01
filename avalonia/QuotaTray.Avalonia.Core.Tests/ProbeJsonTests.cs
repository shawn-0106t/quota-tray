using QuotaTray.Avalonia.Core;
using Xunit;

namespace QuotaTray.Avalonia.Core.Tests;

/// <summary>
/// Probe stdout JSON shapes. Verified against the serde attributes in
/// quota.rs / deepseek/mod.rs and the DTO mirrors in src/common.ts; values are
/// hand-written, desensitized samples (no live probe output is checked in).
/// </summary>
public class ProbeJsonTests
{
    private const string KimiSuccess = """
    {
      "windows": [
        { "kind": "five_hour", "percent": 31.0, "resetAt": "2026-12-25T18:11:15+08:00" },
        { "kind": "monthly", "percent": 12.0, "resetAt": "2026-12-31T23:59:59+08:00" }
      ],
      "extra": {
        "state": "Ready",
        "balanceCents": 1000,
        "monthlyEnabled": true,
        "monthlyUsedCents": 1200,
        "monthlyLimitCents": 10000
      },
      "fetchedAt": "2026-12-25T18:11:15.123456789+08:00",
      "error": null
    }
    """;

    private const string DeepSeekSuccess = """
    {
      "balance": { "isAvailable": true, "currency": "CNY", "total": 100.0, "granted": 50.0, "toppedUp": 50.0 },
      "usage": {
        "monthTokens": 2450000,
        "monthRequests": 4200,
        "monthCost": 3.0,
        "cacheHitRate": 66.66666666666667,
        "todayTokens": 27000,
        "todayCost": 0.43,
        "usageSuspect": false,
        "byModel": [
          { "model": "deepseek-v4-pro", "displayName": "V4 Pro", "monthTokens": 1330000, "monthRequests": 1200,
            "monthCost": 2.5, "cacheHitRate": 80.0, "todayTokens": 17500, "todayCost": 0.35 },
          { "model": "deepseek-v4-flash", "displayName": "V4 Flash", "monthTokens": 1120000, "monthRequests": 3000,
            "monthCost": 0.5, "cacheHitRate": 50.0, "todayTokens": 9500, "todayCost": 0.08 }
        ]
      },
      "balanceError": null,
      "usageError": null,
      "fetchedAt": "2026-12-25T18:11:15+08:00"
    }
    """;

    // ---- Kimi wire ----

    [Fact]
    public void Kimi_probe_json_parses_windows_extra_and_fetchedAt()
    {
        Assert.True(ProbeJson.TryParseQuota(KimiSuccess, out QuotaResult? result));
        Assert.NotNull(result);
        Assert.Null(result!.Error);
        Assert.False(result.IsFailure);
        Assert.Equal(2, result.Windows.Count);

        QuotaWindow five = result.Windows[0];
        Assert.Equal(QuotaWindowKind.FiveHour, five.Kind);
        Assert.Equal(31.0, five.Percent);
        Assert.Equal(new DateTimeOffset(2026, 12, 25, 18, 11, 15, TimeSpan.FromHours(8)), five.ResetAt);

        QuotaWindow month = result.Windows[1];
        Assert.Equal(QuotaWindowKind.Monthly, month.Kind);
        Assert.Equal(12.0, month.Percent);
        Assert.Equal(new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.FromHours(8)), month.ResetAt);

        ExtraInfo extra = result.Extra!;
        Assert.Equal(ExtraState.Ready, extra.State);
        Assert.Equal(1000, extra.BalanceCents);
        Assert.True(extra.MonthlyEnabled);
        Assert.Equal(1200, extra.MonthlyUsedCents);
        Assert.Equal(10000, extra.MonthlyLimitCents);

        // Chrono's nine-digit fraction is truncated to .NET ticks (100 ns).
        Assert.Equal(
            new DateTimeOffset(2026, 12, 25, 18, 11, 15, TimeSpan.FromHours(8)).AddTicks(1_234_567),
            result.FetchedAt);

        // The tooltip / layout / stamp all agree with this payload.
        Assert.Equal("Kimi 5h 31% · month 12%", TrayTooltip.KimiLine(result));
        QuotaLayout layout = QuotaLayouts.Build(result.Windows);
        Assert.False(layout.Placeholder);
        Assert.Single(layout.Rows);
        Assert.Equal(
            new[] { "five_hour", "monthly" },
            layout.Rows[0].Select(c => QuotaWindowKinds.WireName(c.Kind)).ToArray());
    }

    [Fact]
    public void Kimi_no_token_probe_json_is_a_valid_configuration_state()
    {
        const string json = """
        {"windows": [], "extra": null, "fetchedAt": "2026-12-25T18:11:15+08:00", "error": "no-token"}
        """;
        QuotaResult result = ProbeJson.ParseQuota(json);
        Assert.Empty(result.Windows);
        Assert.Null(result.Extra);
        Assert.Equal("no-token", result.Error);
        Assert.False(result.IsFailure);
        Assert.Equal(new HeaderStamp("Not configured", false), StatusTexts.KimiHeader(result, new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        Assert.Equal("Kimi --", TrayTooltip.KimiLine(result));
    }

    [Fact]
    public void Kimi_failed_probe_json_can_still_carry_last_good_windows_and_wallet()
    {
        const string json = """
        {
          "windows": [ { "kind": "five_hour", "percent": 31.0, "resetAt": null } ],
          "extra": { "state": "NoData", "balanceCents": null, "monthlyEnabled": false, "monthlyUsedCents": null, "monthlyLimitCents": null },
          "fetchedAt": "2026-12-25T18:11:15+08:00",
          "error": "HttpRequestException"
        }
        """;
        QuotaResult result = ProbeJson.ParseQuota(json);
        Assert.Equal("HttpRequestException", result.Error);
        Assert.True(result.IsFailure);
        Assert.Single(result.Windows);
        Assert.Null(result.Windows[0].ResetAt);
        Assert.Equal(ExtraState.NoData, result.Extra!.State);
        Assert.Null(result.Extra.BalanceCents);
        Assert.Equal("Kimi 5h 31% (fetch failed)", TrayTooltip.KimiLine(result));
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.KimiHeader(result, new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Kimi_wire_parser_accepts_minimal_documents_and_lenient_reset_dates()
    {
        QuotaResult minimal = ProbeJson.ParseQuota("""{"windows": [], "fetchedAt": "2026-12-25T18:11:15Z"}""");
        Assert.Empty(minimal.Windows);
        Assert.Null(minimal.Extra);
        Assert.Null(minimal.Error);

        // Missing/unparseable resetAt only drops that window's countdown.
        QuotaResult badReset = ProbeJson.ParseQuota("""
        {"windows": [{"kind": "weekly", "percent": 20.0, "resetAt": "not-a-date"}], "fetchedAt": "2026-12-25T18:11:15Z"}
        """);
        Assert.Single(badReset.Windows);
        Assert.Null(badReset.Windows[0].ResetAt);

        // Every enum state round-trips; unknown states fall back to NotActivated.
        foreach ((string state, ExtraState expected) in new[]
                 {
                     ("Ready", ExtraState.Ready),
                     ("NoData", ExtraState.NoData),
                     ("NotActivated", ExtraState.NotActivated),
                     ("SomethingElse", ExtraState.NotActivated),
                 })
        {
            QuotaResult r = ProbeJson.ParseQuota($$"""
            {"windows": [], "extra": {"state": "{{state}}", "balanceCents": 5, "monthlyEnabled": false}, "fetchedAt": "2026-12-25T18:11:15Z"}
            """);
            Assert.Equal(expected, r.Extra!.State);
            Assert.Equal(5, r.Extra.BalanceCents);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"windows": []}""")]
    [InlineData("""{"windows": {}, "fetchedAt": "2026-12-25T18:11:15Z"}""")]
    [InlineData("""{"windows": [], "fetchedAt": "not a date"}""")]
    [InlineData("""{"windows": [], "fetchedAt": 123}""")]
    [InlineData("""{"windows": [{"kind": "yearly", "percent": 1.0}], "fetchedAt": "2026-12-25T18:11:15Z"}""")]
    [InlineData("""{"windows": [{"percent": 1.0}], "fetchedAt": "2026-12-25T18:11:15Z"}""")]
    [InlineData("""{"windows": [{"kind": "five_hour"}], "fetchedAt": "2026-12-25T18:11:15Z"}""")]
    [InlineData("""{"windows": [{"kind": "five_hour", "percent": "31"}], "fetchedAt": "2026-12-25T18:11:15Z"}""")]
    [InlineData("""{"windows": [{"kind": "five_hour", "percent": 1e999}], "fetchedAt": "2026-12-25T18:11:15Z"}""")]
    [InlineData("""{"windows": [42], "fetchedAt": "2026-12-25T18:11:15Z"}""")]
    [InlineData("""{"windows": [], "extra": "Ready", "fetchedAt": "2026-12-25T18:11:15Z"}""")]
    [InlineData("""{"windows": [], "extra": {"balanceCents": "1000"}, "fetchedAt": "2026-12-25T18:11:15Z"}""")]
    [InlineData("""{"windows": [], "error": 42, "fetchedAt": "2026-12-25T18:11:15Z"}""")]
    [InlineData("""{"windows": [], "fetchedAt": "2026-12-25T18:11:15Z"} trailing""")]
    public void Kimi_malformed_or_wrong_shaped_probe_json_fails_to_parse(string json)
    {
        Assert.False(ProbeJson.TryParseQuota(json, out QuotaResult? result));
        Assert.Null(result);
        Assert.Throws<FormatException>(() => ProbeJson.ParseQuota(json));
    }

    [Fact]
    public void Parse_exceptions_never_echo_payload_content()
    {
        const string secretish = "sk-DO-NOT-LEAK-THIS-VALUE";
        string badKimi = "{\"windows\": [], \"fetchedAt\": \"bad\", \"error\": \"" + secretish + "\"}";
        FormatException kimi = Assert.Throws<FormatException>(() => ProbeJson.ParseQuota(badKimi));
        Assert.DoesNotContain(secretish, kimi.Message);

        string badDeepSeek = "{\"balance\": \"" + secretish + "\", \"fetchedAt\": \"2026-12-25T18:11:15Z\"}";
        FormatException deepSeek = Assert.Throws<FormatException>(() => ProbeJson.ParseDeepSeek(badDeepSeek));
        Assert.DoesNotContain(secretish, deepSeek.Message);

        Assert.Throws<FormatException>(() => DeepSeekParser.ParseUsage(badKimi, secretish));
        Assert.Throws<FormatException>(() => DeepSeekParser.ParseBalance(badKimi));
        Assert.Throws<FormatException>(() => DeepSeekParser.ParseToday(badKimi, secretish));
    }

    // ---- DeepSeek wire ----

    [Fact]
    public void DeepSeek_probe_json_parses_balance_usage_and_models()
    {
        Assert.True(ProbeJson.TryParseDeepSeek(DeepSeekSuccess, out DeepseekResult? result));
        Assert.NotNull(result);
        Assert.Null(result!.BalanceError);
        Assert.Null(result.UsageError);
        Assert.False(result.HasError);
        Assert.False(result.IsFailure);
        Assert.Equal(new DateTimeOffset(2026, 12, 25, 18, 11, 15, TimeSpan.FromHours(8)), result.FetchedAt);

        BalanceInfo balance = result.Balance!;
        Assert.True(balance.IsAvailable);
        Assert.Equal("CNY", balance.Currency);
        Assert.Equal(100.0, balance.Total);
        Assert.Equal(50.0, balance.Granted);
        Assert.Equal(50.0, balance.ToppedUp);

        UsageInfo usage = result.Usage!;
        Assert.Equal(2_450_000, usage.MonthTokens);
        Assert.Equal(4_200, usage.MonthRequests);
        Assert.Equal(3.0, usage.MonthCost);
        Assert.NotNull(usage.CacheHitRate);
        Assert.Equal(66.66666666666667, usage.CacheHitRate!.Value, 10);
        Assert.Equal(27_000, usage.TodayTokens);
        Assert.Equal(0.43, usage.TodayCost);
        Assert.False(usage.UsageSuspect);
        Assert.Equal(2, usage.ByModel.Count);

        ModelUsage pro = usage.ByModel[0];
        Assert.Equal("deepseek-v4-pro", pro.Model);
        Assert.Equal("V4 Pro", pro.DisplayName);
        Assert.Equal(1_330_000, pro.MonthTokens);
        Assert.Equal(1_200, pro.MonthRequests);
        Assert.Equal(2.5, pro.MonthCost);
        Assert.Equal(80.0, pro.CacheHitRate);
        Assert.Equal(17_500, pro.TodayTokens);
        Assert.Equal(0.35, pro.TodayCost);

        ModelUsage flash = usage.ByModel[1];
        Assert.Equal("deepseek-v4-flash", flash.Model);
        Assert.Equal("V4 Flash", flash.DisplayName);
        Assert.Equal(50.0, flash.CacheHitRate);

        // Display helpers on the probe payload.
        Assert.Equal("V4 Pro", StatusTexts.ModelName(pro));
        Assert.Equal("This month ¥3.00 · 2.45M tok", StatusTexts.SummaryText(usage, balance.Currency));
        Assert.Equal("DeepSeek ¥100.00", TrayTooltip.DeepSeekLine(result));
        Assert.Equal("Updated 18:11", StatusTexts.DeepSeekHeader(result, new DateTimeOffset(2026, 12, 25, 18, 30, 0, TimeSpan.FromHours(8))).Text);
    }

    [Fact]
    public void DeepSeek_unconfigured_probe_json_is_a_neutral_configuration_state()
    {
        const string json = """
        {"balance": null, "usage": null, "balanceError": "no-api-key", "usageError": "no-user-token", "fetchedAt": "2026-12-25T18:11:15+08:00"}
        """;
        DeepseekResult result = ProbeJson.ParseDeepSeek(json);
        Assert.Null(result.Balance);
        Assert.Null(result.Usage);
        Assert.True(result.HasError);
        Assert.False(result.IsFailure);
        Assert.Equal(new HeaderStamp("Not configured", false), StatusTexts.DeepSeekHeader(result, new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        Assert.Equal("DeepSeek --", TrayTooltip.DeepSeekLine(result));
        Assert.Equal("Not configured", StatusTexts.BalanceLineStatus(result));
        Assert.Equal("API key not set", StatusTexts.BalanceLineDetail(result));
        Assert.Equal("Usage token not configured", StatusTexts.UsageHint(result.UsageError));
    }

    [Fact]
    public void DeepSeek_partial_states_keep_the_error_and_the_live_half_apart()
    {
        // Usage token expired while the balance is live: failure, last-good balance still shown.
        const string expired = """
        {"balance": {"isAvailable": true, "currency": "CNY", "total": 10.5, "granted": 0.0, "toppedUp": 10.5},
         "usage": null, "balanceError": null, "usageError": "token-expired", "fetchedAt": "2026-12-25T18:11:15+08:00"}
        """;
        DeepseekResult r1 = ProbeJson.ParseDeepSeek(expired);
        Assert.True(r1.IsFailure);
        Assert.True(r1.HasError);
        Assert.Null(r1.Usage);
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.DeepSeekHeader(r1, new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        Assert.Equal("DeepSeek ¥10.50 (fetch failed)", TrayTooltip.DeepSeekLine(r1));
        Assert.Equal("Usage token expired — sign in again to sync", StatusTexts.UsageHint(r1.UsageError));
        Assert.Equal("Available", StatusTexts.BalanceLineStatus(r1));
        Assert.False(StatusTexts.BalanceLineIsBad(r1));

        // Usage-only account: balance is no-api-key, usage is live. Not a failure;
        // the header dates the provider and the balance block says Not configured.
        const string usageOnly = """
        {"balance": null, "usage": {"monthTokens": 5, "monthRequests": 1, "monthCost": 0.01, "cacheHitRate": null,
          "todayTokens": 5, "todayCost": 0.01, "usageSuspect": false, "byModel": []},
         "balanceError": "no-api-key", "usageError": null, "fetchedAt": "2026-12-25T18:11:15+08:00"}
        """;
        DeepseekResult r2 = ProbeJson.ParseDeepSeek(usageOnly);
        Assert.True(r2.HasError);
        Assert.False(r2.IsFailure);
        Assert.Equal("Not configured", StatusTexts.BalanceLineStatus(r2));
        Assert.False(StatusTexts.BalanceLineIsBad(r2));
        Assert.Equal("", StatusTexts.UsageHint(r2.UsageError));
        DateTimeOffset now = new(2026, 12, 25, 18, 30, 0, TimeSpan.FromHours(8));
        Assert.Equal(new HeaderStamp(Formats.FmtUpdated(r2.FetchedAt, now), false), StatusTexts.DeepSeekHeader(r2, now));

        // Balance-only account: usage is no-user-token.
        const string balanceOnly = """
        {"balance": {"isAvailable": false, "currency": "USD", "total": 0.0, "granted": 0.0, "toppedUp": 0.0},
         "usage": null, "balanceError": null, "usageError": "no-user-token", "fetchedAt": "2026-12-25T18:11:15+08:00"}
        """;
        DeepseekResult r3 = ProbeJson.ParseDeepSeek(balanceOnly);
        Assert.False(r3.IsFailure);
        Assert.Equal("DeepSeek $0.00", TrayTooltip.DeepSeekLine(r3));
        Assert.Equal("Insufficient balance", StatusTexts.BalanceLineStatus(r3));
        Assert.True(StatusTexts.BalanceLineIsBad(r3));
        Assert.Equal("Granted $0.00 · Topped up $0.00", StatusTexts.BalanceLineDetail(r3));
    }

    [Fact]
    public void DeepSeek_wire_parser_keeps_unknown_models_and_defaults_missing_optional_fields()
    {
        const string json = """
        {
          "usage": {
            "monthTokens": 7, "monthCost": 0.5, "usageSuspect": true,
            "byModel": [ { "model": "vendor-new-model", "displayName": "Vendor New Model", "monthCost": 0.5, "cacheHitRate": null, "todayCost": 0.1 } ]
          },
          "fetchedAt": "2026-12-25T18:11:15Z"
        }
        """;
        DeepseekResult result = ProbeJson.ParseDeepSeek(json);
        Assert.Null(result.Balance);
        Assert.Null(result.BalanceError);
        Assert.Null(result.UsageError);
        ModelUsage model = result.Usage!.ByModel.Single();
        Assert.Equal("vendor-new-model", model.Model);
        Assert.Equal("Vendor New Model", model.DisplayName);
        Assert.Null(model.CacheHitRate);
        Assert.Equal(0, model.MonthTokens);
        Assert.Equal(0, model.MonthRequests);
        Assert.Equal(0, model.TodayTokens);
        Assert.Equal(0.1, model.TodayCost);
        Assert.True(result.Usage.UsageSuspect);
        Assert.True(result.Usage.VisibleModels().Count == 1);

        // Minimal payload: everything optional except fetchedAt.
        DeepseekResult minimal = ProbeJson.ParseDeepSeek("""{"fetchedAt": "2026-12-25T18:11:15Z"}""");
        Assert.Null(minimal.Balance);
        Assert.Null(minimal.Usage);
        Assert.False(minimal.HasError);
        Assert.False(minimal.IsFailure);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"fetchedAt": "not a date"}""")]
    [InlineData("""{"fetchedAt": "2026-12-25T18:11:15Z", "balance": "oops"}""")]
    [InlineData("""{"fetchedAt": "2026-12-25T18:11:15Z", "usage": []}""")]
    [InlineData("""{"fetchedAt": "2026-12-25T18:11:15Z", "balanceError": 5}""")]
    [InlineData("""{"fetchedAt": "2026-12-25T18:11:15Z", "usageError": true}""")]
    [InlineData("""{"fetchedAt": "2026-12-25T18:11:15Z", "balance": {"isAvailable": "yes"}}""")]
    [InlineData("""{"fetchedAt": "2026-12-25T18:11:15Z", "balance": {"total": "100"}}""")]
    [InlineData("""{"fetchedAt": "2026-12-25T18:11:15Z", "usage": {"byModel": {}}}""")]
    [InlineData("""{"fetchedAt": "2026-12-25T18:11:15Z", "usage": {"byModel": [42]}}""")]
    [InlineData("""{"fetchedAt": "2026-12-25T18:11:15Z", "usage": {"monthTokens": "12"}}""")]
    [InlineData("""{"fetchedAt": "2026-12-25T18:11:15Z", "usage": {"monthCost": "3.0"}}""")]
    [InlineData("""{"fetchedAt": "2026-12-25T18:11:15Z", "usage": {"cacheHitRate": "80"}}""")]
    [InlineData("""{"fetchedAt": "2026-12-25T18:11:15Z", "usage": {"usageSuspect": "no"}}""")]
    [InlineData("""{"fetchedAt": "2026-12-25T18:11:15Z", "usage": {"byModel": [{"monthTokens": "1"}]}}""")]
    public void DeepSeek_malformed_or_wrong_shaped_probe_json_fails_to_parse(string json)
    {
        Assert.False(ProbeJson.TryParseDeepSeek(json, out DeepseekResult? result));
        Assert.Null(result);
        Assert.Throws<FormatException>(() => ProbeJson.ParseDeepSeek(json));
    }

    [Fact]
    public void DeepSeek_wire_parser_rounds_fractional_integer_fields()
    {
        // i64 fields are emitted as integers by serde; a fractional number is
        // still an integral value, rounded half away from zero like the raw parser.
        const string json = """
        {"fetchedAt": "2026-12-25T18:11:15Z",
         "usage": {"monthTokens": 1.5, "monthRequests": 2.5, "todayTokens": -1.5, "todayCost": 0,
                   "byModel": [{"model": "m", "monthTokens": 1e3}]}}
        """;
        DeepseekResult result = ProbeJson.ParseDeepSeek(json);
        Assert.Equal(2, result.Usage!.MonthTokens);
        Assert.Equal(3, result.Usage.MonthRequests);
        Assert.Equal(-2, result.Usage.TodayTokens);
        Assert.Equal(1_000, result.Usage.ByModel[0].MonthTokens);
    }
}
