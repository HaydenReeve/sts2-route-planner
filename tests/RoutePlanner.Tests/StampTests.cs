using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using RoutePlanner.Layout;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

/// <summary>
///     What "Rub out last sticker" may touch. The sticker is a square with one line across it.
/// </summary>
public sealed class StampTests
{
    private static readonly Stroke byHand = new(false, [new Vector2(500, 500), new Vector2(560, 500)]);

    private static readonly Stamp stamp = new(
        [
            [
                new Vector2(-40, -40), new Vector2(40, -40), new Vector2(40, 40), new Vector2(-40, 40),
                new Vector2(-40, -40),
            ],
            [new Vector2(-30, 0), new Vector2(30, 0)],
        ],
        new Vector2(500, 400)
    );

    private readonly List<Stroke> map = [byHand];

    [Fact]
    public void PutsTheMiddleWhereThePlayerClicks()
    {
        stamp.Strokes[1].Points.ShouldBe([new Vector2(470, 400), new Vector2(530, 400)]);
    }

    [Fact]
    public void RubsOutItsOwnStrokesAndNothingElse()
    {
        Draw(stamp.Strokes);
        IReadOnlyList<PenStroke> erasers = stamp.RubOut(map);
        erasers.ShouldAllBe(stroke => stroke.Erases);
        erasers.Select(stroke => stroke.Points).ShouldBe(stamp.Strokes.Select(stroke => stroke.Points));

        Draw(erasers);
        stamp.RubOut(map).ShouldBeEmpty();
        Stroke.Left(map, byHand.Points).ShouldBe([byHand.Points]);
    }

    [Fact]
    public void RubsOutATurnedAndFlippedSticker()
    {
        Pose pose = default(Pose).Turn(4).Flip();
        Stamp leaning = new(pose.Lay([[new Vector2(-30, 0), new Vector2(30, 5)]]), new Vector2(500, 400));
        Draw(leaning.Strokes);
        Draw(leaning.RubOut(map));
        Stroke.Left(map, leaning.Strokes[0].Points).ShouldBeEmpty();
        Stroke.Left(map, byHand.Points).ShouldBe([byHand.Points]);
    }

    [Fact]
    public void RubsOutOnlyWhatIsDrawnSoFar()
    {
        Draw(stamp.Strokes.Take(1));
        stamp.RubOut(map).ShouldHaveSingleItem().Points.ShouldBe(stamp.Strokes[0].Points);
    }

    [Fact]
    public void LeavesAClearedMapAlone()
    {
        Draw(stamp.Strokes);
        map.Clear();
        stamp.RubOut(map).ShouldBeEmpty();
    }

    [Fact]
    public void BringsBackAHandDrawnLineThatItCrosses()
    {
        // This line runs down through the sticker's inner line, and on far below it.
        PenStroke across = new(0, [new Vector2(500, 380), new Vector2(500, 420), new Vector2(500, 600)]);
        Draw(stamp.Strokes);
        Draw([across]);
        Draw(stamp.RubOut(map));

        Stroke.Holds(map, stroke => stroke.Follows(across.Points)).ShouldBeTrue();
        stamp.RubOut(map).ShouldBeEmpty();
    }

    [Fact]
    public void LeavesAGapThatThePlayerMadeInTheirOwnLine()
    {
        PenStroke across = new(0, [new Vector2(500, 380), new Vector2(500, 420), new Vector2(500, 600)]);
        Draw([across]);
        map.Add(new Stroke(true, [new Vector2(480, 550), new Vector2(520, 550)]));
        Draw(stamp.Strokes);
        IReadOnlyList<PenStroke> again = stamp.RubOut(map).Where(stroke => !stroke.Erases).ToList();
        again.ShouldHaveSingleItem().Points[^1].Y.ShouldBeInRange(530, 540);
    }

    [Fact]
    public void BringsBackALongLineInPiecesThatFitInAMessage()
    {
        PenStroke line = new(0, Enumerable.Range(0, 60).Select(at => new Vector2(200 + (at * 10), 400)).ToList());
        Draw([line]);
        Draw(stamp.Strokes);
        IReadOnlyList<PenStroke> again = stamp.RubOut(map).Where(stroke => !stroke.Erases).ToList();
        again.ShouldAllBe(stroke => stroke.Points.Count <= Scribble.POINTS);
        again[0].Points[0].ShouldBe(new Vector2(200, 400));
        again[^1].Points[^1].ShouldBe(new Vector2(790, 400));
        again.Zip(again.Skip(1)).ShouldAllBe(pair => pair.First.Points.Last() == pair.Second.Points[0]);
    }

    [Fact]
    public void BringsBackAStickerUnderneathSoThatItCanStillGo()
    {
        Stamp under = new([[new Vector2(-60, 0), new Vector2(60, 0)]], new Vector2(500, 410));
        Draw(under.Strokes);
        Draw(stamp.Strokes);
        Draw(stamp.RubOut(map));
        Stroke.Holds(map, stroke => stroke.Follows(under.Strokes[0].Points)).ShouldBeTrue();

        Draw(under.RubOut(map));
        Stroke.Left(map, under.Strokes[0].Points).ShouldBeEmpty();
    }

    [Fact]
    public void StaysOutOfAGapThatThePlayerRubbedOut()
    {
        Draw(stamp.Strokes);
        // The player's own eraser goes down over the middle of the inner line.
        map.Add(new Stroke(true, [new Vector2(500, 380), new Vector2(500, 420)]));
        Stroke inTheGap = new(false, [new Vector2(499, 400), new Vector2(501, 400)]);
        map.Add(inTheGap);

        stamp
            .RubOut(map)
            .Where(stroke => stroke.Erases && stroke.Points.All(place => Math.Abs(place.Y - 400) < 1))
            .SelectMany(stroke => stroke.Points)
            .ShouldAllBe(place => Math.Abs(place.X - 500) >= 12);
    }

    [Fact]
    public void NeverFollowsALineThatThePlayerDrew()
    {
        // The same places as the sticker's inner line, but one more on the way.
        map.Add(
            new Stroke(
                false,
                [new Vector2(470, 400), new Vector2(480, 400), new Vector2(490, 400), new Vector2(530, 400)]
            )
        );
        stamp.RubOut(map).ShouldBeEmpty();
    }

    [Fact]
    public void LeavesTheStickerBesideItAlone()
    {
        Stamp beside = new([[new Vector2(-30, 0), new Vector2(30, 0)]], new Vector2(620, 400));
        Draw(beside.Strokes);
        Draw(stamp.Strokes);
        Draw(stamp.RubOut(map));
        Stroke.Left(map, beside.Strokes[0].Points).ShouldBe([beside.Strokes[0].Points]);
    }

    /// <summary>
    ///     Draws the way the game does, which starts every stroke with a dot.
    /// </summary>
    private void Draw(IEnumerable<PenStroke> strokes)
    {
        map.AddRange(
            strokes.Select(stroke => new Stroke(
                    stroke.Erases,
                    [stroke.Points[0], stroke.Points[0] + Vector2.UnitY, .. stroke.Points.Skip(1)]
                )
            )
        );
    }
}
