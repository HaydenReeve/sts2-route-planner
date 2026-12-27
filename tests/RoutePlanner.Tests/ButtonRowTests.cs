using RoutePlanner.Layout;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

public sealed class ButtonRowTests
{
    private static readonly float[] usual = [112, 71, 71];

    [Fact]
    public void KeepsTheUsualWidthsWhenTheTextsFit()
    {
        ButtonRow.Widths(usual, [107, 56, 71], 254).ShouldBe(usual);
    }

    [Fact]
    public void SharesOutTheRowWhenATextIsTooWide()
    {
        ButtonRow.Widths(usual, [100, 92, 50], 254).ShouldBe([104, 96, 54]);
    }

    [Fact]
    public void GivesALoneButtonTheWholeRowWhenItsTextIsTooWide()
    {
        ButtonRow.Widths([153], [160], 270).ShouldBe([270]);
    }
}
