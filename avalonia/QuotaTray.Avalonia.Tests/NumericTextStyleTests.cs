using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace QuotaTray.Avalonia.Tests;

/// <summary>
/// S12-NUM / S12-FIX2 regression guards for the numeric text styles and their
/// usage points (Themes/Styles.axaml, Views/KimiPane.axaml(.cs),
/// Views/DeepSeekPane.axaml).
///
/// Background: Avalonia/Skia clips glyph ink at a TextBlock's layout box bottom.
/// At 30px Segoe UI, the natural line box is 39.944 DIP and the baseline sits
/// ~32.37 DIP below the box top, so the CSS line-height 1.05 (31.5 DIP) box
/// slices ~0.9 DIP off the digits' bottoms. The fix keeps a 40 DIP ink box for
/// the 30px readouts and cancels the extra 8.5 DIP with a negative bottom margin
/// so their row still occupies 31.5 DIP (heights/baselines unchanged).
///
/// Those layout side effects must NOT live in the shared `.num` style: the
/// compact 16/600 Weekly value (KimiPane.BuildSecondaryCard) also uses `.num`
/// and overrides only FontSize + LineHeight (19.2); an inherited negative
/// margin shrank its box and made it collide with the bar (review H-1). So:
///   * `.num` is typography only (no Margin, no LineHeight);
///   * `.num-big` is the opt-in 30px readout box (LineHeight 40 + bottom -8.5);
///   * every 30px usage point opts into `.num-big`;
///   * `.num-placeholder` keeps a 40 DIP ink box and leaves the margin to
///     KimiPane.BuildQuota (which owns the field's 10/11 padding).
/// </summary>
public class NumericTextStyleTests
{
    private const double NumFontSize = 30;
    private const double CssNumLineHeight = 31.5;
    private const double NaturalLineHeightAt30 = 39.94;
    private static readonly XNamespace Ns = "https://github.com/avaloniaui";
    private static readonly XNamespace XNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XDocument Styles() => TestWorkspace.LoadXaml("Themes/Styles.axaml");

    private static XElement Style(string selector) =>
        Styles().Root!.Elements(Ns + "Style").Single(e => (string?)e.Attribute("Selector") == selector);

    private static Dictionary<string, string> Setters(string selector) =>
        Style(selector).Elements(Ns + "Setter").ToDictionary(
            e => (string)e.Attribute("Property")!,
            e => (string)e.Attribute("Value")!);

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    private static double[] Margin4(string margin) => margin.Split(',').Select(Number).ToArray();

