using System.Xml.Linq;
using Xunit;

namespace QuotaTray.Avalonia.Tests;

/// <summary>
/// S12-FIX2 (review H-2) regression guard: the Kimi quota readout host must
/// stack its layout rows vertically. KimiPane.BuildQuota adds one child Grid per
/// QuotaLayout row (primary 5-hour/Monthly pair, then the full-width Weekly
/// secondary card). When QuotaHost was a Grid without RowDefinitions every row
/// landed in row 0 and the Weekly card overlapped the primary cards.
/// </summary>
public class KimiPaneLayoutTests
{
    private static readonly XNamespace XNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void Quota_host_is_a_vertical_stack_so_each_layout_row_sits_below_the_previous_one()
    {
        var doc = TestWorkspace.LoadXaml("Views/KimiPane.axaml");
        var host = doc.Descendants().Single(e => (string?)e.Attribute(XNs + "Name") == "QuotaHost");

        Assert.Equal("StackPanel", host.Name.LocalName);
        // A StackPanel stacks children top-to-bottom unless Orientation says otherwise.
        Assert.NotEqual("Horizontal", (string?)host.Attribute("Orientation"));
    }
}
