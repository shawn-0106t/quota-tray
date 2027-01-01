using QuotaTray.Avalonia.Core;
using Xunit;

namespace QuotaTray.Avalonia.Core.Tests;

/// <summary>
/// Raw DeepSeek document parsing, ported from src-tauri/src/deepseek/parse.rs
/// and its fixture tests. The fixtures live in src-tauri/tests/fixtures (copied
/// beside the test binary, read-only) and are inert, desensitized JSON.
/// </summary>
public class DeepSeekParserTests
{
    private static string AmountOk => TestFixtures.ReadMonth("amount_ok.json");
    private static string AmountSparse => TestFixtures.ReadMonth("amount_sparse.json");
    private static string CostOk => TestFixtures.ReadMonth("cost_ok.json");
    private static string BalanceOk => TestFixtures.Read("balance_ok.json");
    private static string AmountToday => TestFixtures.Read("amount_today.json");
    private static string CostToday => TestFixtures.Read("cost_today.json");

    private static bool Close(double a, double b) => Math.Abs(a - b) < 1e-6;

    private static ModelUsage Model(UsageInfo usage, string id) =>
        usage.ByModel.First(m => m.Model == id);

    // ---- balance ----

    [Fact]
    public void Balance_fixture_parses_available_CNY_amounts()
    {
        Assert.True(DeepSeekParser.TryParseBalance(BalanceOk, out BalanceInfo? balance));
        Assert.NotNull(balance);
        Assert.True(balance!.IsAvailable);
        Assert.Equal("CNY", balance.Currency);
        Assert.Equal(100.00, balance.Total);
        Assert.Equal(50.00, balance.Granted);
        Assert.Equal(50.00, balance.ToppedUp);
    }

    [Fact]
    public void Balance_accepts_number_or_string_amounts_and_keeps_only_the_first_currency_block()
    {
        string json = """
        {"is_available": true, "balance_infos": [
          {"currency": "USD", "total_balance": "1.25", "granted_balance": 0.5, "topped_up_balance": " 0.75 "},
          {"currency": "EUR", "total_balance": "9.00"}
        ]}
        """;
        BalanceInfo balance = DeepSeekParser.ParseBalance(json);
        Assert.True(balance.IsAvailable);
        Assert.Equal("USD", balance.Currency);
        Assert.Equal(1.25, balance.Total);
        Assert.Equal(0.5, balance.Granted);
        Assert.Equal(0.75, balance.ToppedUp);

        BalanceInfo noInfos = DeepSeekParser.ParseBalance("""{"is_available": true}""");
        Assert.True(noInfos.IsAvailable);
        Assert.Equal("CNY", noInfos.Currency);
        Assert.Equal(0, noInfos.Total);

        // A non-bool is_available is not "true".
        BalanceInfo wrongType = DeepSeekParser.ParseBalance("""{"is_available": "true"}""");
        Assert.False(wrongType.IsAvailable);
    }

    [Fact]
    public void A_200_that_is_not_a_balance_is_a_parse_error()
    {
        string[] bodies =
        [
            """{"code":40003,"msg":"Authorization Failed","data":null}""",
            """{"error":{"message":"Authentication Fails"}}""",
            "{}",
            "[]",
            "null",
            "not json",
            "",
        ];
        foreach (string body in bodies)
        {
            Assert.False(DeepSeekParser.TryParseBalance(body, out BalanceInfo? balance), "accepted a non-balance body: " + body);
            Assert.Null(balance);
            Assert.Throws<FormatException>(() => DeepSeekParser.ParseBalance(body));
        }

        // An account with no balance block at all still parses: is_available decides the card.
        BalanceInfo empty = DeepSeekParser.ParseBalance("""{"is_available":false}""");
        Assert.False(empty.IsAvailable);
        Assert.Equal(0.0, empty.Total);
        Assert.Equal("CNY", empty.Currency);
    }

    // ---- monthly usage ----

