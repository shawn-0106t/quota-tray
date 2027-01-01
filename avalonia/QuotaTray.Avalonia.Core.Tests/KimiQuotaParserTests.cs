using QuotaTray.Avalonia.Core;
using Xunit;

namespace QuotaTray.Avalonia.Core.Tests;

/// <summary>
/// Raw Kimi payload parsing, ported from the quota.rs tests (PLAN §5.1) plus
/// the live-shape fixture. Managed mode only trusts usages.*; legacy mode keeps
/// limits[]/usage semantics with the L4 descriptor rules.
/// </summary>
public class KimiQuotaParserTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 25, 18, 0, 0, TimeSpan.FromHours(8));

    private static QuotaResult Parse(string json) => KimiQuotaParser.Parse(json, FixedNow);

    private static QuotaWindowKind[] Kinds(QuotaResult result) => [.. result.Windows.Select(w => w.Kind)];

    private static QuotaWindow? Window(QuotaResult result, QuotaWindowKind kind) =>
        result.Windows.FirstOrDefault(w => w.Kind == kind);

    // ---- managed mode ----

    [Fact]
    public void The_mixed_live_shape_is_managed_and_has_only_five_hour_and_monthly()
    {
        string json = TestFixtures.Read("kimi_usages_managed_mixed.json");
        QuotaResult result = Parse(json);
        Assert.Null(result.Error);
        Assert.Equal([QuotaWindowKind.FiveHour, QuotaWindowKind.Monthly], Kinds(result));

        QuotaWindow five = Window(result, QuotaWindowKind.FiveHour)!;
        Assert.Equal(31.0, five.Percent, 9);
        Assert.NotNull(five.ResetAt);

        QuotaWindow month = Window(result, QuotaWindowKind.Monthly)!;
        Assert.Equal(12.0, month.Percent, 9);
        Assert.NotNull(month.ResetAt);

        // limit_month_code (93 %) is a monthly sub-item, never the monthly card.
        Assert.Null(Window(result, QuotaWindowKind.Weekly));
        Assert.Equal(FixedNow, result.FetchedAt);
        Assert.True(result.Extra is not null);
        ExtraInfo extra = result.Extra!;
        Assert.Equal(ExtraState.Ready, extra.State);
        Assert.Equal(1000, extra.BalanceCents);
        Assert.True(extra.MonthlyEnabled);
        Assert.Equal(1200, extra.MonthlyUsedCents);
        Assert.Equal(10000, extra.MonthlyLimitCents);
    }

    [Fact]
    public void Pure_managed_ratios_become_cards_in_canonical_order_with_string_numbers_tolerated()
    {
        QuotaResult result = Parse("""
        {"usages": {
            "limit_month_total": {"used_ratio": "0.02"},
            "limit_5h": {"used_ratio": "0.05"}
        }}
        """);
        Assert.Null(result.Error);
        Assert.Equal([QuotaWindowKind.FiveHour, QuotaWindowKind.Monthly], Kinds(result));
        Assert.Equal(5.0, Window(result, QuotaWindowKind.FiveHour)!.Percent, 9);
        Assert.Equal(2.0, Window(result, QuotaWindowKind.Monthly)!.Percent, 9);
        Assert.All(result.Windows, w => Assert.Null(w.ResetAt));
        // quota_from_root always attaches an ExtraInfo (default NotActivated).
        Assert.NotNull(result.Extra);
        Assert.Equal(ExtraState.NotActivated, result.Extra!.State);
    }

    [Fact]
    public void A_managed_response_may_carry_all_three_windows_in_canonical_order()
    {
        QuotaResult result = Parse("""
        {"usages": {
            "limit_month_total": {"used_ratio": 0.3},
            "limit_7d": {"used_ratio": 0.2, "reset_time": "2026-12-31T00:00:00Z"},
            "limit_5h": {"used_ratio": 0.1}
        }}
        """);
        Assert.Null(result.Error);
        Assert.Equal([QuotaWindowKind.FiveHour, QuotaWindowKind.Weekly, QuotaWindowKind.Monthly], Kinds(result));
        Assert.Equal(10.0, Window(result, QuotaWindowKind.FiveHour)!.Percent, 9);
        Assert.Equal(20.0, Window(result, QuotaWindowKind.Weekly)!.Percent, 9);
        Assert.NotNull(Window(result, QuotaWindowKind.Weekly)!.ResetAt);
        Assert.Equal(30.0, Window(result, QuotaWindowKind.Monthly)!.Percent, 9);
    }

    [Fact]
    public void Limit_month_code_never_stands_in_for_the_monthly_total()
    {
        QuotaResult withoutTotal = Parse("""
        {"usages": {
            "limit_5h": {"used_ratio": 0.4},
            "limit_month_code": {"used_ratio": 0.9, "reset_time": "2026-12-31T00:00:00Z"}
        }}
        """);
        Assert.Null(withoutTotal.Error);
        Assert.Equal([QuotaWindowKind.FiveHour], Kinds(withoutTotal));

        // The code slice is ignored even when its own shape is junk, and the
        // total's ratio wins when present.
        QuotaResult withTotal = Parse("""
        {"usages": {
            "limit_month_total": {"used_ratio": 0.2},
            "limit_month_code": {"used_ratio": 7}
        }}
        """);
        Assert.Null(withTotal.Error);
        Assert.Equal([QuotaWindowKind.Monthly], Kinds(withTotal));
        Assert.Equal(20.0, Window(withTotal, QuotaWindowKind.Monthly)!.Percent, 9);
    }

    [Fact]
    public void A_bad_managed_ratio_fails_the_whole_parse()
    {
        string[] badValues = ["-0.01", "1.01", "\"NaN\"", "\"inf\"", "\"oops\"", "true", "null", "{}", "[0.5]", "1e307"];
        foreach (string key in new[] { "limit_5h", "limit_7d", "limit_month_total" })
        {
            foreach (string bad in badValues)
            {
                string json = key switch
                {
                    "limit_5h" => """{"usages":{"limit_5h":{"used_ratio":""" + bad + """},"limit_month_total":{"used_ratio":0.2}}}""",
                    "limit_7d" => """{"usages":{"limit_5h":{"used_ratio":0.1},"limit_7d":{"used_ratio":""" + bad + """},"limit_month_total":{"used_ratio":0.2}}}""",
                    _ => """{"usages":{"limit_5h":{"used_ratio":0.1},"limit_month_total":{"used_ratio":""" + bad + "}}}",
                };
                QuotaResult result = Parse(json);
                Assert.Equal("parse-error", result.Error);
                Assert.Empty(result.Windows);
                Assert.Null(result.Extra);
                Assert.True(result.IsFailure);
                Assert.Equal(FixedNow, result.FetchedAt);
            }
        }

        foreach (string badEntry in new[] { "null", "\"oops\"", "[]", "{}", "{\"used_ratio\":null}" })
        {
            QuotaResult result = Parse("""{"usages":{"limit_5h":{"used_ratio":0.1},"limit_month_total":""" + badEntry + "}}");
            Assert.Equal("parse-error", result.Error);
            Assert.Empty(result.Windows);
            Assert.Null(result.Extra);
        }
    }

    [Fact]
    public void Ratio_boundaries_zero_and_one_are_valid()
    {
        QuotaResult result = Parse("""{"usages":{"limit_5h":{"used_ratio":0},"limit_month_total":{"used_ratio":1}}}""");
        Assert.Null(result.Error);
        Assert.Equal([QuotaWindowKind.FiveHour, QuotaWindowKind.Monthly], Kinds(result));
        Assert.Equal(0.0, Window(result, QuotaWindowKind.FiveHour)!.Percent);
        Assert.Equal(100.0, Window(result, QuotaWindowKind.Monthly)!.Percent);
    }

    [Fact]
    public void A_missing_or_bad_reset_time_only_drops_the_countdown()
    {
        foreach (string? reset in new[] { null, "\"reset_time\":\"not a date\"", "\"reset_time\":12" })
        {
            string entry = reset is null
                ? """{"used_ratio":0.4}"""
                : """{"used_ratio":0.4,""" + reset + "}";
            QuotaResult result = Parse("""{"usages":{"limit_5h":""" + entry + "}}");
            Assert.Null(result.Error);
            QuotaWindow five = Window(result, QuotaWindowKind.FiveHour)!;
            Assert.Equal(40.0, five.Percent, 9);
            Assert.Null(five.ResetAt);
        }

        QuotaResult withReset = Parse("""{"usages":{"limit_5h":{"used_ratio":0.4,"reset_time":"2026-12-25T10:11:14Z"}}}""");
        Assert.NotNull(Window(withReset, QuotaWindowKind.FiveHour)!.ResetAt);
        Assert.Equal(new DateTimeOffset(2026, 12, 25, 10, 11, 14, TimeSpan.Zero), Window(withReset, QuotaWindowKind.FiveHour)!.ResetAt!.Value.ToUniversalTime());
    }

    [Fact]
    public void Reset_time_accepts_the_looser_shapes_the_backend_parses()
    {
        foreach (string reset in new[]
        {
            "2026-12-25T18:11:15Z",
            "2026-12-25T18:11:15.173024+08:00",
            "2026-12-25 18:11:15 +08:00",
            "2026-12-25 18:11:15 +0800",
            "2026-12-25T18:11:15 +08:00",
            "2026-12-25 18:11:15.123 +08:00",
            "2026-12-25 18:11:15",
            "2026-12-25T18:11:15",
        })
        {
            QuotaResult result = Parse("{\"usages\":{\"limit_5h\":{\"used_ratio\":0.4,\"reset_time\":\"" + reset + "\"}}}");
            Assert.Null(result.Error);
            Assert.True(Window(result, QuotaWindowKind.FiveHour)!.ResetAt is not null, "reset: " + reset);
        }

        // RFC3339 with a nanosecond fraction (chrono's own serialization).
        Assert.True(IsoTime.TryParse("2026-12-25T18:11:15.173024123+08:00", out DateTimeOffset parsed));
        Assert.Equal(new DateTimeOffset(2026, 12, 25, 18, 11, 15, TimeSpan.FromHours(8)).AddTicks(1_730_241), parsed);
        Assert.False(IsoTime.TryParse("not a date", out _));
        Assert.False(IsoTime.TryParse("2026-13-40T00:00:00Z", out _));
    }

    [Fact]
    public void Managed_values_ignore_legacy_overrides_and_legacy_reset_time()
    {
        QuotaResult result = Parse("""
        {
          "usage": {"limit": "100", "remaining": "1", "resetTime": "2026-12-31T20:11:15Z"},
          "limits": [{
            "window": {"duration": 300, "timeUnit": "UNIT_MINUTE"},
            "detail": {"used": "99", "limit": "100", "resetTime": "2026-12-25T18:00:00Z"}
          }],
          "usages": {
            "limit_5h": {"used_ratio": 0.25},
            "limit_month_total": {"used_ratio": 0.3}
          }
        }
        """);
        Assert.Null(result.Error);
        Assert.Equal([QuotaWindowKind.FiveHour, QuotaWindowKind.Monthly], Kinds(result));
        QuotaWindow five = Window(result, QuotaWindowKind.FiveHour)!;
        Assert.Equal(25.0, five.Percent, 9);
        Assert.Null(five.ResetAt);
        QuotaWindow month = Window(result, QuotaWindowKind.Monthly)!;
        Assert.Equal(30.0, month.Percent, 9);
        Assert.Null(month.ResetAt);
        Assert.Null(Window(result, QuotaWindowKind.Weekly));
    }

    [Fact]
    public void Managed_five_hour_falls_back_only_to_a_described_legacy_window()
    {
        // No descriptor: limits[0] is a legacy guess and must not be borrowed.
        QuotaResult unnamed = Parse("""
        {"limits": [{"detail": {"used": "90", "limit": "100"}}],
         "usages": {"limit_month_total": {"used_ratio": 0.2}}}
        """);
        Assert.Null(unnamed.Error);
        Assert.Equal([QuotaWindowKind.Monthly], Kinds(unnamed));

        QuotaResult described = Parse("""
        {"limits": [
            {"window": {"duration": 90, "timeUnit": "TIME_UNIT_MINUTE"}, "detail": {"used": "70", "limit": "100"}},
            {"window": {"duration": 300, "timeUnit": "TIME_UNIT_MINUTE"}, "detail": {"used": "42", "limit": "100"}}
         ],
         "usages": {"limit_month_total": {"used_ratio": 0.2}}}
        """);
        Assert.Null(described.Error);
        Assert.Equal([QuotaWindowKind.FiveHour, QuotaWindowKind.Monthly], Kinds(described));
        Assert.Equal(42.0, Window(described, QuotaWindowKind.FiveHour)!.Percent, 9);
        Assert.Equal(20.0, Window(described, QuotaWindowKind.Monthly)!.Percent, 9);
    }

    [Fact]
    public void Managed_five_hour_fallback_skips_an_unusable_duplicate_descriptor()
    {
        QuotaResult result = Parse("""
        {"limits": [
            {"window": {"duration": 300, "timeUnit": "UNIT_MINUTE"}, "detail": {}},
            {"window": {"duration": 300, "timeUnit": "UNIT_MINUTE"}, "detail": {"used": "10", "limit": "100"}}
         ],
         "usages": {"limit_month_total": {"used_ratio": 0.2}}}
        """);
        Assert.Null(result.Error);
        Assert.Equal([QuotaWindowKind.FiveHour, QuotaWindowKind.Monthly], Kinds(result));
        Assert.Equal(10.0, Window(result, QuotaWindowKind.FiveHour)!.Percent, 9);
    }

    [Fact]
    public void Five_hour_descriptors_accept_both_unit_spellings_and_reject_guesses()
    {
        string[] valid =
        [
            """{"duration": 300, "timeUnit": "UNIT_MINUTE"}""",
            """{"duration": 300, "timeUnit": "TIME_UNIT_MINUTE"}""",
            """{"duration": 18000, "timeUnit": "UNIT_SECOND"}""",
            """{"duration": 18000, "timeUnit": "TIME_UNIT_SECOND"}""",
            """{"duration": 300}""",
        ];
        foreach (string window in valid)
        {
            QuotaResult legacy = Parse("""{"limits":[{"window":""" + window + ""","detail":{"used":"1","limit":"100"}}]}""");
            Assert.Null(legacy.Error);
            Assert.Equal([QuotaWindowKind.FiveHour], Kinds(legacy));
            Assert.Equal(1.0, Window(legacy, QuotaWindowKind.FiveHour)!.Percent, 9);

            QuotaResult managed = Parse("""{"limits":[{"window":""" + window + ""","detail":{"used":"1","limit":"100"}}],"usages":{"limit_month_total":{"used_ratio":0.2}}}""");
            Assert.Null(managed.Error);
            Assert.Equal([QuotaWindowKind.FiveHour, QuotaWindowKind.Monthly], Kinds(managed));
        }

        string[] unknown =
        [
            """{"duration": 300, "timeUnit": "UNIT_HOUR"}""",
            """{"duration": 300, "timeUnit": "TIME_UNIT_HOUR"}""",
            """{"duration": 18000, "timeUnit": "UNIT_MINUTE"}""",
            """{"duration": 300, "timeUnit": "UNIT_SECOND"}""",
            """{"duration": 18000, "timeUnit": "TIME_UNIT_MINUTE"}""",
            """{"duration": 300, "timeUnit": 5}""",
            """{"duration": 300, "timeUnit": null}""",
        ];
        foreach (string window in unknown)
        {
            // A descriptor naming another/unknown unit still suppresses limits[0].
            QuotaResult legacy = Parse("""{"limits":[{"window":""" + window + ""","detail":{"used":"1","limit":"100"}}]}""");
            Assert.Null(legacy.Error);
            Assert.Empty(legacy.Windows);

            QuotaResult managed = Parse("""{"limits":[{"window":""" + window + ""","detail":{"used":"1","limit":"100"}}],"usages":{"limit_month_total":{"used_ratio":0.2}}}""");
            Assert.Null(managed.Error);
            Assert.Equal([QuotaWindowKind.Monthly], Kinds(managed));
        }
    }

    // ---- legacy mode ----

    [Fact]
    public void A_legacy_response_still_yields_five_hour_and_weekly()
    {
        QuotaResult result = Parse("""
        {
          "limits": [{"detail": {"used": "5", "limit": "100", "resetTime": "2026-12-25T18:00:00Z"}}],
          "usage": {"limit": "40", "remaining": "30", "resetTime": "2026-12-31T20:11:15Z"}
        }
        """);
        Assert.Null(result.Error);
        Assert.Equal([QuotaWindowKind.FiveHour, QuotaWindowKind.Weekly], Kinds(result));
        QuotaWindow five = Window(result, QuotaWindowKind.FiveHour)!;
        Assert.Equal(5.0, five.Percent, 9);
        Assert.NotNull(five.ResetAt);
        QuotaWindow week = Window(result, QuotaWindowKind.Weekly)!;
        Assert.Equal(25.0, week.Percent, 9);
        Assert.NotNull(week.ResetAt);
    }

    [Fact]
    public void Week_percent_authority_order_is_ratio_then_used_over_limit_then_limit_minus_remaining()
    {
        QuotaResult ratio = Parse("""
        {"usage": {"limit": "100", "remaining": "100", "resetTime": "2026-11-26T20:11:15+08:00"},
         "usages": {"limit_7d": {"used_ratio": "0.0013"}}}
        """);
        Assert.Null(ratio.Error);
        Assert.Equal([QuotaWindowKind.Weekly], Kinds(ratio));
        Assert.Equal(0.13, Window(ratio, QuotaWindowKind.Weekly)!.Percent, 9);
        Assert.NotNull(Window(ratio, QuotaWindowKind.Weekly)!.ResetAt);

        QuotaResult pair = Parse("""{"usage": {"limit": "40", "remaining": "30"}}""");
        Assert.Equal(25.0, Window(pair, QuotaWindowKind.Weekly)!.Percent, 9);

        QuotaResult used = Parse("""{"usage": {"used": "12", "limit": "48"}}""");
        Assert.Equal(25.0, Window(used, QuotaWindowKind.Weekly)!.Percent, 9);

        // `used: null` means "no number here", not zero: the limit/remaining pair drives it.
        QuotaResult nullUsed = Parse("""{"usage": {"used": null, "limit": "100", "remaining": "40"}}""");
        Assert.Equal(60.0, Window(nullUsed, QuotaWindowKind.Weekly)!.Percent, 9);

        QuotaResult ratioOnly = Parse("""{"usages": {"limit_7d": {"used_ratio": 0.4}}}""");
        Assert.Null(ratioOnly.Error);
        Assert.Equal([QuotaWindowKind.Weekly], Kinds(ratioOnly));
        Assert.Equal(40.0, Window(ratioOnly, QuotaWindowKind.Weekly)!.Percent, 9);
        Assert.Null(Window(ratioOnly, QuotaWindowKind.Weekly)!.ResetAt);

        // The console's ratio still wins even when `usage` is numberless.
        QuotaResult ratioWithEmptyUsage = Parse("""
        {"limits": [{"detail": {"used": "5", "limit": "100"}}],
         "usages": {"limit_7d": {"used_ratio": 0.5}},
         "usage": {}}
        """);
        Assert.Equal([QuotaWindowKind.FiveHour, QuotaWindowKind.Weekly], Kinds(ratioWithEmptyUsage));
        Assert.Equal(50.0, Window(ratioWithEmptyUsage, QuotaWindowKind.Weekly)!.Percent, 9);
    }

    [Fact]
    public void A_bad_present_legacy_used_ratio_fails_the_whole_parse()
    {
        string[] badValues = ["1e307", "1.01", "-0.01", "\"NaN\"", "\"inf\"", "\"oops\"", "true", "null", "{}", "[]"];
        foreach (string bad in badValues)
        {
            QuotaResult result = Parse("""{"usages": {"limit_7d": {"used_ratio": """ + bad + """}}, "usage": {"used": "10", "limit": "20"}}""");
            Assert.Equal("parse-error", result.Error);
            Assert.Empty(result.Windows);
            Assert.Null(result.Extra);
        }

        foreach (string entry in new[] { "null", "{}", "\"oops\"" })
        {
            QuotaResult result = Parse("""{"usages": {"limit_7d": """ + entry + """}, "usage": {"used": "10", "limit": "20"}}""");
            Assert.Equal("parse-error", result.Error);
        }

        // The valid legacy ratio still wins and stays finite.
        QuotaResult good = Parse("""
        {"usages": {"limit_7d": {"used_ratio": 0.25}},
         "usage": {"used": "10", "limit": "20"}}
        """);
        Assert.Null(good.Error);
        Assert.Equal([QuotaWindowKind.Weekly], Kinds(good));
        Assert.Equal(25.0, Window(good, QuotaWindowKind.Weekly)!.Percent, 9);
    }

    [Fact]
    public void The_legacy_five_hour_is_the_first_limit_entry_and_a_descriptor_wins_over_position()
    {
        QuotaResult first = Parse("""
        {"limits": [
            {"detail": {"used": "1", "limit": "100"}},
            {"detail": {"used": "60", "limit": "100"}}
        ]}
        """);
        Assert.Equal(1.0, Window(first, QuotaWindowKind.FiveHour)!.Percent, 9);

        QuotaResult named = Parse("""
        {"limits": [
            {"window": {"duration": 10080, "timeUnit": "UNIT_MINUTE"}, "detail": {"used": "60", "limit": "100"}},
            {"window": {"duration": 300, "timeUnit": "UNIT_MINUTE"}, "detail": {"used": "1", "limit": "100"}}
        ]}
        """);
        Assert.Equal(1.0, Window(named, QuotaWindowKind.FiveHour)!.Percent, 9);

        // String-shaped durations are read through the numeric fallback.
        QuotaResult stringDur = Parse("""
        {"limits": [
            {"window": {"duration": "10080", "timeUnit": "UNIT_MINUTE"}, "detail": {"used": "60", "limit": "100"}},
            {"window": {"duration": "300", "timeUnit": "UNIT_MINUTE"}, "detail": {"used": "1", "limit": "100"}}
        ]}
        """);
        Assert.Equal(1.0, Window(stringDur, QuotaWindowKind.FiveHour)!.Percent, 9);
    }

    [Fact]
    public void A_named_five_hour_with_unusable_detail_borrows_nothing_from_limits_zero()
    {
        // The 5-hour descriptor comes with a non-object detail: no card, never limits[0].
        QuotaResult allNamed = Parse("""
        {"limits": [
            {"window": {"duration": 10080, "timeUnit": "UNIT_MINUTE"}, "detail": {"used": "60", "limit": "100"}},
            {"window": {"duration": 300, "timeUnit": "UNIT_MINUTE"}, "detail": "oops"}
        ]}
        """);
        Assert.Null(allNamed.Error);
        Assert.Empty(allNamed.Windows);

        // Same rule when the unreadable 5-hour entry is not first.
        QuotaResult mixed = Parse("""
        {"limits": [
            {"detail": {"used": "5", "limit": "100"}},
            {"window": {"duration": 300, "timeUnit": "UNIT_MINUTE"}, "detail": "unreadable"}
        ]}
        """);
        Assert.Null(mixed.Error);
        Assert.Empty(mixed.Windows);

        // Empty detail object: same answer; the readable descriptor still recognises the payload.
        QuotaResult emptyDetail = Parse("""
        {"limits": [{"window": {"duration": 300, "timeUnit": "UNIT_MINUTE"}, "detail": {}}]}
        """);
        Assert.Null(emptyDetail.Error);
        Assert.Empty(emptyDetail.Windows);
    }

    [Fact]
    public void A_redefined_window_set_yields_no_five_hour_card()
    {
        QuotaResult result = Parse("""
        {"limits": [
            {"window": {"duration": 10080, "timeUnit": "UNIT_MINUTE"}, "detail": {"used": "60", "limit": "100"}},
            {"window": {"duration": 400, "timeUnit": "UNIT_MINUTE"}, "detail": {"used": "1", "limit": "100"}}
        ]}
        """);
        Assert.Null(result.Error);
        Assert.Empty(result.Windows);
    }

    [Fact]
    public void An_empty_window_object_is_not_a_descriptor_and_limits_zero_still_wins()
    {
        QuotaResult result = Parse("""
        {"limits": [
            {"detail": {"used": "5", "limit": "100"}},
            {"detail": {"used": "60", "limit": "100"}, "window": {}}
        ]}
        """);
        Assert.Null(result.Error);
        Assert.Equal([QuotaWindowKind.FiveHour], Kinds(result));
        Assert.Equal(5.0, Window(result, QuotaWindowKind.FiveHour)!.Percent, 9);
    }

    [Fact]
    public void A_numberless_usage_draws_no_week_card()
    {
        QuotaResult empty = Parse("""
        {"limits": [{"detail": {"used": "5", "limit": "100"}}], "usage": {}}
        """);
        Assert.Null(empty.Error);
        Assert.Equal([QuotaWindowKind.FiveHour], Kinds(empty));

        QuotaResult nan = Parse("""
        {"limits": [{"detail": {"used": "5", "limit": "100"}}], "usage": {"used": "NaN"}}
        """);
        Assert.Null(nan.Error);
        Assert.DoesNotContain(nan.Windows, w => w.Kind == QuotaWindowKind.Weekly);
    }

    [Fact]
    public void Hostile_legacy_numbers_never_emit_a_non_finite_percent()
    {
        QuotaResult overflow = Parse("""
        {"limits": [], "usage": {"used": "1e999", "limit": "1"}}
        """);
        Assert.Null(overflow.Error);
        Assert.Empty(overflow.Windows);

        // An infinite observed value makes the detail unreadable: no card, and no
        // recognised content at all means the payload is a failed fetch.
        QuotaResult hostileDetail = Parse("""
        {"limits": [{"detail": {"used": "1e999", "limit": "1"}}]}
        """);
        Assert.Equal("parse-error", hostileDetail.Error);

        QuotaResult absurd = Parse("""
        {"limits": [{"detail": {"used": "1e300", "limit": "1e-300"}}]}
        """);
        // A huge finite percent is possible in legacy mode; only non-finite is forbidden.
        Assert.All(absurd.Windows, w => Assert.True(double.IsFinite(w.Percent)));
    }

    [Fact]
    public void A_payload_that_parses_to_nothing_is_a_failed_fetch_but_recognised_empty_answers_are_valid()
    {
        QuotaResult unknown = Parse("""{"unexpected": true}""");
        Assert.Equal("parse-error", unknown.Error);
        Assert.True(unknown.IsFailure);
        Assert.Empty(unknown.Windows);
        Assert.Null(unknown.Extra);

        QuotaResult emptyLimits = Parse("""{"limits": []}""");
        Assert.Null(emptyLimits.Error);
        Assert.Empty(emptyLimits.Windows);
        Assert.NotNull(emptyLimits.Extra);

        QuotaResult wrongType = Parse("""{"limits": "oops"}""");
        Assert.Equal("parse-error", wrongType.Error);
        Assert.True(wrongType.IsFailure);

        string[] unusableBodies =
        [
            """{"limits": [1]}""",
            """{"usage": {}}""",
            """{"limits": [{"detail": null}]}""",
            """{"limits": [{"detail": "oops"}]}""",
            """{"limits": [{"detail": {}}]}""",
            """{"limits": [{"detail": {"remaining": "5"}}]}""",
            """{"limits": [{"window": {}}]}""",
            """{"usage": {"used": null}}""",
            """{"usages": {"limit_7d": {}}}""",
            """{"usage": {"used": "NaN"}}""",
            """{"limits": [{"detail": {"used": "NaN", "limit": "1"}}]}""",
            """{"booster_wallet": {}}""",
        ];
        foreach (string body in unusableBodies)
        {
            QuotaResult result = Parse(body);
            Assert.Equal("parse-error", result.Error);
            Assert.True(result.IsFailure);
        }

        QuotaResult walletOnly = Parse("""{"booster_wallet": {"status": "STATUS_ACTIVE", "balance": {"amountLeft": "100000000"}}}""");
        Assert.Null(walletOnly.Error);
        Assert.NotNull(walletOnly.Extra);
        Assert.Equal(ExtraState.Ready, walletOnly.Extra!.State);

        QuotaResult older = Parse("""{"usage": {"used": "50", "limit": "100"}}""");
        Assert.Null(older.Error);
        Assert.Equal([QuotaWindowKind.Weekly], Kinds(older));
    }

    [Fact]
    public void Invalid_json_is_JsonException_and_non_object_root_is_parse_error()
    {
        QuotaResult invalid = KimiQuotaParser.Parse("not json", FixedNow);
        Assert.Equal("JsonException", invalid.Error);
        Assert.Equal(FixedNow, invalid.FetchedAt);
        Assert.True(invalid.IsFailure);

        foreach (string root in new[] { "[]", "null", "\"text\"", "42" })
        {
            QuotaResult result = KimiQuotaParser.Parse(root, FixedNow);
            Assert.Equal("parse-error", result.Error);
            Assert.Equal(FixedNow, result.FetchedAt);
        }
    }

    // ---- Extra Usage wallet ----

    [Fact]
    public void Extra_reads_the_live_snake_case_wallet_and_converts_1e_8_yuan_to_cents()
    {
        QuotaResult result = Parse("""
        {"booster_wallet": {
            "status": "STATUS_ACTIVE",
            "balance": {"amountLeft": "14821300"},
            "monthlyChargeLimitEnabled": true,
            "monthlyUsed": {"priceInCents": "0"},
            "monthlyChargeLimit": {"priceInCents": "10000"}
        }}
        """);
        Assert.Null(result.Error);
        ExtraInfo extra = result.Extra!;
        Assert.Equal(ExtraState.Ready, extra.State);
        // (14_821_300 + 500_000) / 1_000_000 = 15 cents (rounded).
        Assert.Equal(15, extra.BalanceCents);
        Assert.True(extra.MonthlyEnabled);
        Assert.Equal(0, extra.MonthlyUsedCents);
        Assert.Equal(10000, extra.MonthlyLimitCents);
    }

    [Fact]
    public void Extra_still_accepts_the_camel_case_wallet_and_gateless_camel_is_active()
    {
        QuotaResult result = Parse("""{"boosterWallet": {"balance": {"amountLeft": "100000000"}}}""");
        Assert.Null(result.Error);
        Assert.Equal(ExtraState.Ready, result.Extra!.State);
        Assert.Equal(100, result.Extra.BalanceCents);
        Assert.False(result.Extra.MonthlyEnabled);
        Assert.Null(result.Extra.MonthlyUsedCents);
        Assert.Null(result.Extra.MonthlyLimitCents);

        QuotaResult noGate = Parse("""{"boosterWallet": {"balance": {"amountLeft": "5000000"}}}""");
        // 5_000_000 is 0.05 yuan -> (5_000_000 + 500_000) / 1_000_000 = 5 cents.
        Assert.Equal(5, noGate.Extra!.BalanceCents);
    }

    [Fact]
    public void Extra_is_not_activated_unless_the_wallet_is_active()
    {
        QuotaResult paused = Parse("""{"booster_wallet": {"status": "STATUS_PAUSED", "balance": {"amountLeft": "1"}}}""");
        Assert.Null(paused.Error);
        Assert.Equal(ExtraState.NotActivated, paused.Extra!.State);
        Assert.Null(paused.Extra.BalanceCents);

        QuotaResult disabled = Parse("""{"boosterWallet": {"isEnabled": false, "balance": {"amountLeft": "1"}}}""");
        Assert.Equal(ExtraState.NotActivated, disabled.Extra!.State);

        // A third rename of the live wallet must not turn its estimate into money:
        // snake_case with neither gate is fail-closed.
        QuotaResult gateless = Parse("""{"booster_wallet": {"balance": {"amountLeft": "100000000"}}}""");
        Assert.Null(gateless.Error);
        Assert.Equal(ExtraState.NotActivated, gateless.Extra!.State);
        Assert.Null(gateless.Extra.BalanceCents);

        // A key that exists with null/string is not proof of activation.
        QuotaResult nullGate = Parse("""{"booster_wallet": {"isEnabled": null, "status": "STATUS_ACTIVE", "balance": {"amountLeft": "100000000"}}}""");
        Assert.Equal(ExtraState.NotActivated, nullGate.Extra!.State);
    }

    [Fact]
    public void Extra_status_gate_is_case_insensitive_and_isEnabled_true_wins()
    {
        QuotaResult lower = Parse("""{"booster_wallet": {"status": "status_active", "balance": {"amountLeft": "1000000"}}}""");
        Assert.Equal(ExtraState.Ready, lower.Extra!.State);
        Assert.Equal(1, lower.Extra.BalanceCents);

        QuotaResult enabledWins = Parse("""{"booster_wallet": {"status": "STATUS_PAUSED", "isEnabled": true, "balance": {"amountLeft": "2000000"}}}""");
        Assert.Equal(ExtraState.Ready, enabledWins.Extra!.State);
        Assert.Equal(2, enabledWins.Extra.BalanceCents);

        QuotaResult disabledWins = Parse("""{"booster_wallet": {"status": "STATUS_ACTIVE", "isEnabled": false, "balance": {"amountLeft": "2000000"}}}""");
        Assert.Equal(ExtraState.NotActivated, disabledWins.Extra!.State);

        // The snake_case key shadows the camelCase one even when its value is null.
        QuotaResult shadowed = Parse("""{"booster_wallet": null, "boosterWallet": {"isEnabled": true, "balance": {"amountLeft": "100000000"}}}""");
        Assert.Null(shadowed.Error);
        Assert.Equal(ExtraState.NotActivated, shadowed.Extra!.State);
    }

    [Fact]
    public void Extra_without_a_wallet_is_not_activated_and_missing_or_unreadable_amount_is_NoData()
    {
        QuotaResult none = Parse("""{"usages": {"limit_month_total": {"used_ratio": 0.2}}}""");
        Assert.Equal(ExtraState.NotActivated, none.Extra!.State);
        Assert.False(none.Extra.MonthlyEnabled);

        // An active wallet (recognised by its gate) with no readable amount.
        QuotaResult noAmount = Parse("""{"boosterWallet": {"isEnabled": true, "balance": {}}}""");
        Assert.Null(noAmount.Error);
        Assert.Equal(ExtraState.NoData, noAmount.Extra!.State);
        Assert.Null(noAmount.Extra.BalanceCents);

        // A gateless camelCase wallet with neither amountLeft nor a gate is not
        // recognised content at all: the payload is a failed fetch, not NoData.
        QuotaResult unrecognised = Parse("""{"boosterWallet": {"balance": {}}}""");
        Assert.Equal("parse-error", unrecognised.Error);

        // IsEnabled=true + unreadable/hostile amountLeft -> active wallet with no data.
        QuotaResult huge = Parse("""{"booster_wallet": {"status": "STATUS_ACTIVE", "balance": {"amountLeft": 1e300}}}""");
        Assert.Equal(ExtraState.NoData, huge.Extra!.State);

        QuotaResult nan = Parse("""{"boosterWallet": {"isEnabled": true, "balance": {"amountLeft": "NaN"}}}""");
        Assert.Equal(ExtraState.NoData, nan.Extra!.State);

        // Decimal strings round to the nearest integer before the cents conversion.
        QuotaResult decimalString = Parse("""{"boosterWallet": {"isEnabled": true, "balance": {"amountLeft": "999999.6"}}}""");
        Assert.Equal(ExtraState.Ready, decimalString.Extra!.State);
        // get_i64("999999.6") = 1_000_000; (1_000_000 + 500_000) / 1_000_000 = 1 cent.
        Assert.Equal(1, decimalString.Extra.BalanceCents);
    }

    [Fact]
    public void Extra_monthly_bar_requires_enabled_true_and_reads_priceInCents()
    {
        QuotaResult result = Parse("""
        {"booster_wallet": {
            "status": "STATUS_ACTIVE",
            "balance": {"amountLeft": "1000000"},
            "monthlyChargeLimitEnabled": true,
            "monthlyUsed": {"priceInCents": 1200},
            "monthlyChargeLimit": {"priceInCents": "10000"}
        }}
        """);
        ExtraInfo extra = result.Extra!;
        Assert.True(extra.MonthlyEnabled);
        Assert.Equal(1200, extra.MonthlyUsedCents);
        Assert.Equal(10000, extra.MonthlyLimitCents);

        // enabled=false hides the bar even when the prices are present.
        QuotaResult off = Parse("""
        {"booster_wallet": {
            "status": "STATUS_ACTIVE", "balance": {"amountLeft": "1000000"},
            "monthlyChargeLimitEnabled": false,
            "monthlyUsed": {"priceInCents": 1200}, "monthlyChargeLimit": {"priceInCents": 10000}
        }}
        """);
        Assert.False(off.Extra!.MonthlyEnabled);
        Assert.Null(off.Extra.MonthlyUsedCents);
        Assert.Null(off.Extra.MonthlyLimitCents);
    }

    // ---- internal numeric helpers (pinned against the Rust semantics) ----

    [Fact]
    public void GetI64_accepts_float_and_decimal_string_shapes_and_rejects_hostile_values()
    {
        static bool ParseNumber(string literal, out long value)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(literal);
            return JsonRead.TryI64(doc.RootElement, out value);
        }

        Assert.True(ParseNumber("12", out long v)); Assert.Equal(12, v);
        Assert.True(ParseNumber("12.0", out v)); Assert.Equal(12, v);
        Assert.True(ParseNumber("12.4", out v)); Assert.Equal(12, v);
        Assert.True(ParseNumber("\"12.0\"", out v)); Assert.Equal(12, v);
        Assert.True(ParseNumber("\"12.6\"", out v)); Assert.Equal(13, v);
        Assert.False(ParseNumber("\"NaN\"", out _));
        Assert.False(ParseNumber("null", out _));
        Assert.False(ParseNumber("1e300", out _));
        Assert.False(ParseNumber("\"-1e300\"", out _));
        Assert.True(ParseNumber("1e18", out v)); Assert.Equal(1_000_000_000_000_000_000, v);
        Assert.True(ParseNumber("\"  -42 \"", out v)); Assert.Equal(-42, v);
        Assert.False(ParseNumber("true", out _));
    }

    [Fact]
    public void SatAdd_and_round_helpers_saturate_like_rust()
    {
        Assert.Equal(long.MaxValue, JsonRead.SatAdd(long.MaxValue, 1));
        Assert.Equal(long.MinValue, JsonRead.SatAdd(long.MinValue, -1));
        Assert.Equal(long.MaxValue, JsonRead.SatAdd(10, long.MaxValue));
        Assert.Equal(15, JsonRead.SatAdd(10, 5));
        Assert.Equal(-15, JsonRead.SatAdd(-10, -5));

        Assert.True(JsonRead.TryRoundToI64(12.5, out long rounded));
        Assert.Equal(13, rounded);
        Assert.True(JsonRead.TryRoundToI64(-12.5, out rounded));
        Assert.Equal(-13, rounded);
        Assert.True(JsonRead.TryRoundToI64(9223372036854775808.0, out rounded));
        Assert.Equal(long.MaxValue, rounded);
        Assert.False(JsonRead.TryRoundToI64(1e300, out _));
        Assert.False(JsonRead.TryRoundToI64(double.NaN, out _));
    }
}
