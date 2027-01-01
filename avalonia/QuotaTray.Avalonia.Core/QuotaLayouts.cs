namespace QuotaTray.Avalonia.Core;

/// <summary>One Kimi readout card: its window kind and fixed label.</summary>
public sealed record QuotaCard(QuotaWindowKind Kind, string Label);

/// <summary>
/// The Kimi quota card layout: one entry per readout row. Rows after the first
/// are compact, full-width secondary cards (only a Weekly on a plan that also
/// reports Monthly). <see cref="Placeholder"/> means "no windows at all": draw
/// one neutral <c>--</c> placeholder instead of cards.
/// </summary>
public sealed record QuotaLayout
{
    public IReadOnlyList<IReadOnlyList<QuotaCard>> Rows { get; init; } =
        Array.Empty<IReadOnlyList<QuotaCard>>();

    public bool Placeholder { get; init; }

    /// <summary>True when a secondary full-width row exists (<c>rows.length &gt; 1</c>).</summary>
    public bool HasSecondaryRow => Rows.Count > 1;
}

/// <summary>
/// Port of <c>quotaLayout()</c> from <c>src/view.ts</c> (PLAN §5.1):
/// <list type="bullet">
/// <item>No windows: <see cref="QuotaLayout.Placeholder"/> is true, no rows.</item>
/// <item>A Monthly plan: 5-hour on the left, Monthly on the right.</item>
/// <item>Without Monthly, the legacy Weekly + 5-hour row keeps its original order.</item>
/// <item>Weekly alongside Monthly is a compact full-width secondary row below the top pair.</item>
/// <item>Missing kinds never reserve an empty column or card.</item>
/// </list>
/// </summary>
public static class QuotaLayouts
{
    public static QuotaLayout Build(IEnumerable<QuotaWindow>? windows)
    {
        HashSet<QuotaWindowKind> present = [];
        if (windows is not null)
        {
            foreach (QuotaWindow window in windows)
            {
                if (window is not null)
                {
                    present.Add(window.Kind);
                }
            }
        }

        bool five = present.Contains(QuotaWindowKind.FiveHour);
        bool weekly = present.Contains(QuotaWindowKind.Weekly);
        bool monthly = present.Contains(QuotaWindowKind.Monthly);
        if (!five && !weekly && !monthly)
        {
            return new QuotaLayout { Rows = Array.Empty<IReadOnlyList<QuotaCard>>(), Placeholder = true };
        }

        static QuotaCard Card(QuotaWindowKind kind) => new(kind, QuotaWindowKinds.CardLabel(kind));

        if (!monthly)
        {
            List<QuotaCard> row = [];
            if (weekly) row.Add(Card(QuotaWindowKind.Weekly));
            if (five) row.Add(Card(QuotaWindowKind.FiveHour));
            return new QuotaLayout { Rows = [row], Placeholder = false };
        }

        List<QuotaCard> top = [];
        if (five) top.Add(Card(QuotaWindowKind.FiveHour));
        top.Add(Card(QuotaWindowKind.Monthly));
        List<IReadOnlyList<QuotaCard>> rows = [top];
        if (weekly) rows.Add([Card(QuotaWindowKind.Weekly)]);
        return new QuotaLayout { Rows = rows, Placeholder = false };
    }
}