    [Fact]
    public void Usage_fixture_aggregates_tokens_requests_money_and_hit_rates()
    {
        UsageInfo u = DeepSeekParser.ParseUsage(AmountOk, CostOk);
        Assert.Equal(2, u.ByModel.Count);

        ModelUsage pro = Model(u, "deepseek-v4-pro");
        Assert.Equal(1_330_000, pro.MonthTokens);
        Assert.Equal(1_200, pro.MonthRequests);
        Assert.NotNull(pro.CacheHitRate);
        Assert.True(Close(pro.CacheHitRate!.Value, 80.0));
        Assert.True(pro.MonthCost == 2.50, "REQUEST is not money");
        Assert.Equal("V4 Pro", pro.DisplayName);

        ModelUsage flash = Model(u, "deepseek-v4-flash");
        Assert.Equal(1_120_000, flash.MonthTokens);
        Assert.Equal(3_000, flash.MonthRequests);
        Assert.NotNull(flash.CacheHitRate);
        Assert.True(Close(flash.CacheHitRate!.Value, 50.0));
        Assert.Equal(0.50, flash.MonthCost);
        Assert.Equal("V4 Flash", flash.DisplayName);

        Assert.Equal(2_450_000, u.MonthTokens);
        Assert.Equal(4_200, u.MonthRequests);
        Assert.Equal(3.00, u.MonthCost);
        Assert.Equal(0, u.TodayTokens);
        Assert.Equal(0.0, u.TodayCost);
        Assert.NotNull(u.CacheHitRate);
        Assert.True(Close(u.CacheHitRate!.Value, 200.0 / 3.0));
        Assert.False(u.UsageSuspect);
    }

    [Fact]
    public void The_month_payloads_days_rows_never_become_today()
    {
        // amount_ok/cost_ok carry a "@@TODAY@@" days[] row as bait; day rows are
        // UTC-bucketed and deliberately never aggregated (PLAN §5.2).
        UsageInfo u = DeepSeekParser.ParseUsage(AmountOk, CostOk);
        Assert.Equal(0, u.TodayTokens);
        Assert.Equal(0.0, u.TodayCost);
        Assert.Equal(0, Model(u, "deepseek-v4-pro").TodayTokens);
        Assert.Equal(0.0, Model(u, "deepseek-v4-flash").TodayCost);
    }

    [Fact]
    public void Usage_sparse_fixture_keeps_defaults_and_a_typeless_entry_still_counts()
    {
        UsageInfo u = DeepSeekParser.ParseUsage(AmountSparse, CostOk);
        ModelUsage pro = Model(u, "deepseek-v4-pro");
        Assert.Null(pro.CacheHitRate);
        Assert.Equal(0, pro.MonthTokens);
        Assert.Equal(2.50, pro.MonthCost);
        ModelUsage flash = Model(u, "deepseek-v4-flash");
        Assert.Equal(42, flash.MonthTokens);
        Assert.Equal(0, flash.MonthRequests);
        Assert.Null(flash.CacheHitRate);
    }

    [Fact]
    public void A_usage_payload_without_the_envelope_is_rejected_but_an_empty_month_is_valid()
    {
        const string empty = """{"code":0,"data":{}}""";
        Assert.False(DeepSeekParser.TryParseUsage(empty, empty, out _), "missing biz_data");
        Assert.False(DeepSeekParser.TryParseUsage("""{"code":0,"data":{"rows":[]}}""", """{"code":0,"data":{"rows":[]}}""", out _), "renamed field");
        Assert.False(DeepSeekParser.TryParseUsage("not json", empty, out _));

        const string none = """{"code":0,"data":{"biz_data":{}}}""";
        Assert.True(DeepSeekParser.TryParseUsage(none, none, out UsageInfo? usage));
        Assert.NotNull(usage);
        Assert.Empty(usage!.ByModel);
        Assert.Equal(0, usage.MonthTokens);
        Assert.Equal(0.0, usage.MonthCost);
        Assert.Null(usage.CacheHitRate);

        const string list = """{"code":0,"data":{"biz_data":[]}}""";
        Assert.True(DeepSeekParser.TryParseUsage(list, list, out UsageInfo? emptyList));
        Assert.Empty(emptyList!.ByModel);

        Assert.Throws<FormatException>(() => DeepSeekParser.ParseUsage(empty, empty));
    }

    [Fact]
    public void A_range_document_on_the_month_url_is_rejected()
    {
        Assert.False(DeepSeekParser.TryParseUsage(AmountToday, CostToday, out UsageInfo? usage));
        Assert.Null(usage);
        Assert.False(DeepSeekParser.TryParseUsage(AmountToday, CostOk, out _));
        Assert.False(DeepSeekParser.TryParseUsage(AmountOk, CostToday, out _));
    }

