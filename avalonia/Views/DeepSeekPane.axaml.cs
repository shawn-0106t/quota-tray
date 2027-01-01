using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using QuotaTray.Avalonia.Controls;
using QuotaTray.Avalonia.Models;

namespace QuotaTray.Avalonia.Views;

public partial class DeepSeekPane : UserControl
{
    public DeepSeekPane()
    {
        InitializeComponent();
    }

    /// <summary>Draws one DeepSeek sample state. Balance and usage are independent blocks.</summary>
    public void Render(DeepSeekPanelData data)
    {
        BalanceStatus.Text = data.BalanceStatus;
        Toggle(BalanceStatus, "bad", data.BalanceStatusIsBad);

        BalanceTotal.Text = data.BalanceTotal;
        Toggle(BalanceTotal, "danger", data.BalanceIsDanger);

        BalanceDetail.Text = data.BalanceDetail ?? string.Empty;
        BalanceDetail.IsVisible = data.BalanceDetail is not null;

        ModelList.Children.Clear();
        var hasModels = data.Models is { Count: > 0 };
        ModelsBlock.IsVisible = hasModels;
        if (hasModels)
        {
            var models = data.Models!;
            for (var i = 0; i < models.Count; i++)
            {
                ModelList.Children.Add(BuildModelRow(models[i], isLast: i == models.Count - 1));
            }
        }

        HintBlock.IsVisible = data.HintText is not null;
        HintText.Text = data.HintText ?? string.Empty;
        Toggle(HintText, "bad", data.HintIsBad);

        var hasSummary = data.SummaryLeft is not null && data.SummaryRight is not null;
        TotalRow.IsVisible = hasSummary;
        SummaryLeft.Text = data.SummaryLeft ?? string.Empty;
        SummaryRight.Text = data.SummaryRight ?? string.Empty;
    }

    /// <summary>
    /// One model row (PLAN §3.4): name + right-aligned month cost, 3px token
    /// share bar, then `tokens · cache` left and `today` right.
    /// </summary>
    private static Control BuildModelRow(DeepSeekModelData model, bool isLast)
    {
        var content = new StackPanel { Margin = new Thickness(0, 9, 0, 9) };

        var main = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 10,
        };
        var name = new TextBlock
        {
            Text = model.Name,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        name.Classes.Add("mname");
        var cost = new TextBlock
        {
            Text = model.MonthCost,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        cost.Classes.Add("mcost");
        main.Children.Add(name);
        Grid.SetColumn(cost, 1);
        main.Children.Add(cost);
        content.Children.Add(main);

        // Share is token share against the largest model, not cost share (PLAN §3.4).
        var bar = new MeterBar { Height = 3, Margin = new Thickness(0, 8, 0, 0), Value = model.SharePercent };
        bar.Classes.Add("meter");
        content.Children.Add(bar);

        var meta = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 10,
            Margin = new Thickness(0, 7, 0, 0),
        };
        var metaLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        var tokens = new TextBlock { Text = model.TokensAndSep };
        tokens.Classes.Add("meta");
        var hit = new TextBlock { Text = model.HitRateText };
        hit.Classes.Add("meta");
        if (model.HitRateIsLow)
        {
            hit.Classes.Add("hit-bad");
        }

        metaLeft.Children.Add(tokens);
        metaLeft.Children.Add(hit);
        var today = new TextBlock { Text = model.TodayText, VerticalAlignment = VerticalAlignment.Bottom };
        today.Classes.Add("meta");
        meta.Children.Add(metaLeft);
        Grid.SetColumn(today, 1);
        meta.Children.Add(today);
        content.Children.Add(meta);

        if (isLast)
        {
            return content;
        }

        var rowBorder = new Border
        {
            Child = content,
            BorderThickness = new Thickness(0, 0, 0, 1),
        };
        rowBorder.Classes.Add("row-sep");
        return rowBorder;
    }

    private static void Toggle(StyledElement element, string name, bool on)
    {
        if (on)
        {
            if (!element.Classes.Contains(name))
            {
                element.Classes.Add(name);
            }
        }
        else
        {
            element.Classes.Remove(name);
        }
    }
}
