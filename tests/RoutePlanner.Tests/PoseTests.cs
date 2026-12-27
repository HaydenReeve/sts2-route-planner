using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using RoutePlanner.Layout;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

/// <summary>
///     Turning and flipping a sticker. The picture is one stroke that points right and a little down.
/// </summary>
public sealed class PoseTests
{
    private const int QUARTER = 6;

    private static readonly IReadOnlyList<IReadOnlyList<Vector2>> drawing = [[Vector2.Zero, new Vector2(40, 10)]];

    [Fact]
    public void LeavesThePictureAsItIsAtFirst()
    {
        ShouldEndAt(default(Pose), new Vector2(40, 10));
    }

    [Fact]
    public void TurnsClockwise()
    {
        // The map's y axis points down.
        ShouldEndAt(default(Pose).Turn(QUARTER), new Vector2(-10, 40));
        ShouldEndAt(default(Pose).Turn(-QUARTER), new Vector2(10, -40));
    }

    [Fact]
    public void ComesBackAfterAFullTurn()
    {
        Pose pose = Enumerable.Range(0, 4 * QUARTER).Aggregate(default(Pose), (its, _) => its.Turn(1));
        pose.ShouldBe(default(Pose));
    }

    [Fact]
    public void FlipsLeftAndRight()
    {
        ShouldEndAt(default(Pose).Flip(), new Vector2(-40, 10));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-5)]
    [InlineData(15)]
    public void FlipsATurnedStickerAsThePlayerSeesIt(int turns)
    {
        Pose turned = default(Pose).Turn(turns);
        Vector2 end = turned.Lay(drawing)[0][1];
        ShouldEndAt(turned.Flip(), end with { X = -end.X });
        turned.Flip().Flip().ShouldBe(turned);
    }

    private static void ShouldEndAt(Pose pose, Vector2 end)
    {
        IReadOnlyList<Vector2> stroke = pose.Lay(drawing).ShouldHaveSingleItem();
        Vector2.Distance(stroke[0], Vector2.Zero).ShouldBeLessThan(0.001f);
        Vector2.Distance(stroke[1], end).ShouldBeLessThan(0.001f);
    }
}