    // ---- today range pair ----

    [Fact]
    public void Today_range_fixture_aggregates_per_model_across_keys_and_hours()
    {
        TodayUsage today = DeepSeekParser.ParseToday(AmountToday, CostToday);

        ModelToday pro = today.ByModel.First(m => m.Model == "deepseek-v4-pro");
        Assert.True(pro.Tokens == 17_500, "two keys and two hours, minus REQUEST");
        Assert.True(Close(pro.Cost, 0.35), "got " + pro.Cost);

        ModelToday flash = today.ByModel.First(m => m.Model == "deepseek-v4-flash");
        Assert.Equal(9_500, flash.Tokens);
        Assert.True(Close(flash.Cost, 0.08));

        // A series with no buckets is a zero row.
        ModelToday chat = today.ByModel.First(m => m.Model == "deepseek-chat");
        Assert.Equal(0, chat.Tokens);
        Assert.Equal(0.0, chat.Cost);
    }

    [Fact]
    public void Today_is_folded_into_the_month_payload_and_the_month_half_is_untouched()
    {
        UsageInfo month = DeepSeekParser.ParseUsage(AmountOk, CostOk);
        TodayUsage today = DeepSeekParser.ParseToday(AmountToday, CostToday);
        UsageInfo merged = DeepSeekParser.ApplyToday(month, today);

        ModelUsage pro = Model(merged, "deepseek-v4-pro");
        Assert.Equal(17_500, pro.TodayTokens);
        Assert.True(Close(pro.TodayCost, 0.35));
        Assert.True(pro.MonthTokens == 1_330_000, "the month half is untouched");
        Assert.True(merged.TodayTokens == 27_000, "the summary is the sum of the rows");
        Assert.True(Close(merged.TodayCost, 0.43));
        Assert.True(merged.ByModel.Count == 3, "the range endpoint's zero row is carried, not drawn");
        Assert.DoesNotContain(merged.VisibleModels(), m => m.Model == "deepseek-chat");
        Assert.Equal([.. merged.VisibleModels().Select(m => m.Model)], ["deepseek-v4-pro", "deepseek-v4-flash"]);

        // Immutability: the original month payload is unchanged.
        Assert.Equal(0, month.TodayTokens);
        Assert.Equal(0.0, month.TodayCost);
        Assert.Equal(2, month.ByModel.Count); // the zero chat row is not in the month view
        Assert.Equal(3, merged.ByModel.Count);
    }

    [Fact]
    public void A_model_used_only_today_still_gets_a_row()
    {
        const string emptyMonth = """{"code":0,"data":{"biz_data":{}}}""";
        UsageInfo month = DeepSeekParser.ParseUsage(emptyMonth, emptyMonth);
        TodayUsage today = DeepSeekParser.ParseToday(AmountToday, CostToday);
        UsageInfo merged = DeepSeekParser.ApplyToday(month, today);

        ModelUsage pro = Model(merged, "deepseek-v4-pro");
        Assert.Equal(0, pro.MonthTokens);
        Assert.Equal(17_500, pro.TodayTokens);
        Assert.True(pro.DisplayName == "V4 Pro", "the derived name is applied");
        Assert.Equal(0, pro.MonthRequests);
        Assert.Null(pro.CacheHitRate);
        Assert.Equal(27_000, merged.TodayTokens);
        Assert.True(Close(merged.TodayCost, 0.43));
    }

    [Fact]
    public void A_month_document_is_not_a_today_document_and_the_range_halves_are_guarded_per_document()
    {
        const string envelope = """{"code":40003,"msg":"Authorization Failed","data":null}""";
        Assert.False(DeepSeekParser.TryParseToday(AmountOk, CostOk, out _));
        Assert.False(DeepSeekParser.TryParseToday(AmountToday, CostOk, out _));
        Assert.False(DeepSeekParser.TryParseToday(envelope, envelope, out _));
        Assert.False(DeepSeekParser.TryParseToday(AmountToday, AmountToday, out _));
        Assert.False(DeepSeekParser.TryParseToday(CostToday, CostToday, out _));
        Assert.False(DeepSeekParser.TryParseToday(CostToday, AmountToday, out _));
        Assert.False(DeepSeekParser.TryParseToday(CostToday, CostToday, out _));
        Assert.False(DeepSeekParser.TryParseToday("not json", CostToday, out _));
    }

