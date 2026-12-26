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