    [Fact]
    public void Num_style_is_typography_only_without_margin_or_line_height_side_effects()
    {
        var setters = Setters("TextBlock.num");

        // Font size/weight/letter-spacing/colour only. A Margin or LineHeight
        // here would leak into the compact 16px secondary value (H-1).
        Assert.Equal(
            new[] { "FontSize", "FontWeight", "Foreground", "LetterSpacing" },
            setters.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        Assert.Equal("30", setters["FontSize"]);
        Assert.Equal("SemiBold", setters["FontWeight"]);

        // No style that targets plain `.num` (or its danger variant) may carry
        // a Margin: the only numeric style allowed to is `.num-big`.
        var marginSelectors = Styles().Root!.Elements(Ns + "Style")
            .Where(e =>
            {
                var selector = (string?)e.Attribute("Selector") ?? string.Empty;
                return selector.StartsWith("TextBlock.", StringComparison.Ordinal)
                    && selector.Contains(".num", StringComparison.Ordinal)
                    && e.Elements(Ns + "Setter").Any(s => (string?)s.Attribute("Property") == "Margin");
            })
            .Select(e => (string)e.Attribute("Selector")!)
            .ToArray();
        Assert.Equal(new[] { "TextBlock.num-big" }, marginSelectors);
    }

    [Fact]
    public void Num_big_style_pairs_a_full_ink_box_with_the_css_31_5_row_footprint()
    {
        var setters = Setters("TextBlock.num-big");

        var lineHeight = Number(setters["LineHeight"]);
        Assert.True(
            lineHeight >= NaturalLineHeightAt30,
            $"TextBlock.num-big LineHeight {lineHeight} is shorter than the natural 30px line box ({NaturalLineHeightAt30} DIP); the glyph bottoms would be clipped");

        var margin = Margin4(setters["Margin"]);
        Assert.Equal(4, margin.Length);
        Assert.Equal(0, margin[0]);
        Assert.Equal(0, margin[1]);
        Assert.Equal(0, margin[2]);
        Assert.True(margin[3] < 0, $"TextBlock.num-big needs a negative bottom margin to reclaim the extra line-box height; got {setters["Margin"]}");
        Assert.Equal(CssNumLineHeight, lineHeight + margin[3], 3);
    }

    [Fact]
    public void Placeholder_style_covers_the_natural_30px_line_box_and_leaves_its_padding_to_the_caller()
    {
        var setters = Setters("TextBlock.num-placeholder");

        Assert.Equal("30", setters["FontSize"]);
        var lineHeight = Number(setters["LineHeight"]);
        Assert.True(
            lineHeight >= NaturalLineHeightAt30,
            $"TextBlock.num-placeholder LineHeight {lineHeight} is shorter than the natural 30px line box ({NaturalLineHeightAt30} DIP); the glyph bottoms would be clipped");
        Assert.False(setters.ContainsKey("Margin"), "TextBlock.num-placeholder must not set Margin; KimiPane.BuildQuota owns the 10/11 padding and the 8.5 DIP compensation");
    }

    [Fact]
    public void Every_30px_num_usage_in_xaml_opts_into_the_big_readout_box()
    {
        var found = new List<string>();
        var violations = new List<string>();
        foreach (var file in new[] { "Views/KimiPane.axaml", "Views/DeepSeekPane.axaml" })
        {
            var doc = TestWorkspace.LoadXaml(file);
            foreach (var element in doc.Descendants())
            {
                var classes = ((string?)element.Attribute("Classes") ?? string.Empty)
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (!classes.Contains("num"))
                {
                    continue;
                }

                var name = (string?)element.Attribute(XNs + "Name") ?? element.Name.LocalName;
                found.Add(name);
                if (!classes.Contains("num-big"))
                {
                    violations.Add($"{file}:{name}");
                }
            }
        }

        Assert.Empty(violations);
        Assert.Contains("CacheWeekValue", found);
        Assert.Contains("CacheTodayValue", found);
        Assert.Contains("BalanceTotal", found);
        Assert.Equal(3, found.Count);
    }

    [Fact]
    public void Primary_card_value_opts_into_num_big_and_the_secondary_16px_value_never_does()
    {
        var code = TestWorkspace.ReadText("Views/KimiPane.axaml.cs");
        var primaryStart = code.IndexOf("private static Control BuildPrimaryCard(", StringComparison.Ordinal);
        var secondaryStart = code.IndexOf("private static Control BuildSecondaryCard(", StringComparison.Ordinal);
        var toggleStart = code.IndexOf("private static void Toggle(", StringComparison.Ordinal);
        Assert.True(primaryStart >= 0 && primaryStart < secondaryStart && secondaryStart < toggleStart, "KimiPane.BuildPrimaryCard / BuildSecondaryCard shape changed");

        var primary = code[primaryStart..secondaryStart];
        Assert.Contains("Classes.Add(\"num\")", primary);
        Assert.Contains("Classes.Add(\"num-big\")", primary);

        // H-1 guard: the compact 16/600 value uses `.num` typography only, with
        // its own 19.2 DIP line box and no margin taken from `.num-big`.
        var secondary = code[secondaryStart..toggleStart];
        Assert.Contains("Classes.Add(\"num\")", secondary);
        Assert.DoesNotContain("Classes.Add(\"num-big\")", secondary);
        var valueBlock = Regex.Match(secondary, @"var value = new TextBlock\s*\{(?<body>.*?)\};", RegexOptions.Singleline);
        Assert.True(valueBlock.Success, "BuildSecondaryCard's value TextBlock initializer was not found");
        var body = valueBlock.Groups["body"].Value;
        Assert.Contains("FontSize = 16", body);
        Assert.Contains("LineHeight = 19.2", body);
        Assert.DoesNotContain("Margin", body);
    }

    [Fact]
    public void No_numeric_text_style_sets_a_line_height_shorter_than_its_natural_line_box()
    {
        var checkedStyles = 0;
        foreach (var style in Styles().Root!.Elements(Ns + "Style"))
        {
            var selector = (string?)style.Attribute("Selector") ?? string.Empty;
            if (!selector.StartsWith("TextBlock.", StringComparison.Ordinal)
                || !selector.Contains(".num", StringComparison.Ordinal))
            {
                continue;
            }

            var setters = style.Elements(Ns + "Setter").ToDictionary(
                e => (string)e.Attribute("Property")!,
                e => (string)e.Attribute("Value")!);
            if (!setters.TryGetValue("LineHeight", out var lineHeightText))
            {
                continue;
            }

            // Segoe UI's natural line box is ~1.3315 em (39.944 DIP at 30px).
            var fontSize = setters.TryGetValue("FontSize", out var fontSizeText) ? Number(fontSizeText) : NumFontSize;
            var lineHeight = Number(lineHeightText);
            var natural = fontSize * (NaturalLineHeightAt30 / NumFontSize);
            Assert.True(
                lineHeight >= natural - 0.01,
                $"{selector}: LineHeight {lineHeight} is shorter than the natural line box for {fontSize}px ({natural:0.###} DIP)");
            checkedStyles++;
        }

        Assert.True(checkedStyles >= 2, $"expected at least TextBlock.num-big and TextBlock.num-placeholder to be checked; checked {checkedStyles}");
    }
}
