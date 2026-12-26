using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using RoutePlanner.Layout;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

public sealed class PenLineTests
{
    private static readonly PenLine line = PenLine.Between(new Vector2(500, 900), new Vector2(620, 740), 48, 48);

    private static readonly Stroke own = Pen(line.Start, line.Start + new Vector2(0, 1), line.End);

    [Fact]
    public void KeepsBothRoomsClear()
    {
        Vector2.Distance(new Vector2(500, 900), line.Start).ShouldBe(48, 0.01);
        Vector2.Distance(new Vector2(620, 740), line.End).ShouldBe(48, 0.01);
    }

    [Fact]
    public void KeepsALineBetweenRoomsThatNearlyTouch()
    {
        PenLine near = PenLine.Between(new Vector2(0, 0), new Vector2(0, 100), 96, 96);
        Vector2.Distance(near.Start, near.End).ShouldBe(20, 0.01);
        near.End.Y.ShouldBeGreaterThan(near.Start.Y);
    }

    [Fact]
    public void IsNotDrawnTwice()
    {
        line.IsIn([]).ShouldBeFalse();
        line.IsIn([own]).ShouldBeTrue();
        line.IsIn([own, Eraser(new Vector2(100, 100), new Vector2(300, 100))]).ShouldBeTrue();
    }

    [Fact]
    public void KnowsItsOwnStrokeAfterTheGameRoundsIt()
    {
        Vector2 off = new(1.4f, -0.2f);
        line.IsIn([Pen(own.Points.Select(point => point + off).ToArray())]).ShouldBeTrue();
    }

    [Fact]
    public void ComesBackAfterTheEraserAndGoesAfterANewStroke()
    {
        Vector2 middle = (line.Start + line.End) / 2;
        Stroke across = Eraser(middle - new Vector2(200, 0), middle + new Vector2(200, 0));

        line.IsIn([own, across]).ShouldBeFalse();
        line.IsIn([own, across, own]).ShouldBeTrue();
        line.IsIn([across, own]).ShouldBeTrue();
    }

    [Fact]
    public void IgnoresHandDrawing()
    {
        line
            .IsIn([Pen(Enumerable.Range(0, 20).Select(i => Vector2.Lerp(line.Start, line.End, i / 19f)).ToArray())])
            .ShouldBeFalse();
        line.IsIn([Pen(line.Start, line.Start)]).ShouldBeFalse();
        line.IsIn([Pen(line.End, line.Start)]).ShouldBeFalse();
    }

    private static Stroke Pen(params IReadOnlyList<Vector2> points)
    {
        return new Stroke(false, points);
    }

    private static Stroke Eraser(params IReadOnlyList<Vector2> points)
    {
        return new Stroke(true, points);
    }
}
