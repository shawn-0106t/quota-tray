using System.Text.Json;

namespace QuotaTray.Avalonia.Core;

/// <summary>
/// Raw DeepSeek payload parsers, ported from
/// <c>src-tauri/src/deepseek/parse.rs</c> (PLAN §5.2). They cover the provider
/// documents the backend consumes:
/// <list type="bullet">
/// <item><c>GET /user/balance</c> — <see cref="TryParseBalance"/>;</item>
/// <item><c>/usage/{amount,cost}?month=&amp;year=</c> — <see cref="TryParseUsage"/>
/// (month totals; <c>days[]</c> is deliberately never read — it is UTC-bucketed);</item>
/// <item><c>/usage/by_api_key/{amount,cost}</c> range pair — <see cref="TryParseToday"/>
/// then <see cref="ApplyToday"/>;</item>
/// <item>the all-zero month drift detector — <see cref="UsageLooksUnparsed"/>.</item>
/// </list>
/// The probe layer's stdout is already a serialized <see cref="DeepseekResult"/>;
/// use <see cref="ProbeJson.TryParseDeepSeek"/> for that.
///
/// Model ids are data: unknown ids are kept, unknown token types count as
/// tokens (and their cost counts as money), and the only fixed model names are
/// the offline display-name bootstrap ported verbatim from parse.rs.
/// </summary>
public static class DeepSeekParser
{
    // ---- balance ------------------------------------------------------------

    /// <summary>
    /// Parse <c>GET /user/balance</c>. A 200 that is not a balance payload (an
    /// error envelope, a gateway page, <c>{}</c>) is rejected: it must not parse
    /// as "¥0.00, unavailable". Missing is_available/balance_infos both -> fail.
    /// </summary>
    public static bool TryParseBalance(string json, out BalanceInfo? balance)
    {
        balance = null;
        if (!TryParseDocument(json, out JsonDocument? document)) return false;
        using (document)
        {
            JsonElement root = document!.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            bool hasAvailable = JsonRead.TryProp(root, "is_available", out JsonElement availableElement);
            bool hasInfos = JsonRead.TryProp(root, "balance_infos", out JsonElement infosElement);
            if (!hasAvailable && !hasInfos) return false;

            BalanceInfo info = new();
            if (hasAvailable && availableElement.ValueKind == JsonValueKind.True)
            {
                info = info with { IsAvailable = true };
            }

            if (hasInfos && infosElement.ValueKind == JsonValueKind.Array && infosElement.GetArrayLength() > 0)
            {
                JsonElement first = infosElement[0];
                if (first.ValueKind == JsonValueKind.Object)
                {
                    if (JsonRead.TryProp(first, "currency", out JsonElement currencyElement)
                        && currencyElement.ValueKind == JsonValueKind.String)
                    {
                        info = info with { Currency = currencyElement.GetString() ?? "CNY" };
                    }

                    info = info with
                    {
                        Total = JsonRead.NumberOrZero(first, "total_balance"),
                        Granted = JsonRead.NumberOrZero(first, "granted_balance"),
                        ToppedUp = JsonRead.NumberOrZero(first, "topped_up_balance"),
                    };
                }
            }

            balance = info;
            return true;
        }
    }

    /// <summary>Throwing form for callers that treat a non-payload as a hard error.</summary>
    public static BalanceInfo ParseBalance(string json) =>
        TryParseBalance(json, out BalanceInfo? balance) && balance is not null
            ? balance
            : throw new FormatException("not a balance payload");

    // ---- monthly usage ------------------------------------------------------

