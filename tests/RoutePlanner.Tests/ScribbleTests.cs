using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using RoutePlanner.Layout;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

public sealed class ScribbleTests
{
    private const int SEED = 21;

    private static readonly Ring first = new(new Vector2(500, 900), 52, 49);
    private static readonly Ring second = new(new Vector2(620, 740), 52, 49);
    private static readonly Ring boss = new(new Vector2(560, 480), 190, 157);
    private static readonly IReadOnlyList<Vector2> line = LineAfter(new Vector2(420, 1060));
    private static readonly IReadOnlyList<Vector2> half = Scribble.Circle(second, SEED)[1];

    [Fact]
    public void KeepsTheLineBetweenTheRings()
    {
        first.Touches(line[0]).ShouldBeTrue();
        second.Touches(line[^1]).ShouldBeTrue();
        line.ShouldAllBe(place => !first.Holds(place) || first.Touches(place));
        line.ShouldAllBe(place => !second.Holds(place) || second.Touches(place));
    }

    [Fact]
    public void DrawsNoLineBetweenRingsThatMeet()
    {
        Ring near = first with { Middle = first.Middle - new Vector2(0, 60) };
        Scribble.Line(first.Middle, first, near, near.Middle, SEED).ShouldBeEmpty();
    }

    [Fact]
    public void GoesRoundEveryRoomInWholeMessages()
    {
        foreach (Ring ring in new[] { second, boss })
        {
            IReadOnlyList<IReadOnlyList<Vector2>> circle = Scribble.Circle(ring, SEED);
            circle.ShouldAllBe(stroke => stroke.Count == Scribble.POINTS);
            circle.Zip(circle.Skip(1)).ShouldAllBe(pair => pair.First.Last() == pair.Second.First());

            // Nothing cuts across the room's picture.
            circle
                .SelectMany(stroke => stroke)
                .ShouldAllBe(place => Vector2.Distance(place, ring.Middle) > ring.Down * 0.8f);
        }
    }

    [Fact]
    public void IsTheSameEachTime()
    {
        LineAfter(new Vector2(420, 1060)).ShouldBe(line);
        Scribble.Circle(second, SEED)[1].ShouldBe(half);
        Scribble.Circle(second, SEED + 1)[1].ShouldNotBe(half);
    }

    [Fact]
    public void KnowsItsOwnStrokesAfterTheGameRoundsThem()
    {
        Vector2 off = new(1.4f, -0.2f);
        HasLine(Pen(line.Select(place => place + off).ToList())).ShouldBeTrue();
        HasHalf(Pen(half.Select(place => place + off).ToList())).ShouldBeTrue();
    }

    [Fact]
    public void KnowsALineThatAnotherRouteBent()
    {
        IReadOnlyList<Vector2> bent = LineAfter(new Vector2(700, 1060));
        bent.ShouldNotBe(line);
        HasLine(Pen(bent)).ShouldBeTrue();
    }

    [Fact]
    public void ComesBackAfterTheEraserAndGoesAfterANewStroke()
    {
        Stroke across = Eraser(line[7] - new Vector2(200, 0), line[7] + new Vector2(200, 0));
        Stroke away = Eraser(new Vector2(100, 100), new Vector2(300, 100));

        HasLine().ShouldBeFalse();
        HasLine(Pen(line), away).ShouldBeTrue();
        HasLine(Pen(line), across).ShouldBeFalse();
        HasLine(Pen(line), across, Pen(line)).ShouldBeTrue();
        HasLine(across, Pen(line)).ShouldBeTrue();
    }

    [Fact]
    public void IgnoresOtherStrokes()
    {
        HasLine(Pen(half)).ShouldBeFalse();
        HasHalf(Pen(line)).ShouldBeFalse();
        HasHalf(Pen(Scribble.Circle(second, SEED)[0])).ShouldBeFalse();
        HasLine(Pen(line.Reverse().ToList())).ShouldBeFalse();
        HasLine(Pen([line[0], line[^1]])).ShouldBeFalse();
        HasLine(new Stroke(true, Pen(line).Points)).ShouldBeFalse();
    }

    private static IReadOnlyList<Vector2> LineAfter(Vector2 before)
    {
        return Scribble.Line(before, first, second, boss.Middle, SEED);
    }

    private static bool HasLine(params IReadOnlyList<Stroke> strokes)
    {
        return Stroke.Holds(strokes, stroke => stroke.Joins(first, second));
    }

    private static bool HasHalf(params IReadOnlyList<Stroke> strokes)
    {
        return Stroke.Holds(strokes, stroke => stroke.Follows(half));
    }

    /// <summary>
    ///     A stroke as the game keeps it, with a dot at its start.
    /// </summary>
    private static Stroke Pen(IReadOnlyList<Vector2> points)
    {
        return new Stroke(false, points.Take(1).Append(points[0] + new Vector2(0, 1)).Concat(points.Skip(1)).ToList());
    }

    private static Stroke Eraser(params IReadOnlyList<Vector2> points)
    {
        return new Stroke(true, points);
    }
}