    [Fact]
    public void A_zero_day_is_an_empty_today_not_an_error()
    {
        const string amount = """{"code":0,"data":{"biz_data":{"series":[]}}}""";
        const string cost = """{"code":0,"data":{"biz_data":{"data":[{"series":[]}]}}}""";
        TodayUsage today = DeepSeekParser.ParseToday(amount, cost);
        Assert.Empty(today.ByModel);

        const string emptyData = """{"code":0,"data":{"biz_data":{"data":[]}}}""";
        Assert.True(DeepSeekParser.TryParseToday(amount, emptyData, out TodayUsage? viaEmptyData));
        Assert.Empty(viaEmptyData!.ByModel);
    }

    [Fact]
    public void An_idle_day_may_list_empty_model_rows_but_a_renamed_buckets_key_is_drift()
    {
        const string amountIdle = """{"code":0,"data":{"biz_data":{"series":[{"model":"deepseek-v4-pro","buckets":[]},{"model":"deepseek-chat","buckets":[]}]}}}""";
        const string costIdle = """{"code":0,"data":{"biz_data":{"data":[{"series":[{"model":"deepseek-v4-pro","buckets":[]}]}]}}}""";
        Assert.True(DeepSeekParser.TryParseToday(amountIdle, costIdle, out TodayUsage? idle));
        Assert.NotNull(idle);
        Assert.All(idle!.ByModel, m => Assert.Equal(0, m.Tokens));
        Assert.All(idle.ByModel, m => Assert.Equal(0.0, m.Cost));

        const string amountWithContent = """{"code":0,"data":{"biz_data":{"series":[{"model":"a","buckets":[{"usage":{"INPUT":1}}]}]}}}""";
        const string costWithContent = """{"code":0,"data":{"biz_data":{"data":[{"series":[{"model":"a","buckets":[{"cost":"0.1"}]}]}]}}}""";
        Assert.True(DeepSeekParser.TryParseToday(amountWithContent, costWithContent, out _));
        Assert.False(DeepSeekParser.TryParseToday(costWithContent, amountWithContent, out _), "the two documents speak different bucket keys");
        Assert.False(DeepSeekParser.TryParseToday(amountWithContent, amountWithContent, out _));
        Assert.False(DeepSeekParser.TryParseToday(costWithContent, costWithContent, out _));

        const string renamed = """{"code":0,"data":{"biz_data":{"series":[{"model":"a","bucket":[]}]}}}""";
        const string missing = """{"code":0,"data":{"biz_data":{"series":[{"model":"a"}]}}}""";
        Assert.False(DeepSeekParser.TryParseToday(renamed, costIdle, out _));
        Assert.False(DeepSeekParser.TryParseToday(missing, costIdle, out _));
    }

    // ---- drift detector (PLAN §6.4 layer 4) ----

    [Fact]
    public void An_all_zero_usage_is_flagged_only_when_the_raw_body_still_carries_values()
    {
        UsageInfo parsed = DeepSeekParser.ParseUsage(AmountOk, CostOk);
        Assert.False(DeepSeekParser.UsageLooksUnparsed(AmountOk, CostOk, parsed), "a parsed month must not be flagged");

        UsageInfo zero = new();
        Assert.True(DeepSeekParser.UsageLooksUnparsed(AmountOk, CostOk, zero), "zero totals beside real values are the drift signal");

        const string placeholders = """
        {"data":{"biz_data":{"total":[{"model":"m","usage":[
            {"type":"PROMPT_CACHE_HIT_TOKEN","amount":"0"},
            {"type":"RESPONSE_TOKEN","amount":"0"}]}]}}}
        """;
        Assert.False(DeepSeekParser.UsageLooksUnparsed(placeholders, placeholders, zero), "an all-zero placeholder month is legitimate");

        const string requestsOnly = """
        {"data":{"biz_data":{"total":[{"model":"m","usage":[
            {"type":"REQUEST","amount":"12"}]}]}}}
        """;
        Assert.False(DeepSeekParser.UsageLooksUnparsed(requestsOnly, requestsOnly, zero), "REQUEST counts requests, not usage");

        // A renamed carrier still counts: the detector must not hide the drift it exists for.
        const string renamed = """
        {"data":{"biz_data":{"total":[{"model":"m","items":[
            {"type":"RESPONSE_TOKEN","amount":"1000"}]}]}}}
        """;
        Assert.True(DeepSeekParser.UsageLooksUnparsed(renamed, renamed, zero), "a renamed usage array must still expose the values");

        // A working today half must not silence a broken month.
        var todayOnly = new UsageInfo { TodayTokens = 1 };
        Assert.True(DeepSeekParser.UsageLooksUnparsed(AmountOk, CostOk, todayOnly));

        // days[] is deliberately never aggregated, so a positive row there is not evidence of a broken month.
        const string zeroTotalWithDays = """
        {"data":{"biz_data":{"total":[
            {"model":"m","usage":[{"type":"RESPONSE_TOKEN","amount":"0"}]}],
            "days":[{"date":"2000-01-01","data":[{"model":"m","usage":[
            {"type":"RESPONSE_TOKEN","amount":"999"}]}]}]}}}
        """;
        Assert.False(DeepSeekParser.UsageLooksUnparsed(zeroTotalWithDays, zeroTotalWithDays, zero));
    }