    /// <summary>
    /// Parse the month <c>amount</c>/<c>cost</c> pair. Both documents must carry
    /// the <c>data.biz_data</c> envelope (object or array) and must not be a
    /// range ("today") document. Tokens come from amount <c>total[]</c>, money
    /// from cost <c>total[]</c> (REQUEST never counts as tokens or money).
    /// </summary>
    public static bool TryParseUsage(string amountJson, string costJson, out UsageInfo? usage)
    {
        usage = null;
        if (!TryParseDocument(amountJson, out JsonDocument? amountDoc)) return false;
        using (amountDoc)
        {
            if (!TryParseDocument(costJson, out JsonDocument? costDoc)) return false;
            using (costDoc)
            {
                JsonElement amountRoot = amountDoc!.RootElement;
                JsonElement costRoot = costDoc!.RootElement;
                if (!HasMonthUsageShape(amountRoot) || !HasMonthUsageShape(costRoot)) return false;
                usage = ParseUsageCore(amountRoot, costRoot);
                return true;
            }
        }
    }

    /// <summary>Throwing form; the message never contains payload data.</summary>
    public static UsageInfo ParseUsage(string amountJson, string costJson) =>
        TryParseUsage(amountJson, costJson, out UsageInfo? usage) && usage is not null
            ? usage
            : throw new FormatException("not a usage payload");

    /// <summary>
    /// PLAN §6.4 layer 4: an all-zero month is suspicious when the raw month
    /// bodies still carry model rows with positive non-REQUEST numbers. The
    /// detector ignores the row keys (so a renamed usage/amount carrier is still
    /// visible) and skips <c>days[]</c>. A non-zero month is never suspect; the
    /// numbers themselves are never changed by this flag.
    /// </summary>
    public static bool UsageLooksUnparsed(string amountJson, string costJson, UsageInfo usage)
    {
        if (usage.MonthTokens != 0 || usage.MonthCost != 0.0) return false;
        return CarriesValues(amountJson) || CarriesValues(costJson);
    }

    // ---- "today" range pair -------------------------------------------------

    /// <summary>
    /// Parse the <c>/usage/by_api_key/{amount,cost}</c> range pair for one local
    /// day. The amount document must speak <c>usage</c> buckets at
    /// <c>biz_data.series[]</c>; the cost document must speak <c>cost</c> buckets
    /// at <c>biz_data.data[0].series[]</c>. Each model's rows (all API keys, all
    /// hours) are summed; REQUEST is not a token count. Empty series / bucket-less
    /// rows are a legitimate zero day.
    /// </summary>
    public static bool TryParseToday(string amountJson, string costJson, out TodayUsage? today)
    {
        today = null;
        if (!TryParseDocument(amountJson, out JsonDocument? amountDoc)) return false;
        using (amountDoc)
        {
            if (!TryParseDocument(costJson, out JsonDocument? costDoc)) return false;
            using (costDoc)
            {
                JsonElement amountRoot = amountDoc!.RootElement;
                JsonElement costRoot = costDoc!.RootElement;
                if (!HasAmountRangeShape(amountRoot) || !HasCostRangeShape(costRoot)) return false;
                today = ParseTodayCore(amountRoot, costRoot);
                return true;
            }
        }
    }

    /// <summary>Throwing form; the message never contains payload data.</summary>
    public static TodayUsage ParseToday(string amountJson, string costJson) =>
        TryParseToday(amountJson, costJson, out TodayUsage? today) && today is not null
            ? today
            : throw new FormatException("not a today payload");

    /// <summary>
    /// Fold the range pair's per-model totals into the month payload. A model
    /// the month <c>total[]</c> never mentioned still gets a row (it was used
    /// today). The today totals are the sum of the snapped per-model rows; the
    /// month fields are untouched. Returns a new <see cref="UsageInfo"/>.
    /// </summary>
    public static UsageInfo ApplyToday(UsageInfo usage, TodayUsage today)
    {
        List<ModelUsage> rows = [.. usage.ByModel];
        foreach (ModelToday row in today.ByModel)
        {
            int at = rows.FindIndex(m => m.Model == row.Model);
            if (at >= 0)
            {
                rows[at] = rows[at] with { TodayTokens = row.Tokens, TodayCost = row.Cost };
            }
            else
            {
                rows.Add(new ModelUsage
                {
                    Model = row.Model,
                    DisplayName = BaseDisplayName(row.Model),
                    TodayTokens = row.Tokens,
                    TodayCost = row.Cost,
                });
            }
        }

        long tokens = 0;
        long costUnits = 0;
        foreach (ModelUsage m in rows)
        {
            tokens = JsonRead.SatAdd(tokens, m.TodayTokens);
            costUnits = JsonRead.SatAdd(costUnits, MoneyUnits(m.TodayCost));
        }

        return usage with
        {
            ByModel = rows,
            TodayTokens = tokens,
            TodayCost = (double)costUnits / 1e8,
        };
    }

