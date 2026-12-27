using System.Collections.Generic;
using System.Linq;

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
        ButtonRow.Widths(usual, [107, 56, 71]).ShouldBe(usual);
    }

    [Fact]
    public void SharesOutTheRowWhenATextIsTooWide()
    {
        IReadOnlyList<float> widths = ButtonRow.Widths(usual, [100, 92, 50]);

        widths.ShouldBe([104, 96, 54]);
        widths.Sum().ShouldBe(usual.Sum());
    }
}