    [Fact]
    public void A_non_zero_month_is_never_flagged_and_bad_json_is_not_evidence()
    {
        var nonZero = new UsageInfo { MonthTokens = 1 };
        Assert.False(DeepSeekParser.UsageLooksUnparsed(AmountOk, CostOk, nonZero));
        var nonZeroCost = new UsageInfo { MonthCost = 0.01 };
        Assert.False(DeepSeekParser.UsageLooksUnparsed(AmountOk, CostOk, nonZeroCost));
        var zero = new UsageInfo();
        Assert.False(DeepSeekParser.UsageLooksUnparsed("not json", "also not", zero));
        Assert.False(DeepSeekParser.UsageLooksUnparsed("{}", "{}", zero));
    }

    // ---- money / token numeric rules ----

    [Fact]
    public void Money_aggregates_are_snapped_to_the_console_quantum()
    {
        const string cost = """
        {"data": {"biz_data": {"total": [
            { "model": "deepseek-chat", "usage": [
                { "type": "RESPONSE_TOKEN", "amount": "24.27987071" },
                { "type": "RESPONSE_TOKEN", "amount": "0.00000001" }
            ] }
        ] } }}
        """;
        UsageInfo u = DeepSeekParser.ParseUsage(cost, cost);
        Assert.Equal(24.27987072, u.ByModel[0].MonthCost);
        Assert.True(u.ByModel[0].MonthCost == u.MonthCost, "the total must equal the sum of the cards");
        // The same document was fed to the amount slot too: its two amounts count
        // as tokens there (24 + 0), which does not disturb the cost assertions.
        Assert.Equal(24, u.MonthTokens);
    }

    [Fact]
    public void Token_counts_round_ties_to_even_and_negatives_are_clamped()
    {
        const string amount = """
        {"data":{"biz_data":{"total":[{"model":"m","usage":[
            {"type":"RESPONSE_TOKEN","amount":"2.5"},
            {"type":"RESPONSE_TOKEN","amount":"3.5"}
        ]}]}}}
        """;
        const string emptyCost = """{"data":{"biz_data":{"total":[]}}}""";
        UsageInfo ties = DeepSeekParser.ParseUsage(amount, emptyCost);
        Assert.True(ties.MonthTokens == 6, "2.5 -> 2, 3.5 -> 4");

        const string negative = """
        {"code":0,"data":{"biz_data":{"total":[{"model":"m","usage":[{"type":"PROMPT_TOKEN","amount":"-1.5"}]}]}}}
        """;
        UsageInfo neg = DeepSeekParser.ParseUsage(negative, negative);
        Assert.Equal(0, neg.MonthTokens);
        Assert.Equal(0.0, neg.MonthCost);
    }

    [Fact]
    public void Negative_today_amounts_are_clamped_to_zero()
    {
        const string amount = """{"code":0,"data":{"biz_data":{"series":[{"model":"m","buckets":[{"usage":{"PROMPT_TOKEN":-5}}]}]}}}""";
        const string cost = """{"code":0,"data":{"biz_data":{"data":[{"series":[{"model":"m","buckets":[{"time":1,"cost":-2.5}]}]}]}}}""";
        TodayUsage today = DeepSeekParser.ParseToday(amount, cost);
        ModelToday row = today.ByModel.First(m => m.Model == "m");
        Assert.Equal(0, row.Tokens);
        Assert.Equal(0.0, row.Cost);
    }