    // ---- display names ------------------------------------------------------

    /// <summary>
    /// Offline display name from parse.rs: static table -> rule-derived (strip
    /// the <c>deepseek-</c> prefix, drop <c>-0</c> / date suffixes, title-case
    /// the dash-separated parts) -> raw id. Aggregates with whitespace and
    /// foreign ids pass through untouched. The official /models name (already
    /// applied by the backend and carried as <c>displayName</c> in probe output)
    /// always outranks this.
    /// </summary>
    public static string BaseDisplayName(string model)
    {
        string? known = model switch
        {
            "deepseek-v4-pro" => "V4 Pro",
            "deepseek-v4-flash" => "V4 Flash",
            "deepseek-chat" => "Chat",
            "deepseek-reasoner" => "Reasoner",
            _ => null,
        };
        if (known is not null) return known;

        // A console aggregate row ("A & B") is already a display string.
        if (model.Any(char.IsWhiteSpace)) return model;

        const string prefix = "deepseek-";
        if (!model.StartsWith(prefix, StringComparison.Ordinal)) return model;
        string derived = DeriveDisplayName(model[prefix.Length..]);
        return derived.Length == 0 ? model : derived;
    }

    // ---- usage core ---------------------------------------------------------

    private static UsageInfo ParseUsageCore(JsonElement amountRoot, JsonElement costRoot)
    {
        JsonElement? amountBiz = TryBiz(amountRoot, out JsonElement ab) ? ab : null;
        JsonElement? costBiz = TryBiz(costRoot, out JsonElement cb) ? cb : null;

        ModelMap models = new();
        long hitAll = 0;
        long missAll = 0;

        // Month tokens: total[] aggregated per model. hit/miss feed the hit rate.
        foreach ((string model, List<(string Type, double Amount)> entries) in ModelEntries(amountBiz, "total"))
        {
            long hit = 0;
            long miss = 0;
            foreach ((string tokenType, double amount) in entries)
            {
                long n = Tokens(amount);
                int at = models.Ensure(model);
                ModelUsage m = models.Items[at];
                switch (tokenType)
                {
                    case "REQUEST":
                        m = m with { MonthRequests = JsonRead.SatAdd(m.MonthRequests, n) };
                        break;
                    case "PROMPT_CACHE_HIT_TOKEN":
                        m = m with { MonthTokens = JsonRead.SatAdd(m.MonthTokens, n) };
                        hit = JsonRead.SatAdd(hit, n);
                        break;
                    case "PROMPT_CACHE_MISS_TOKEN":
                        m = m with { MonthTokens = JsonRead.SatAdd(m.MonthTokens, n) };
                        miss = JsonRead.SatAdd(miss, n);
                        break;
                    default:
                        // RESPONSE_TOKEN / PROMPT_TOKEN / anything new: count as tokens.
                        m = m with { MonthTokens = JsonRead.SatAdd(m.MonthTokens, n) };
                        break;
                }

                models.Items[at] = m;
            }

            // A model with an empty usage[] is still reported, with no hit rate.
            int mi = models.Ensure(model);
            long calls = JsonRead.SatAdd(hit, miss);
            models.Items[mi] = models.Items[mi] with
            {
                CacheHitRate = calls > 0 ? (double)hit * 100.0 / (double)calls : null,
            };
            hitAll = JsonRead.SatAdd(hitAll, hit);
            missAll = JsonRead.SatAdd(missAll, miss);
        }

        // Money (yuan, fraction preserved). Cost responses may carry REQUEST;
        // including it would inflate the month total by the request count.
        foreach ((string model, List<(string Type, double Amount)> entries) in ModelEntries(costBiz, "total"))
        {
            foreach ((string tokenType, double amount) in entries)
            {
                if (tokenType == "REQUEST") continue;
                int at = models.Ensure(model);
                ModelUsage m = models.Items[at];
                m = m with { MonthCost = m.MonthCost + JsonRead.MaxIgnoreNaN(amount, 0.0) };
                models.Items[at] = m;
            }
        }

        // Snap every model aggregate to the console's 1e-8-yuan quantum before
        // summing, so the total equals the sum of the models the console reported.
        for (int i = 0; i < models.Items.Count; i++)
        {
            models.Items[i] = models.Items[i] with { MonthCost = SnapMoney(models.Items[i].MonthCost) };
        }

        long monthTokens = 0;
        long monthRequests = 0;
        long monthCostUnits = 0;
        foreach (ModelUsage m in models.Items)
        {
            monthTokens = JsonRead.SatAdd(monthTokens, m.MonthTokens);
            monthRequests = JsonRead.SatAdd(monthRequests, m.MonthRequests);
            monthCostUnits = JsonRead.SatAdd(monthCostUnits, MoneyUnits(m.MonthCost));
        }

        long callsAll = JsonRead.SatAdd(hitAll, missAll);
        return new UsageInfo
        {
            MonthTokens = monthTokens,
            MonthRequests = monthRequests,
            MonthCost = (double)monthCostUnits / 1e8,
            CacheHitRate = callsAll > 0 ? (double)hitAll * 100.0 / (double)callsAll : null,
            TodayTokens = 0,
            TodayCost = 0.0,
            UsageSuspect = false,
            ByModel = models.Items,
        };
    }

