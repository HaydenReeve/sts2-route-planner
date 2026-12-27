using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using RoutePlanner.Layout;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

/// <summary>
///     How strokes share the game's messages, which hold 15 events each.
/// </summary>
public sealed class PenMessagesTests
{
    [Fact]
    public void GivesALongStrokeAMessageOfItsOwn()
    {
        Pack(14, 14, 14).ShouldBe([[14], [14], [14]]);
    }

    [Fact]
    public void PutsShortStrokesTogetherAndKeepsTheirOrder()
    {
        // A stroke of two places is three events, and a message has room for 15.
        Pack(2, 2, 2, 2, 2, 2, 13, 2).ShouldBe([[2, 2, 2, 2, 2], [2], [13], [2]]);
    }

    [Fact]
    public void SendsNothingWithoutStrokes()
    {
        Pack().ShouldBeEmpty();
    }

    private static List<List<int>> Pack(params int[] places)
    {
        return PenMessages
            .Pack(places.Select(count => new PenStroke(0, new Vector2[count])))
            .Select(message => message.Select(stroke => stroke.Points.Count).ToList())
            .ToList();
    }
}
