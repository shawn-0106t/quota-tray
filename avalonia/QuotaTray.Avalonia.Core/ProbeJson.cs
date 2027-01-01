using System.Text.Json;

namespace QuotaTray.Avalonia.Core;

/// <summary>
/// Parsers for the JSON that <c>quota-tray.exe --test-fetch</c> and
/// <c>--test-deepseek</c> print on stdout (the serialized
/// <see cref="QuotaResult"/> / <see cref="DeepseekResult"/>).
///
/// Shapes (serde camelCase, verified against <c>quota.rs</c>,
/// <c>deepseek/mod.rs</c> and <c>src/common.ts</c>):
/// <code>
/// --test-fetch:
/// { "windows": [ { "kind": "five_hour", "percent": 31.0, "resetAt": "2026-…+08:00" } ],
///   "extra": { "state": "Ready", "balanceCents": 1000, "monthlyEnabled": true,
///              "monthlyUsedCents": 1200, "monthlyLimitCents": 10000 },
///   "fetchedAt": "2026-…+08:00", "error": null }
///
/// --test-deepseek:
/// { "balance": { "isAvailable": true, "currency": "CNY", "total": 100.0, "granted": 50.0, "toppedUp": 50.0 },
///   "usage": { "monthTokens": 2450000, "monthRequests": 4200, "monthCost": 3.0,
///              "cacheHitRate": 66.67, "todayTokens": 27000, "todayCost": 0.43,
///              "usageSuspect": false,
///              "byModel": [ { "model": "…", "displayName": "…", "monthTokens": 0,
///                             "monthRequests": 0, "monthCost": 0.0, "cacheHitRate": 80.0,
///                             "todayTokens": 0, "todayCost": 0.0 } ] },
///   "balanceError": null, "usageError": null, "fetchedAt": "2026-…+08:00" }
/// </code>
/// A provider-level error is valid JSON and still a valid probe payload (for
/// example <c>error: "no-token"</c> or <c>balanceError: "no-api-key"</c>).
/// Structural problems (not an object, missing/invalid <c>fetchedAt</c>,
/// <c>windows</c> not an array, unknown window kind, wrong field type) fail
/// the parse and are classified as a probe failure.
/// </summary>
public static class ProbeJson
{
    public static bool TryParseQuota(string? json, out QuotaResult? result)
    {
        result = null;
        if (!TryParseDocument(json, out JsonDocument? document)) return false;
        using (document)
        {
            JsonElement root = document!.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            if (!TryReadFetchedAt(root, out DateTimeOffset fetchedAt)) return false;
            if (!JsonRead.TryProp(root, "windows", out JsonElement windowsElement)
                || windowsElement.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            List<QuotaWindow> windows = [];
            foreach (JsonElement item in windowsElement.EnumerateArray())
            {
                if (!TryReadWindow(item, out QuotaWindow? window)) return false;
                windows.Add(window!);
            }

            ExtraInfo? extra = null;
            if (JsonRead.TryProp(root, "extra", out JsonElement extraElement) && extraElement.ValueKind != JsonValueKind.Null)
            {
                if (extraElement.ValueKind != JsonValueKind.Object) return false;
                if (!TryReadExtra(extraElement, out extra)) return false;
            }

            if (!TryReadOptionalString(root, "error", out string? error)) return false;
            result = new QuotaResult { Windows = windows, Extra = extra, FetchedAt = fetchedAt, Error = error };
            return true;
        }
    }

    /// <summary>Throwing form; the message never contains payload data.</summary>
    public static QuotaResult ParseQuota(string json) =>
        TryParseQuota(json, out QuotaResult? result) && result is not null
            ? result
            : throw new FormatException("not a Kimi quota probe payload");

    public static bool TryParseDeepSeek(string? json, out DeepseekResult? result)
    {
        result = null;
        if (!TryParseDocument(json, out JsonDocument? document)) return false;
        using (document)
        {
            JsonElement root = document!.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            if (!TryReadFetchedAt(root, out DateTimeOffset fetchedAt)) return false;

            BalanceInfo? balance = null;
            if (JsonRead.TryProp(root, "balance", out JsonElement balanceElement) && balanceElement.ValueKind != JsonValueKind.Null)
            {
                if (balanceElement.ValueKind != JsonValueKind.Object) return false;
                if (!TryReadBalance(balanceElement, out balance)) return false;
            }

            UsageInfo? usage = null;
            if (JsonRead.TryProp(root, "usage", out JsonElement usageElement) && usageElement.ValueKind != JsonValueKind.Null)
            {
                if (usageElement.ValueKind != JsonValueKind.Object) return false;
                if (!TryReadUsage(usageElement, out usage)) return false;
            }

            if (!TryReadOptionalString(root, "balanceError", out string? balanceError)) return false;
            if (!TryReadOptionalString(root, "usageError", out string? usageError)) return false;

            result = new DeepseekResult
            {
                Balance = balance,
                Usage = usage,
                BalanceError = balanceError,
                UsageError = usageError,
                FetchedAt = fetchedAt,
            };
            return true;
        }
    }

    /// <summary>Throwing form; the message never contains payload data.</summary>
    public static DeepseekResult ParseDeepSeek(string json) =>
        TryParseDeepSeek(json, out DeepseekResult? result) && result is not null
            ? result
            : throw new FormatException("not a DeepSeek probe payload");

    // ---- Kimi quota wire ----------------------------------------------------

    private static bool TryReadWindow(JsonElement item, out QuotaWindow? window)
    {
        window = null;
        if (item.ValueKind != JsonValueKind.Object) return false;
        if (!JsonRead.TryProp(item, "kind", out JsonElement kindElement) || kindElement.ValueKind != JsonValueKind.String) return false;
        if (!QuotaWindowKinds.TryParseWireName(kindElement.GetString(), out QuotaWindowKind kind)) return false;
        if (!JsonRead.TryProp(item, "percent", out JsonElement percentElement)
            || percentElement.ValueKind != JsonValueKind.Number
            || !percentElement.TryGetDouble(out double percent)
            || !double.IsFinite(percent))
        {
            return false;
        }

        DateTimeOffset? resetAt = null;
        if (JsonRead.TryProp(item, "resetAt", out JsonElement resetElement)
            && resetElement.ValueKind == JsonValueKind.String
            && IsoTime.TryParse(resetElement.GetString(), out DateTimeOffset parsed))
        {
            resetAt = parsed;
        }

        window = new QuotaWindow { Kind = kind, Percent = percent, ResetAt = resetAt };
        return true;
    }

    private static bool TryReadExtra(JsonElement obj, out ExtraInfo? extra)
    {
        extra = null;
        ExtraState state = ExtraState.NotActivated;
        if (JsonRead.TryProp(obj, "state", out JsonElement stateElement))
        {
            if (stateElement.ValueKind == JsonValueKind.String)
            {
                state = stateElement.GetString() switch
                {
                    "Ready" => ExtraState.Ready,
                    "NoData" => ExtraState.NoData,
                    _ => ExtraState.NotActivated,
                };
            }
            else if (stateElement.ValueKind != JsonValueKind.Null)
            {
                return false;
            }
        }

        if (!TryReadOptionalLong(obj, "balanceCents", out long? balanceCents)) return false;
        bool monthlyEnabled = false;
        if (JsonRead.TryProp(obj, "monthlyEnabled", out JsonElement monthlyElement))
        {
            if (monthlyElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                monthlyEnabled = monthlyElement.GetBoolean();
            }
            else if (monthlyElement.ValueKind != JsonValueKind.Null)
            {
                return false;
            }
        }

        if (!TryReadOptionalLong(obj, "monthlyUsedCents", out long? monthlyUsedCents)) return false;
        if (!TryReadOptionalLong(obj, "monthlyLimitCents", out long? monthlyLimitCents)) return false;

        extra = new ExtraInfo
        {
            State = state,
            BalanceCents = balanceCents,
            MonthlyEnabled = monthlyEnabled,
            MonthlyUsedCents = monthlyUsedCents,
            MonthlyLimitCents = monthlyLimitCents,
        };
        return true;
    }

    // ---- DeepSeek wire ------------------------------------------------------

    private static bool TryReadBalance(JsonElement obj, out BalanceInfo? balance)
    {
        balance = null;
        if (!TryReadOptionalBool(obj, "isAvailable", out bool? isAvailable)) return false;
        if (!TryReadOptionalString(obj, "currency", out string? currency)) return false;
        if (!TryReadOptionalDouble(obj, "total", out double? total)) return false;
        if (!TryReadOptionalDouble(obj, "granted", out double? granted)) return false;
        if (!TryReadOptionalDouble(obj, "toppedUp", out double? toppedUp)) return false;

        balance = new BalanceInfo
        {
            IsAvailable = isAvailable ?? false,
            Currency = currency ?? "CNY",
            Total = total ?? 0.0,
            Granted = granted ?? 0.0,
            ToppedUp = toppedUp ?? 0.0,
        };
        return true;
    }

    private static bool TryReadUsage(JsonElement obj, out UsageInfo? usage)
    {
        usage = null;
        if (!TryReadOptionalLong(obj, "monthTokens", out long? monthTokens)) return false;
        if (!TryReadOptionalLong(obj, "monthRequests", out long? monthRequests)) return false;
        if (!TryReadOptionalDouble(obj, "monthCost", out double? monthCost)) return false;
        if (!TryReadOptionalDouble(obj, "cacheHitRate", out double? cacheHitRate)) return false;
        if (!TryReadOptionalLong(obj, "todayTokens", out long? todayTokens)) return false;
        if (!TryReadOptionalDouble(obj, "todayCost", out double? todayCost)) return false;
        if (!TryReadOptionalBool(obj, "usageSuspect", out bool? usageSuspect)) return false;

        List<ModelUsage> models = [];
        if (JsonRead.TryProp(obj, "byModel", out JsonElement modelsElement) && modelsElement.ValueKind != JsonValueKind.Null)
        {
            if (modelsElement.ValueKind != JsonValueKind.Array) return false;
            foreach (JsonElement item in modelsElement.EnumerateArray())
            {
                if (!TryReadModel(item, out ModelUsage? model)) return false;
                models.Add(model!);
            }
        }

        usage = new UsageInfo
        {
            MonthTokens = monthTokens ?? 0,
            MonthRequests = monthRequests ?? 0,
            MonthCost = monthCost ?? 0.0,
            CacheHitRate = cacheHitRate,
            TodayTokens = todayTokens ?? 0,
            TodayCost = todayCost ?? 0.0,
            UsageSuspect = usageSuspect ?? false,
            ByModel = models,
        };
        return true;
    }

    private static bool TryReadModel(JsonElement item, out ModelUsage? model)
    {
        model = null;
        if (item.ValueKind != JsonValueKind.Object) return false;
        if (!TryReadOptionalString(item, "model", out string? id)) return false;
        if (!TryReadOptionalString(item, "displayName", out string? displayName)) return false;
        if (!TryReadOptionalLong(item, "monthTokens", out long? monthTokens)) return false;
        if (!TryReadOptionalLong(item, "monthRequests", out long? monthRequests)) return false;
        if (!TryReadOptionalDouble(item, "monthCost", out double? monthCost)) return false;
        if (!TryReadOptionalDouble(item, "cacheHitRate", out double? cacheHitRate)) return false;
        if (!TryReadOptionalLong(item, "todayTokens", out long? todayTokens)) return false;
        if (!TryReadOptionalDouble(item, "todayCost", out double? todayCost)) return false;

        model = new ModelUsage
        {
            Model = id ?? string.Empty,
            DisplayName = displayName ?? string.Empty,
            MonthTokens = monthTokens ?? 0,
            MonthRequests = monthRequests ?? 0,
            MonthCost = monthCost ?? 0.0,
            CacheHitRate = cacheHitRate,
            TodayTokens = todayTokens ?? 0,
            TodayCost = todayCost ?? 0.0,
        };
        return true;
    }

    // ---- field readers ------------------------------------------------------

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

    private static bool TryReadFetchedAt(JsonElement root, out DateTimeOffset fetchedAt)
    {
        fetchedAt = default;
        return JsonRead.TryProp(root, "fetchedAt", out JsonElement fetchedElement)
               && fetchedElement.ValueKind == JsonValueKind.String
               && IsoTime.TryParse(fetchedElement.GetString(), out fetchedAt);
    }

    private static bool TryReadOptionalString(JsonElement obj, string name, out string? value)
    {
        value = null;
        if (!JsonRead.TryProp(obj, name, out JsonElement element) || element.ValueKind == JsonValueKind.Null) return true;
        if (element.ValueKind != JsonValueKind.String) return false;
        value = element.GetString();
        return true;
    }

    private static bool TryReadOptionalBool(JsonElement obj, string name, out bool? value)
    {
        value = null;
        if (!JsonRead.TryProp(obj, name, out JsonElement element) || element.ValueKind == JsonValueKind.Null) return true;
        if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
        value = element.GetBoolean();
        return true;
    }

    private static bool TryReadOptionalLong(JsonElement obj, string name, out long? value)
    {
        value = null;
        if (!JsonRead.TryProp(obj, name, out JsonElement element) || element.ValueKind == JsonValueKind.Null) return true;
        if (element.ValueKind != JsonValueKind.Number) return false;
        if (element.TryGetInt64(out long integral))
        {
            value = integral;
            return true;
        }

        if (element.TryGetDouble(out double floating) && JsonRead.TryRoundToI64(floating, out long rounded))
        {
            value = rounded;
            return true;
        }

        return false;
    }

    private static bool TryReadOptionalDouble(JsonElement obj, string name, out double? value)
    {
        value = null;
        if (!JsonRead.TryProp(obj, name, out JsonElement element) || element.ValueKind == JsonValueKind.Null) return true;
        if (element.ValueKind != JsonValueKind.Number) return false;
        if (!element.TryGetDouble(out double number) || !double.IsFinite(number)) return false;
        value = number;
        return true;
    }
}