    private static TodayUsage ParseTodayCore(JsonElement amountRoot, JsonElement costRoot)
    {
        DayModelMap models = new();

        if (TryRangeSeries(amountRoot, out List<JsonElement> amountSeries))
        {
            foreach (JsonElement series in amountSeries)
            {
                string model = ModelOf(series);
                int at = models.Ensure(model);
                if (!JsonRead.TryProp(series, "buckets", out JsonElement buckets)
                    || buckets.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (JsonElement bucket in buckets.EnumerateArray())
                {
                    if (!JsonRead.TryProp(bucket, "usage", out JsonElement usage)
                        || usage.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    foreach (JsonProperty property in usage.EnumerateObject())
                    {
                        if (property.Name == "REQUEST") continue;
                        long n = Tokens(AmountOrZero(property.Value));
                        DayModel row = models.Items[at];
                        row.Tokens = JsonRead.SatAdd(row.Tokens, n);
                        models.Items[at] = row;
                    }
                }
            }
        }

        if (TryRangeSeries(costRoot, out List<JsonElement> costSeries))
        {
            foreach (JsonElement series in costSeries)
            {
                string model = ModelOf(series);
                int at = models.Ensure(model);
                if (!JsonRead.TryProp(series, "buckets", out JsonElement buckets)
                    || buckets.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (JsonElement bucket in buckets.EnumerateArray())
                {
                    double cost = 0.0;
                    if (JsonRead.TryProp(bucket, "cost", out JsonElement costElement))
                    {
                        cost = AmountOrZero(costElement);
                    }

                    DayModel row = models.Items[at];
                    row.Cost += JsonRead.MaxIgnoreNaN(cost, 0.0);
                    models.Items[at] = row;
                }
            }
        }

        List<ModelToday> rows = [];
        foreach (DayModel row in models.Items)
        {
            rows.Add(new ModelToday { Model = row.Model, Tokens = row.Tokens, Cost = SnapMoney(row.Cost) });
        }

        return new TodayUsage { ByModel = rows };
    }

    // ---- drift detector -----------------------------------------------------

    private static bool CarriesValues(string text)
    {
        if (!TryParseDocument(text, out JsonDocument? document)) return false;
        using (document)
        {
            JsonElement root = document!.RootElement;
            if (!JsonRead.TryProp(root, "data", out JsonElement data) || data.ValueKind != JsonValueKind.Object) return false;
            if (!JsonRead.TryProp(data, "biz_data", out JsonElement biz)) return false;
            return ModelRowHasValue(biz);
        }
    }

    private static bool ModelRowHasValue(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (JsonElement item in value.EnumerateArray())
                {
                    if (ModelRowHasValue(item)) return true;
                }

                return false;
            case JsonValueKind.Object:
                if (value.TryGetProperty("model", out _))
                {
                    foreach (JsonProperty property in value.EnumerateObject())
                    {
                        if (property.Name != "model" && PositiveNonRequest(property.Value)) return true;
                    }
                }

                foreach (JsonProperty property in value.EnumerateObject())
                {
                    if (property.Name == "days") continue;
                    if (ModelRowHasValue(property.Value)) return true;
                }

                return false;
            default:
                return false;
        }
    }

    private static bool PositiveNonRequest(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                return value.TryGetDouble(out double number) && number > 0.0;
            case JsonValueKind.String:
                return JsonRead.TryParseRustF64(value.GetString() ?? string.Empty, out double parsed) && parsed > 0.0;
            case JsonValueKind.Array:
                foreach (JsonElement item in value.EnumerateArray())
                {
                    if (PositiveNonRequest(item)) return true;
                }

                return false;
            case JsonValueKind.Object:
                if (JsonRead.TryProp(value, "type", out JsonElement type)
                    && type.ValueKind == JsonValueKind.String
                    && type.GetString() == "REQUEST")
                {
                    return false;
                }

                foreach (JsonProperty property in value.EnumerateObject())
                {
                    if (PositiveNonRequest(property.Value)) return true;
                }

                return false;
            default:
                return false;
        }
    }

    // ---- shape guards -------------------------------------------------------

    private static bool TryParseDocument(string? json, out JsonDocument? document)
    {
        document = null;
        if (json is null) return false;
        try
        {
            document = JsonDocument.Parse(json);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>data.biz_data: object for amount, one-element array for cost; both shapes tolerated.</summary>
    private static bool TryBiz(JsonElement root, out JsonElement biz)
    {
        biz = default;
        if (!JsonRead.TryProp(root, "data", out JsonElement data) || data.ValueKind != JsonValueKind.Object) return false;
        if (!JsonRead.TryProp(data, "biz_data", out JsonElement bizData)) return false;
        switch (bizData.ValueKind)
        {
            case JsonValueKind.Object:
                biz = bizData;
                return true;
            case JsonValueKind.Array:
                if (bizData.GetArrayLength() == 0) return false;
                biz = bizData[0];
                return true;
            default:
                return false;
        }
    }

    private static bool HasUsageShape(JsonElement root) =>
        JsonRead.TryProp(root, "data", out JsonElement data)
        && data.ValueKind == JsonValueKind.Object
        && JsonRead.TryProp(data, "biz_data", out JsonElement bizData)
        && bizData.ValueKind is JsonValueKind.Object or JsonValueKind.Array;

    private static bool HasMonthUsageShape(JsonElement root) =>
        HasUsageShape(root) && !HasAmountRangeShape(root) && !HasCostRangeShape(root);

    private static bool HasAmountRangeShape(JsonElement root) =>
        RangeShape(root, bucket => JsonRead.TryProp(bucket, "usage", out JsonElement usage)
                                   && usage.ValueKind == JsonValueKind.Object);

    private static bool HasCostRangeShape(JsonElement root) =>
        RangeShape(root, bucket => JsonRead.TryProp(bucket, "cost", out _));

    private static bool RangeShape(JsonElement root, Func<JsonElement, bool> bucketMatches)
    {
        if (!TryRangeSeries(root, out List<JsonElement> series)) return false;
        if (series.Count == 0) return true;

        bool anyBucketsKey = false;
        bool anyBucket = false;
        foreach (JsonElement item in series)
        {
            if (!JsonRead.TryProp(item, "buckets", out JsonElement buckets)
                || buckets.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            anyBucketsKey = true;
            foreach (JsonElement bucket in buckets.EnumerateArray())
            {
                anyBucket = true;
                if (bucketMatches(bucket)) return true;
            }
        }

        return anyBucketsKey && !anyBucket;
    }

    private static bool TryRangeSeries(JsonElement root, out List<JsonElement> series)
    {
        series = [];
        if (!TryBiz(root, out JsonElement biz)) return false;
        if (JsonRead.TryProp(biz, "series", out JsonElement top) && top.ValueKind == JsonValueKind.Array)
        {
            series = top.EnumerateArray().ToList();
            return true;
        }

        if (!JsonRead.TryProp(biz, "data", out JsonElement data) || data.ValueKind != JsonValueKind.Array) return false;
        if (data.GetArrayLength() == 0) return true;
        if (JsonRead.TryProp(data[0], "series", out JsonElement nested) && nested.ValueKind == JsonValueKind.Array)
        {
            series = nested.EnumerateArray().ToList();
            return true;
        }

        return false;
    }

    // ---- model entries ------------------------------------------------------

    private static IEnumerable<(string Model, List<(string Type, double Amount)> Entries)> ModelEntries(
        JsonElement? biz, string section)
    {
        if (biz is not { } root) yield break;
        if (!JsonRead.TryProp(root, section, out JsonElement list) || list.ValueKind != JsonValueKind.Array) yield break;
        foreach (JsonElement item in list.EnumerateArray())
        {
            yield return (ModelOf(item), EntriesOf(item));
        }
    }

    private static List<(string Type, double Amount)> EntriesOf(JsonElement item)
    {
        List<(string Type, double Amount)> result = [];
        if (!JsonRead.TryProp(item, "usage", out JsonElement usage) || usage.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (JsonElement entry in usage.EnumerateArray())
        {
            string type = string.Empty;
            if (JsonRead.TryProp(entry, "type", out JsonElement typeElement) && typeElement.ValueKind == JsonValueKind.String)
            {
                type = typeElement.GetString() ?? string.Empty;
            }

            double amount = 0.0;
            if (JsonRead.TryProp(entry, "amount", out JsonElement amountElement))
            {
                amount = AmountOrZero(amountElement);
            }

            result.Add((type, amount));
        }

        return result;
    }

    private static string ModelOf(JsonElement item) =>
        JsonRead.TryProp(item, "model", out JsonElement model) && model.ValueKind == JsonValueKind.String
            ? model.GetString() ?? "unknown"
            : "unknown";

    private static double AmountOrZero(JsonElement element) =>
        JsonRead.TryFiniteNumber(element, out double value) ? value : 0.0;

    // ---- numeric rules ------------------------------------------------------

    /// <summary>Token counts: clamp negative to 0, round ties to even (C# default), saturate at i64.</summary>
    private static long Tokens(double amount)
    {
        if (double.IsNaN(amount)) return 0;
        double clamped = JsonRead.MaxIgnoreNaN(amount, 0.0);
        if (double.IsPositiveInfinity(clamped)) return long.MaxValue;
        double rounded = Math.Round(clamped, MidpointRounding.ToEven);
        return rounded >= 9223372036854775808.0 ? long.MaxValue : (long)rounded;
    }

    /// <summary>Snap an f64 yuan aggregate to the console's 1e-8-yuan quantum.</summary>
    private static double SnapMoney(double amount) =>
        !double.IsFinite(amount) ? 0.0 : (double)MoneyUnits(amount) / 1e8;

    private static long MoneyUnits(double amount)
    {
        if (!double.IsFinite(amount) || Math.Abs(amount) >= 9223372036854775808.0 / 1e8) return 0;
        return RustRoundToI64(amount * 1e8);
    }

    /// <summary>Rust f64::round (half away from zero) + saturating cast to i64.</summary>
    private static long RustRoundToI64(double value)
    {
        if (!double.IsFinite(value)) return 0;
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        if (rounded >= 9223372036854775808.0) return long.MaxValue;
        if (rounded <= -9223372036854775808.0) return long.MinValue;
        return (long)rounded;
    }

    // ---- display-name derivation --------------------------------------------

    private static string DeriveDisplayName(string rest)
    {
        string stripped = StripRevisionSuffix(rest);
        List<string> parts = [];
        foreach (string part in stripped.Split('-'))
        {
            if (part.Length != 0) parts.Add(Capitalize(part));
        }

        return string.Join(' ', parts);
    }

    /// <summary>Drop trailing -0 revision markers and date stamps (-20250324, -2025-03-24).</summary>
    private static string StripRevisionSuffix(string text)
    {
        int end = text.Length;
        while (true)
        {
            string current = text[..end];
            int dash = current.LastIndexOf('-');
            if (dash < 0) return current;
            string head = current[..dash];
            string tail = current[(dash + 1)..];
            if (tail == "0" || IsDateStamp(tail))
            {
                end = head.Length;
                continue;
            }

            // The dash-separated date form needs all three groups removed together.
            if (tail.Length == 2 && IsDigits(tail))
            {
                int dash2 = head.LastIndexOf('-');
                if (dash2 >= 0)
                {
                    string head2 = head[..dash2];
                    string month = head[(dash2 + 1)..];
                    if (month.Length == 2 && IsDigits(month))
                    {
                        int dash3 = head2.LastIndexOf('-');
                        if (dash3 >= 0)
                        {
                            string head3 = head2[..dash3];
                            string year = head2[(dash3 + 1)..];
                            if (year.Length == 4 && IsDigits(year))
                            {
                                end = head3.Length;
                                continue;
                            }
                        }
                    }
                }
            }

            return current;
        }
    }

    private static bool IsDateStamp(string text) => text.Length == 8 && IsDigits(text);

    private static bool IsDigits(string text)
    {
        if (text.Length == 0) return false;
        foreach (char c in text)
        {
            if (c < '0' || c > '9') return false;
        }

        return true;
    }

    private static string Capitalize(string part)
    {
        if (part.Length == 0) return string.Empty;
        return char.ToUpperInvariant(part[0]) + part[1..];
    }

    // ---- accumulators -------------------------------------------------------

    private sealed class ModelMap
    {
        public List<ModelUsage> Items { get; } = [];
        private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);

        public int Ensure(string model)
        {
            if (_index.TryGetValue(model, out int at)) return at;
            int next = Items.Count;
            Items.Add(new ModelUsage { Model = model, DisplayName = BaseDisplayName(model) });
            _index[model] = next;
            return next;
        }
    }

    private sealed class DayModel
    {
        public string Model { get; init; } = string.Empty;
        public long Tokens { get; set; }
        public double Cost { get; set; }
    }

    private sealed class DayModelMap
    {
        public List<DayModel> Items { get; } = [];
        private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);

        public int Ensure(string model)
        {
            if (_index.TryGetValue(model, out int at)) return at;
            int next = Items.Count;
            Items.Add(new DayModel { Model = model });
            _index[model] = next;
            return next;
        }
    }
}

/// <summary>One model's local-day totals from the console range endpoint.</summary>
public sealed record ModelToday
{
    public string Model { get; init; } = string.Empty;
    public long Tokens { get; init; }
    public double Cost { get; init; }
}

/// <summary>Per-model "today" totals parsed from the range pair (before <see cref="DeepSeekParser.ApplyToday"/>).</summary>
public sealed record TodayUsage
{
    public IReadOnlyList<ModelToday> ByModel { get; init; } = Array.Empty<ModelToday>();
}