    [Fact]
    public void Request_counts_requests_never_tokens_or_money()
    {
        const string amount = """
        {"data":{"biz_data":{"total":[{"model":"m","usage":[
            {"type":"RESPONSE_TOKEN","amount":"1000"},{"type":"REQUEST","amount":"12"}]}]}}}
        """;
        const string cost = """
        {"data":{"biz_data":{"total":[{"model":"m","usage":[
            {"type":"RESPONSE_TOKEN","amount":"1.00"},{"type":"REQUEST","amount":"99.00"}]}]}}}
        """;
        UsageInfo u = DeepSeekParser.ParseUsage(amount, cost);
        ModelUsage m = u.ByModel.Single();
        Assert.Equal(1_000, m.MonthTokens);
        Assert.Equal(12, m.MonthRequests);
        Assert.Equal(1.00, m.MonthCost);
    }

    [Fact]
    public void Unknown_token_types_count_as_tokens_and_cost_and_unknown_models_are_kept()
    {
        const string amount = """
        {"data":{"biz_data":{"total":[
            {"model":"deepseek-v9-ultra","usage":[
                {"type":"NEW_TOKEN_KIND","amount":"1000"},
                {"type":"REQUEST","amount":"3"}]}
        ]}}}
        """;
        const string cost = """
        {"data":{"biz_data":{"total":[
            {"model":"deepseek-v9-ultra","usage":[{"type":"NEW_COST_KIND","amount":"1.25"}]},
            {"model":"vendor-model-x","usage":[{"type":"RESPONSE_TOKEN","amount":"2.0"}]}
        ]}}}
        """;
        UsageInfo u = DeepSeekParser.ParseUsage(amount, cost);
        Assert.Equal(2, u.ByModel.Count);
        ModelUsage ultra = Model(u, "deepseek-v9-ultra");
        Assert.Equal(1_000, ultra.MonthTokens);
        Assert.Equal(3, ultra.MonthRequests);
        Assert.Equal(1.25, ultra.MonthCost);
        Assert.Equal("V9 Ultra", ultra.DisplayName);
        Assert.Null(ultra.CacheHitRate);

        ModelUsage vendor = Model(u, "vendor-model-x");
        Assert.Equal(0, vendor.MonthTokens);
        Assert.Equal(2.0, vendor.MonthCost);
        Assert.Equal("vendor-model-x", vendor.DisplayName);
        Assert.Equal(3.25, u.MonthCost);
    }

    [Fact]
    public void Unknown_or_missing_model_ids_become_unknown_rows_instead_of_being_dropped()
    {
        const string amount = """
        {"data":{"biz_data":{"total":[
            {"usage":[{"type":"RESPONSE_TOKEN","amount":"5"}]},
            {"model":"","usage":[{"type":"RESPONSE_TOKEN","amount":"7"}]}
        ]}}}
        """;
        UsageInfo u = DeepSeekParser.ParseUsage(amount, """{"data":{"biz_data":{}}}""");
        Assert.Equal(2, u.ByModel.Count);
        Assert.Equal("unknown", u.ByModel[0].Model);
        Assert.Equal(5, u.ByModel[0].MonthTokens);
        Assert.Equal("unknown", u.ByModel[0].DisplayName);
        Assert.Equal("", u.ByModel[1].Model);
        Assert.Equal(7, u.ByModel[1].MonthTokens);
    }

    [Fact]
    public void Hostile_amounts_cannot_produce_non_finite_numbers()
    {
        const string payload = """
        {"data":{"biz_data":{"total":[
            {"model":"deepseek-chat","usage":[{"type":"RESPONSE_TOKEN","amount":"NaN"}]}
        ]}}}
        """;
        UsageInfo u = DeepSeekParser.ParseUsage(payload, payload);
        Assert.Equal(0, u.MonthTokens);
        Assert.True(double.IsFinite(u.MonthCost));

        const string inf = """
        {"data":{"biz_data":{"total":[
            {"model":"deepseek-chat","usage":[{"type":"RESPONSE_TOKEN","amount":"1e999"}]}
        ]}}}
        """;
        UsageInfo u2 = DeepSeekParser.ParseUsage(inf, inf);
        Assert.Equal(0, u2.MonthTokens);
        Assert.True(double.IsFinite(u2.MonthCost));
    }

