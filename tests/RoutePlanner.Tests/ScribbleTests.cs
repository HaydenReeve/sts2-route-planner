using System;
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

    [Fact]
    public void DrawsLightVariedCirclesThatClearTheRoomIcon()
    {
        foreach (Ring baseRing in new[] { second, boss })
        {
            int expectedStrokes = baseRing == boss ? 4 : 2;
            IReadOnlyList<IReadOnlyList<Vector2>> firstCircle = Scribble.Circle(baseRing, SEED);
            firstCircle.Count.ShouldBe(expectedStrokes);

            for (int variant = 0; variant <= 6; variant++)
            {
                Ring varied = Scribble.Vary(baseRing, SEED, variant);
                IReadOnlyList<IReadOnlyList<Vector2>> circle = Scribble.Circle(varied, SEED, variant);
                circle.Count.ShouldBe(expectedStrokes);
                circle.ShouldAllBe(stroke => stroke.Count == Scribble.POINTS);
                circle.Zip(circle.Skip(1)).ShouldAllBe(pair => pair.First.Last() == pair.Second.First());
                // Every point stays outside the room icon (about 35 units on a 49-unit small ring).
                circle
                    .SelectMany(stroke => stroke)
                    .ShouldAllBe(place => Vector2.Distance(place, baseRing.Middle) > baseRing.Down * 0.72f);

                if (variant > 0)
                {
                    Scribble.Circle(varied, SEED, variant).ShouldBe(circle);
                    circle[0].ShouldNotBe(firstCircle[0]);
                }
            }
        }
    }

    [Fact]
    public void StartsCirclesOnAnySideAndTurnsEitherWay()
    {
        foreach (Ring ring in new[] { second, boss })
        {
            List<List<Vector2>> circles = Enumerable
                .Range(0, 200)
                .Select(seed => Scribble.Circle(ring, seed).SelectMany(stroke => stroke))
                .Select(points => points.Select(point => point - ring.Middle).ToList())
                .ToList();
            List<float> turns = circles.Select(Turns).ToList();

            circles.Select(points => (points[0].X > 0, points[0].Y > 0)).Distinct().Count().ShouldBe(4);
            turns.ShouldContain(turn => turn < 0);
            turns.ShouldContain(turn => turn > 0);
            turns.ShouldAllBe(turn => Math.Abs(turn) > 1);
            turns.ShouldContain(turn => Math.Abs(turn) > 1.75f);
        }

        static float Turns(List<Vector2> points)
        {
            return points.Zip(points.Skip(1), Angle).Sum() / MathF.Tau;
        }

        static float Angle(Vector2 from, Vector2 to)
        {
            return MathF.Atan2((from.X * to.Y) - (from.Y * to.X), Vector2.Dot(from, to));
        }
    }

    [Fact]
    public void KeepsOffsetLinesJoinedAfterGameRounding()
    {
        Vector2 off = new(1.4f, -0.2f);
        float[] offsets = [9f, -9f, 18f, -18f];

        for (int i = 0; i < offsets.Length; i++)
        {
            IReadOnlyList<Vector2> shifted = Scribble.Line(
                new Vector2(420, 1060),
                first,
                second,
                boss.Middle,
                SEED,
                offsets[i],
                i + 1
            );
            shifted.Count.ShouldBe(Scribble.POINTS);
            shifted.ShouldNotBe(line);
            HasLine(Pen(shifted.Select(place => place + off).ToList())).ShouldBeTrue();
        }
    }

    [Fact]
    public void ReturnsEmptyForDegenerateOffsetLineWithoutNaN()
    {
        Scribble.Line(first.Middle, first, first, first.Middle, SEED, 9f, 1).ShouldBeEmpty();
    }

    [Fact]
    public void ExtractsOnlySurvivingMultiPointSegmentsInLive()
    {
        Stroke intact = new(false, [new Vector2(0, 0), new Vector2(100, 0)]);
        Stroke erased = new(false, [new Vector2(0, 40), new Vector2(100, 40)]);
        Stroke eraserAll = new(true, [new Vector2(-10, 40), new Vector2(110, 40)]);
        Stroke cut = new(false, [new Vector2(0, 100), new Vector2(200, 100)]);
        Stroke eraserMiddle = new(true, [new Vector2(80, 100), new Vector2(120, 100)]);
        Stroke tooShort = new(false, [new Vector2(50, 200)]);

        IReadOnlyList<Stroke> live = Stroke.Live([intact, erased, eraserAll, cut, eraserMiddle, tooShort]);

        live.ShouldContain(stroke => stroke.Points.SequenceEqual(intact.Points));
        live.ShouldNotContain(stroke => stroke.Points.Any(p => Math.Abs(p.Y - 40) < 1));
        List<Stroke> cutParts = live.Where(stroke => stroke.Points.All(p => Math.Abs(p.Y - 100) < 1)).ToList();
        cutParts.Count.ShouldBe(2);
        cutParts.ShouldAllBe(part => part.Points.Count >= 2 && part.Points[0] != part.Points[part.Points.Count - 1]);
    }

    [Fact]
    public void ScoresOverlapWithQuadraticFalloff()
    {
        Stroke reference = new(false, [new Vector2(0, 0), new Vector2(100, 0)]);
        IReadOnlyList<Vector2> far = [new(0, 50), new(100, 50)];
        IReadOnlyList<Vector2> edge = [new(0, 8.5f), new(100, 8.5f)];
        IReadOnlyList<Vector2> near = [new(0, 1f), new(100, 1f)];
        IReadOnlyList<Vector2> onTop = [new(0, 0), new(100, 0)];

        Stroke.Overlap([far], [reference]).ShouldBe(0f);
        Stroke.Overlap([onTop], [reference]).ShouldBe(1f, 0.001f);
        Stroke.Overlap([near], [reference]).ShouldBe(0.81f, 0.001f);
        Stroke.Overlap([edge], [reference]).ShouldBe(0.0225f, 0.001f);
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
