using System.Text.Json;

namespace QuotaTray.Avalonia.Core;

/// <summary>
/// Raw Kimi <c>/coding/v1/usages</c> response parser, ported from
/// <c>src-tauri/src/quota.rs</c> (<c>quota_from_root</c> and friends, PLAN §5.1).
/// This is the payload -> <see cref="QuotaResult"/> half; the probe layer uses
/// <see cref="ProbeJson.TryParseQuota"/> for the already-serialized result.
///
/// Managed mode wins whenever <c>usages.limit_5h</c> or
/// <c>usages.limit_month_total</c> is present: Weekly / Monthly come only from
/// <c>usages.limit_7d</c> / <c>usages.limit_month_total</c>, <c>limit_month_code</c>
/// is never a card, and a present supported <c>used_ratio</c> outside 0..=1
/// (or unreadable) fails the whole parse as <c>parse-error</c>.
/// </summary>
public static class KimiQuotaParser
{
    /// <summary>
    /// Parse a raw response body. Invalid JSON becomes a <c>JsonException</c>
    /// failure (the fetch layer's classification); valid JSON whose shape is
    /// not recognised becomes a <c>parse-error</c> failure. Neither throws.
    /// </summary>
    public static QuotaResult Parse(string json, DateTimeOffset? fetchedAt = null)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return QuotaResult.Failure(ErrorCodes.JsonException, fetchedAt);
        }

        using (document)
        {
            return Parse(document.RootElement, fetchedAt);
        }
    }

    /// <summary>Parse an already-parsed JSON root (must stay alive for the call).</summary>
    public static QuotaResult Parse(JsonElement root, DateTimeOffset? fetchedAt = null)
    {
        DateTimeOffset now = fetchedAt ?? DateTimeOffset.Now;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return QuotaResult.Failure(ErrorCodes.ParseError, now);
        }

        List<QuotaWindow> windows;
        if (TryManagedUsages(root, out JsonElement usages))
        {
            if (!TryManagedWindows(usages, root, out windows))
            {
                return QuotaResult.Failure(ErrorCodes.ParseError, now);
            }
        }
        else
        {
            if (!LegacyPayloadIsRecognised(root))
            {
                return QuotaResult.Failure(ErrorCodes.ParseError, now);
            }

            // A present `usages.limit_7d` is a supported window even in legacy
            // mode: a malformed ratio fails the whole parse instead of falling
            // back to the integer `usage` counts.
            if (JsonRead.TryProp(root, "usages", out JsonElement legacyUsages)
                && JsonRead.TryProp(legacyUsages, "limit_7d", out JsonElement legacyWeekly)
                && !TryRatioWindow(legacyWeekly, QuotaWindowKind.Weekly, out _))
            {
                return QuotaResult.Failure(ErrorCodes.ParseError, now);
            }

            windows = [];
            QuotaWindow? five = ParseFiveHour(root);
            if (five is not null) windows.Add(five);
            QuotaWindow? week = ParseWeek(root);
            if (week is not null) windows.Add(week);
        }

        return new QuotaResult
        {
            Windows = windows,
            Extra = ParseExtraFromRoot(root),
            FetchedAt = now,
            Error = null,
        };
    }

    // ---- managed mode -------------------------------------------------------

    private static bool TryManagedUsages(JsonElement root, out JsonElement usages)
    {
        usages = default;
        if (!JsonRead.TryProp(root, "usages", out JsonElement candidate) || candidate.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (candidate.TryGetProperty("limit_5h", out _) || candidate.TryGetProperty("limit_month_total", out _))
        {
            usages = candidate;
            return true;
        }

        return false;
    }

    /// <summary>
    /// A present window must be complete: an object with a readable finite
    /// `used_ratio` in 0..=1. A missing or unparseable `reset_time` only drops
    /// the countdown. Canonical order five_hour -> weekly -> monthly.
    /// </summary>
    private static bool TryRatioWindow(JsonElement raw, QuotaWindowKind kind, out QuotaWindow window)
    {
        window = null!;
        if (raw.ValueKind != JsonValueKind.Object) return false;
        if (!JsonRead.TryProp(raw, "used_ratio", out JsonElement ratioElement)) return false;
        if (!JsonRead.TryFiniteNumber(ratioElement, out double ratio)) return false;
        if (ratio < 0.0 || ratio > 1.0) return false;
        double percent = ratio * 100.0;
        if (!double.IsFinite(percent)) return false;

        DateTimeOffset? resetAt = null;
        if (JsonRead.TryProp(raw, "reset_time", out JsonElement resetElement)
            && resetElement.ValueKind == JsonValueKind.String
            && IsoTime.TryParse(resetElement.GetString(), out DateTimeOffset parsed))
        {
            resetAt = parsed;
        }

        window = new QuotaWindow { Kind = kind, Percent = percent, ResetAt = resetAt };
        return true;
    }

    private static bool TryManagedWindows(JsonElement usages, JsonElement root, out List<QuotaWindow> windows)
    {
        windows = [];
        if (usages.TryGetProperty("limit_5h", out JsonElement fiveRaw))
        {
            if (!TryRatioWindow(fiveRaw, QuotaWindowKind.FiveHour, out QuotaWindow five)) return false;
            windows.Add(five);
        }
        else if (TryDescribedFiveHour(root) is { } borrowed)
        {
            // Only a missing limit_5h may borrow the legacy descriptor; the
            // positional limits[0] guess is reserved for legacy mode.
            windows.Add(borrowed);
        }

        if (usages.TryGetProperty("limit_7d", out JsonElement weeklyRaw))
        {
            if (!TryRatioWindow(weeklyRaw, QuotaWindowKind.Weekly, out QuotaWindow weekly)) return false;
            windows.Add(weekly);
        }

        if (usages.TryGetProperty("limit_month_total", out JsonElement monthlyRaw))
        {
            if (!TryRatioWindow(monthlyRaw, QuotaWindowKind.Monthly, out QuotaWindow monthly)) return false;
            windows.Add(monthly);
        }

        return true;
    }

    // ---- legacy mode --------------------------------------------------------

    /// <summary>
    /// Recognition guard for the legacy shape (no managed keys): presence with
    /// usable content, not parse success. An empty `limits` array is a
    /// legitimate new account; an object nothing can read is a failed fetch.
    /// </summary>
    private static bool LegacyPayloadIsRecognised(JsonElement root)
    {
        if (JsonRead.TryProp(root, "limits", out JsonElement limits) && HasLimitsContent(limits)) return true;
        if (JsonRead.TryProp(root, "usage", out JsonElement usage) && HasReadableNumbers(usage)) return true;
        if (JsonRead.TryProp(root, "usages", out JsonElement usages)
            && JsonRead.TryProp(usages, "limit_7d", out JsonElement weekly)
            && JsonRead.TryProp(weekly, "used_ratio", out JsonElement ratio)
            && JsonRead.TryFiniteNumber(ratio, out _))
        {
            return true;
        }

        if (JsonRead.TryProp(root, "booster_wallet", out JsonElement liveWallet) && WalletIsUsable(liveWallet)) return true;
        if (JsonRead.TryProp(root, "boosterWallet", out JsonElement camelWallet) && WalletIsUsable(camelWallet)) return true;
        return false;
    }

    /// <summary>Legacy 5-hour window: named descriptor first, else limits[0] only when nothing names its window.</summary>
    private static QuotaWindow? ParseFiveHour(JsonElement root)
    {
        if (!JsonRead.TryProp(root, "limits", out JsonElement limits) || limits.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (JsonElement entry in limits.EnumerateArray())
        {
            if (IsFiveHourWindow(entry))
            {
                // A named hit wins even when its detail is unusable: falling
                // back to limits[0] would draw the weekly window under the
                // five-hour heading.
                return FiveHourDetail(entry);
            }
        }

        foreach (JsonElement entry in limits.EnumerateArray())
        {
            if (HasWindowDescriptor(entry))
            {
                // Descriptors exist but none names a 5-hour window: the array
                // was redefined, so guessing limits[0] would be wrong.
                return null;
            }
        }

        if (limits.GetArrayLength() == 0) return null;
        return FiveHourDetail(limits[0]);
    }

    /// <summary>Managed-mode fallback only: first described 5-hour entry with a readable detail.</summary>
    private static QuotaWindow? TryDescribedFiveHour(JsonElement root)
    {
        if (!JsonRead.TryProp(root, "limits", out JsonElement limits) || limits.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (JsonElement entry in limits.EnumerateArray())
        {
            if (IsFiveHourWindow(entry) && FiveHourDetail(entry) is { } window)
            {
                return window;
            }
        }

        return null;
    }

    private static QuotaWindow? FiveHourDetail(JsonElement entry)
    {
        if (!JsonRead.TryProp(entry, "detail", out JsonElement detail) || !HasPercentageInputs(detail))
        {
            return null;
        }

        return ParseSegment(detail, QuotaWindowKind.FiveHour);
    }

    private static bool HasWindowDescriptor(JsonElement entry) =>
        JsonRead.TryProp(entry, "window", out JsonElement window) && JsonRead.GetI64(window, "duration") is not null;

    /// <summary>
    /// duration 300 minutes (the proto also allows seconds, so 18000), with
    /// either enum spelling; a missing timeUnit keeps the historical
    /// "duration is minutes" reading. Any other/unknown unit never matches.
    /// </summary>
    private static bool IsFiveHourWindow(JsonElement entry)
    {
        if (!JsonRead.TryProp(entry, "window", out JsonElement window)) return false;
        long? duration = JsonRead.GetI64(window, "duration");
        if (duration is null) return false;

        bool hasUnit = JsonRead.TryProp(window, "timeUnit", out JsonElement unitElement);
        string? unit = hasUnit && unitElement.ValueKind == JsonValueKind.String ? unitElement.GetString() : null;

        if (duration == 300)
        {
            if (!hasUnit) return true;
            return unit is "UNIT_MINUTE" or "TIME_UNIT_MINUTE";
        }

        if (duration == 18_000)
        {
            return hasUnit && unit is "UNIT_SECOND" or "TIME_UNIT_SECOND";
        }

        return false;
    }

    /// <summary>Legacy Weekly window: usages.limit_7d ratio first, then usage counts.</summary>
    private static QuotaWindow? ParseWeek(JsonElement root)
    {
        double? ratioPercent = null;
        if (JsonRead.TryProp(root, "usages", out JsonElement usages)
            && JsonRead.TryProp(usages, "limit_7d", out JsonElement weekly)
            && JsonRead.TryProp(weekly, "used_ratio", out JsonElement ratioElement)
            && JsonRead.TryNumber(ratioElement, out double ratio)
            && double.IsFinite(ratio))
        {
            double percent = ratio * 100.0;
            if (double.IsFinite(percent))
            {
                ratioPercent = percent;
            }
        }

        bool hasUsage = JsonRead.TryProp(root, "usage", out JsonElement usage) && usage.ValueKind == JsonValueKind.Object;
        if (hasUsage && ratioPercent is { } percentWithUsage)
        {
            return ParseSegment(usage, QuotaWindowKind.Weekly) with { Percent = percentWithUsage };
        }

        if (hasUsage && HasPercentageInputs(usage))
        {
            return ParseSegment(usage, QuotaWindowKind.Weekly);
        }

        if (hasUsage)
        {
            return null;
        }

        if (ratioPercent is { } percentOnly)
        {
            return new QuotaWindow { Kind = QuotaWindowKind.Weekly, Percent = percentOnly, ResetAt = null };
        }

        return null;
    }

    // ---- shared numeric guards ---------------------------------------------

    /// <summary>At least one readable finite number among used/limit/remaining, and no non-finite present value.</summary>
    private static bool HasReadableNumbers(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) return false;
        bool any = false;
        foreach (string key in new[] { "used", "limit", "remaining" })
        {
            if (!value.TryGetProperty(key, out JsonElement field)) continue;
            if (JsonRead.TryNumber(field, out double number))
            {
                if (!double.IsFinite(number)) return false;
                any = true;
            }
        }

        return any;
    }

    /// <summary>A readable `limit` plus a readable `used` or `remaining`, and no non-finite present value.</summary>
    private static bool HasPercentageInputs(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) return false;
        bool limit = false;
        bool part = false;
        foreach (string key in new[] { "used", "limit", "remaining" })
        {
            if (!value.TryGetProperty(key, out JsonElement field)) continue;
            if (JsonRead.TryNumber(field, out double number))
            {
                if (!double.IsFinite(number)) return false;
                if (key == "limit") limit = true;
                else part = true;
            }
        }

        return limit && part;
    }

    private static bool HasLimitsContent(JsonElement limits)
    {
        if (limits.ValueKind != JsonValueKind.Array) return false;
        bool any = false;
        foreach (JsonElement entry in limits.EnumerateArray())
        {
            any = true;
            if (LimitsEntryIsUsable(entry)) return true;
        }

        return !any;
    }

    private static bool LimitsEntryIsUsable(JsonElement entry)
    {
        bool usableDetail = JsonRead.TryProp(entry, "detail", out JsonElement detail) && HasPercentageInputs(detail);
        bool usableWindow = JsonRead.TryProp(entry, "window", out JsonElement window)
                            && JsonRead.GetI64(window, "duration") is not null;
        return usableDetail || usableWindow;
    }

    private static bool WalletIsUsable(JsonElement wallet)
    {
        if (wallet.ValueKind != JsonValueKind.Object) return false;
        if (wallet.TryGetProperty("isEnabled", out _) || wallet.TryGetProperty("status", out _)) return true;
        return JsonRead.TryProp(wallet, "balance", out JsonElement balance)
               && JsonRead.TryProp(balance, "amountLeft", out JsonElement amountLeft)
               && JsonRead.TryI64(amountLeft, out _);
    }

    // ---- segments and Extra Usage ------------------------------------------

    /// <summary>
    /// Legacy detail/usage -> percent. `used` wins when it carries a number;
    /// otherwise `limit - remaining` (clamped at 0). A non-positive limit is
    /// treated as 1 (division guard); any non-finite intermediate collapses to
    /// 0 % so a non-finite double never reaches the wire.
    /// </summary>
    private static QuotaWindow ParseSegment(JsonElement value, QuotaWindowKind kind)
    {
        double limit = JsonRead.NumberOrZero(value, "limit");
        double remaining = JsonRead.NumberOrZero(value, "remaining");

        double used;
        if (JsonRead.TryProp(value, "used", out JsonElement usedElement) && JsonRead.TryNumber(usedElement, out double usedNumber))
        {
            used = JsonRead.MaxIgnoreNaN(usedNumber, 0.0);
        }
        else
        {
            used = JsonRead.MaxIgnoreNaN(JsonRead.MaxIgnoreNaN(limit - remaining, 0.0), 0.0);
        }

        if (limit <= 0.0)
        {
            limit = 1.0;
        }

        DateTimeOffset? resetAt = null;
        if (JsonRead.TryProp(value, "resetTime", out JsonElement resetElement)
            && resetElement.ValueKind == JsonValueKind.String
            && IsoTime.TryParse(resetElement.GetString(), out DateTimeOffset parsed))
        {
            resetAt = parsed;
        }

        double percent = used / limit * 100.0;
        if (!double.IsFinite(percent))
        {
            percent = 0.0;
        }

        return new QuotaWindow { Kind = kind, Percent = percent, ResetAt = resetAt };
    }

    private static ExtraInfo ParseExtraFromRoot(JsonElement root)
    {
        bool live = JsonRead.TryProp(root, "booster_wallet", out JsonElement liveWallet);
        if (live)
        {
            // Presence of the live key wins even when its value is null/garbage:
            // it never falls back to the camelCase key.
            return ParseExtra(liveWallet, liveShape: true);
        }

        if (JsonRead.TryProp(root, "boosterWallet", out JsonElement camelWallet))
        {
            return ParseExtra(camelWallet, liveShape: false);
        }

        return new ExtraInfo();
    }

    private static ExtraInfo ParseExtra(JsonElement wallet, bool liveShape)
    {
        ExtraInfo info = new();
        if (wallet.ValueKind != JsonValueKind.Object) return info;

        // Fail-closed gates: documented `isEnabled: false` (absent key on the
        // live wallet), live `status` must be STATUS_ACTIVE, and a live wallet
        // with neither gate is an estimate too. The camelCase shape carries no
        // gate by design, so "no gate at all" stays activated there.
        if (wallet.TryGetProperty("isEnabled", out JsonElement enabled))
        {
            if (enabled.ValueKind != JsonValueKind.True) return info;
        }
        else if (wallet.TryGetProperty("status", out JsonElement status))
        {
            if (status.ValueKind != JsonValueKind.String
                || !string.Equals(status.GetString(), "STATUS_ACTIVE", StringComparison.OrdinalIgnoreCase))
            {
                return info;
            }
        }
        else if (liveShape)
        {
            return info;
        }

        long? amountLeft = null;
        if (JsonRead.TryProp(wallet, "balance", out JsonElement balance) && balance.ValueKind == JsonValueKind.Object
            && JsonRead.TryProp(balance, "amountLeft", out JsonElement amountElement)
            && JsonRead.TryI64(amountElement, out long raw))
        {
            amountLeft = raw;
        }

        if (amountLeft is { } rawAmount)
        {
            // 1e-8 yuan -> cents via (raw + 500000) / 1000000, rounded.
            info = info with
            {
                State = ExtraState.Ready,
                BalanceCents = JsonRead.SatAdd(rawAmount, 500_000) / 1_000_000,
            };
        }
        else
        {
            info = info with { State = ExtraState.NoData };
        }

        if (wallet.TryGetProperty("monthlyChargeLimitEnabled", out JsonElement monthlyEnabled)
            && monthlyEnabled.ValueKind == JsonValueKind.True)
        {
            info = info with
            {
                MonthlyEnabled = true,
                MonthlyUsedCents = ParseCents(wallet, "monthlyUsed"),
                MonthlyLimitCents = ParseCents(wallet, "monthlyChargeLimit"),
            };
        }

        return info;
    }

    private static long? ParseCents(JsonElement wallet, string name)
    {
        if (!JsonRead.TryProp(wallet, name, out JsonElement money) || money.ValueKind != JsonValueKind.Object) return null;
        return JsonRead.GetI64(money, "priceInCents");
    }
}