    [Fact]
    public void Saturated_counters_cannot_wrap_the_hit_rate_into_no_data()
    {
        const string payload = """
        {"data":{"biz_data":{"total":[
            {"model":"a","usage":[{"type":"PROMPT_CACHE_HIT_TOKEN","amount":"1e19"}]},
            {"model":"b","usage":[{"type":"PROMPT_CACHE_MISS_TOKEN","amount":"1e19"}]}
        ]}}}
        """;
        const string emptyCost = """{"data":{"biz_data":{"total":[]}}}""";
        UsageInfo u = DeepSeekParser.ParseUsage(payload, emptyCost);
        Assert.NotNull(u.CacheHitRate);
        double rate = u.CacheHitRate!.Value;
        Assert.True(double.IsFinite(rate));
        Assert.InRange(rate, 0.0, 100.0);
    }

    [Fact]
    public void Cost_and_amount_containers_are_tolerated_in_either_shape()
    {
        // cost's biz_data degrades to an object (amount shape): still two models, no panic.
        UsageInfo u = DeepSeekParser.ParseUsage(AmountOk, AmountOk);
        Assert.Equal(2, u.ByModel.Count);
    }

    // ---- display names ----

    [Fact]
    public void Base_display_names_follow_static_table_derivation_and_raw_id()
    {
        Assert.Equal("V4 Pro", DeepSeekParser.BaseDisplayName("deepseek-v4-pro"));
        Assert.Equal("V4 Flash", DeepSeekParser.BaseDisplayName("deepseek-v4-flash"));
        Assert.Equal("Chat", DeepSeekParser.BaseDisplayName("deepseek-chat"));
        Assert.Equal("Reasoner", DeepSeekParser.BaseDisplayName("deepseek-reasoner"));
        Assert.Equal("Flash", DeepSeekParser.BaseDisplayName("deepseek-flash"));
        Assert.Equal("Chat", DeepSeekParser.BaseDisplayName("deepseek-chat-20250324"));
        Assert.Equal("V3.2", DeepSeekParser.BaseDisplayName("deepseek-v3.2-2025-03-24"));
        Assert.Equal("V4 Pro", DeepSeekParser.BaseDisplayName("deepseek-v4-pro-0"));
        Assert.Equal("deepseek-", DeepSeekParser.BaseDisplayName("deepseek-"));
        Assert.Equal("some-other-model", DeepSeekParser.BaseDisplayName("some-other-model"));
        Assert.Equal("deepseek-chat & deepseek-reasoner", DeepSeekParser.BaseDisplayName("deepseek-chat & deepseek-reasoner"));
        Assert.Equal("V9 Ultra", DeepSeekParser.BaseDisplayName("deepseek-v9-ultra"));
    }

    // ---- visible models ----

    [Fact]
    public void Visible_models_drop_zero_rows_sort_by_cost_and_cap_at_four()
    {
        UsageInfo u = new()
        {
            ByModel =
            [
                new ModelUsage { Model = "m1", MonthCost = 1.0, MonthTokens = 1 },
                new ModelUsage { Model = "m2", MonthCost = 0.0 },
                new ModelUsage { Model = "m3", MonthCost = 4.0, MonthTokens = 1 },
                new ModelUsage { Model = "m4", MonthCost = 2.0, MonthTokens = 1 },
                new ModelUsage { Model = "m5", MonthCost = 3.0, MonthTokens = 1 },
                new ModelUsage { Model = "m6", MonthCost = 5.0, MonthTokens = 1 },
            ],
        };
        Assert.Equal(["m6", "m3", "m5", "m4"], [.. u.VisibleModels().Select(m => m.Model)]);
    }

    [Fact]
    public void Visible_models_keep_today_only_and_requests_only_rows_and_are_stable_on_ties()
    {
        UsageInfo u = new()
        {
            ByModel =
            [
                new ModelUsage { Model = "today-only", TodayTokens = 5 },
                new ModelUsage { Model = "requests-only", MonthRequests = 2 },
                new ModelUsage { Model = "b", MonthCost = 0.5, MonthTokens = 1 },
                new ModelUsage { Model = "a", MonthCost = 0.5, MonthTokens = 1 },
            ],
        };
        Assert.Equal(["b", "a", "today-only", "requests-only"], [.. u.VisibleModels().Select(m => m.Model)]);
    }
}
