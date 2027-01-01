using System;
using System.Collections.Generic;

namespace QuotaTray.Avalonia.Models;

/// <summary>
/// Which Kimi quota cards are drawn, in which order, with what fixed labels.
/// Port of <c>quotaLayout()</c> in src/view.ts (PLAN §3.1 / §5.1):
///   - no windows: one neutral <c>--</c> placeholder, no empty labelled cards;
///   - Monthly present: 5-hour left + Monthly right; Weekly beside Monthly is
///     a compact full-width secondary row below;
///   - without Monthly: old Weekly left + 5-hour right order.
/// </summary>
public static class QuotaLayout
{
    private static readonly QuotaWindowKind[] Kinds =
    {
        QuotaWindowKind.FiveHour,
        QuotaWindowKind.Weekly,
        QuotaWindowKind.Monthly,
    };

    public static string Label(QuotaWindowKind kind) => kind switch
    {
        QuotaWindowKind.FiveHour => "5-hour",
        QuotaWindowKind.Weekly => "Weekly",
        QuotaWindowKind.Monthly => "Monthly",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static QuotaLayoutResult Compute(IEnumerable<QuotaWindowKind>? windows)
    {
        var present = new HashSet<QuotaWindowKind>();
        foreach (var kind in windows ?? Array.Empty<QuotaWindowKind>())
        {
            if (Array.IndexOf(Kinds, kind) >= 0)
            {
                present.Add(kind);
            }
        }

        var five = present.Contains(QuotaWindowKind.FiveHour);
        var weekly = present.Contains(QuotaWindowKind.Weekly);
        var monthly = present.Contains(QuotaWindowKind.Monthly);
        if (!five && !weekly && !monthly)
        {
            return new QuotaLayoutResult(Array.Empty<IReadOnlyList<QuotaCardData>>(), Placeholder: true);
        }

        static QuotaCardData Card(QuotaWindowKind kind) => new(kind, Label(kind));

        if (!monthly)
        {
            var row = new List<QuotaCardData>();
            if (weekly)
            {
                row.Add(Card(QuotaWindowKind.Weekly));
            }

            if (five)
            {
                row.Add(Card(QuotaWindowKind.FiveHour));
            }

            return new QuotaLayoutResult(new IReadOnlyList<QuotaCardData>[] { row }, Placeholder: false);
        }

        var top = new List<QuotaCardData>();
        if (five)
        {
            top.Add(Card(QuotaWindowKind.FiveHour));
        }

        top.Add(Card(QuotaWindowKind.Monthly));
        var rows = new List<IReadOnlyList<QuotaCardData>> { top };
        if (weekly)
        {
            rows.Add(new[] { Card(QuotaWindowKind.Weekly) });
        }

        return new QuotaLayoutResult(rows, Placeholder: false);
    }
}
