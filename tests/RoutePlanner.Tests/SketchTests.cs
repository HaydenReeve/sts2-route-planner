using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using RoutePlanner.Layout;
using RoutePlanner.Routes;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

/// <summary>
///     The drawing of a plan with an open part, and what the eraser may touch when the plan changes.
///     The map splits in two after its first enemy and joins again before its boss. The rooms on both
///     sides of the open part belong to no route.
/// </summary>
public sealed class SketchTests
{
    private static readonly Spot start = new(2, 0);
    private static readonly Spot enemy = new(2, 1);
    private static readonly Spot fire = new(1, 2);
    private static readonly Spot shop = new(2, 2);
    private static readonly Spot elite = new(1, 3);
    private static readonly Spot unknown = new(2, 3);
    private static readonly Spot last = new(2, 4);
    private static readonly Spot boss = new(2, 5);
    private static readonly Spot[] open = [fire, shop, elite, unknown];
    private static readonly Spot[] beside = [new(0, 2), new(0, 3), new(3, 2), new(3, 3)];

    private static readonly Dictionary<Spot, Room> rooms = new[]
    {
        new Room(start, null, [enemy]), new Room(enemy, RoomKind.Monster, [fire, shop]),
        new Room(fire, RoomKind.RestSite, [elite]), new Room(shop, RoomKind.Shop, [unknown]),
        new Room(elite, RoomKind.Elite, [last]), new Room(unknown, RoomKind.Unknown, [last]),
        new Room(last, RoomKind.Monster, [boss]), new Room(boss, null, []),
    }.ToDictionary(room => room.Spot);

    private static readonly Stroke byHand = new(false, [new Vector2(20, 1900), new Vector2(900, 1300)]);
    private readonly List<PenStroke> made = [];
    private readonly List<Stroke> map = [byHand];

    private readonly Planner planner = new(new RoomMap(rooms, start));

    public SketchTests()
    {
        planner.Toggle(last);
    }

    [Fact]
    public void ReadsTheSharedRoomsAndTheOpenOnesBetweenThem()
    {
        Plan plan = planner.Look().Plan.ShouldNotBeNull();
        plan.Rooms.ShouldBe([start, enemy, last, boss]);
        plan.Open.Select(arms => arms.Count).ShouldBe([0, 2, 0]);
        plan.Open[1].Select(arm => arm.Rows.SelectMany(row => row)).ShouldBe([[fire, elite], [shop, unknown]]);
    }

    [Fact]
    public void HasNoPlanWhileTheRoutesSplitTooOften()
    {
        // Every room leads to both rooms of the next row. The routes split at each of three rows.
        Dictionary<Spot, Room> wide = Enumerable
            .Range(0, 5)
            .SelectMany(row => Row(row).Select(room => new Room(room, null, row < 4 ? Row(row + 1) : [])))
            .ToDictionary(room => room.Spot);
        Planner many = new(new RoomMap(wide, start));
        many.Toggle(new Spot(0, 4));
        many.Look().Fitting.Count.ShouldBe(8);
        many.Look().Plan.ShouldBeNull();

        static Spot[] Row(int row)
        {
            return row is 0 ? [start] : row is 4 ? [new Spot(0, 4)] : [new Spot(0, row), new Spot(1, row)];
        }
    }

    [Fact]
    public void LoopsRoundTheOpenRoomsAndLeavesTheOthersOut()
    {
        Loop loop = OpenPiece().Marks.Select(mark => mark.To).OfType<Loop>().Single();
        open.ShouldAllBe(room => loop.Holds(Place(room)));
        beside.ShouldAllBe(room => !loop.Holds(Place(room)));
        // The pen keeps clear of every room's picture, which is about 35 to each side.
        IReadOnlyList<Vector2> drawn = Loose(OpenPiece()).SelectMany(mark => mark.Points).ToList();
        open.Concat(beside).ShouldAllBe(room => drawn.All(place => Vector2.Distance(place, Place(room)) > 45));
    }

    [Fact]
    public void JoinsTheLoopToTheRouteAtBothEnds()
    {
        List<Mark> lines = OpenPiece().Marks.Where(mark => mark.From is not null).ToList();
        lines.Count.ShouldBe(2);
        lines.ShouldAllBe(line => line.From!.Touches(line.Points[0]) && line.To!.Touches(line.Points.Last()));
        lines[0].From.ShouldBe(RingOf(enemy));
        lines[1].To.ShouldBe(RingOf(last));
    }

    [Fact]
    public void FillsOneMessageWithEveryStroke()
    {
        Pieces().SelectMany(piece => piece.Marks).ShouldAllBe(mark => mark.Points.Count == Scribble.POINTS);
    }

    [Fact]
    public void DrawsAPlanOnce()
    {
        Draw().ShouldNotBeEmpty();
        All(Missing()).ShouldBeEmpty();
        Missing().Drawn.Count.ShouldBe(3);
    }

    [Fact]
    public void RubsTheLoopOutBeforeItDrawsTheFinalRoute()
    {
        _ = Draw();
        List<PenStroke> loop = Loose(OpenPiece())
            .Select(mark => made.Single(old => old.Points.SequenceEqual(mark.Points)))
            .ToList();
        planner.Toggle(shop);
        IReadOnlyList<PenStroke> strokes = Draw();

        // The eraser goes along the loop and its two lines, and along nothing else.
        List<PenStroke> erasers = strokes.TakeWhile(stroke => stroke.Erases).ToList();
        erasers.Select(eraser => eraser.Points).ShouldBe(loop.Select(old => old.Points));
        strokes.Skip(erasers.Count).ShouldAllBe(stroke => !stroke.Erases);

        loop.ShouldAllBe(old => IsRubbedOut(old));
        All(Missing()).ShouldBeEmpty();
    }

    [Fact]
    public void StaysOutOfTheGapsThatThePlayerRubbedOut()
    {
        _ = Draw();
        PenStroke old = made.First(stroke => Loose(OpenPiece())[1].Points.SequenceEqual(stroke.Points));
        // The player rubs out the middle of a stroke, and writes something there.
        Stroke gap = new(true, old.Points.Skip(5).Take(4).ToList());
        map.Add(gap);
        planner.Toggle(shop);

        List<PenStroke> erasers = Draw().Where(stroke => stroke.Erases).ToList();

        IsRubbedOut(old).ShouldBeTrue();
        Vector2 written = gap.Points[1];
        erasers
            .SelectMany(eraser => eraser.Points.Zip(eraser.Points.Skip(1)))
            .SelectMany(part => Enumerable.Range(0, 11).Select(i => Vector2.Lerp(part.First, part.Second, i / 10f)))
            .ShouldAllBe(place => Vector2.Distance(place, written) > 24);
    }

    [Fact]
    public void RubsOutTheOldPlanWhenThereIsNoNewOne()
    {
        _ = Draw();
        IReadOnlyList<PenStroke> strokes = All(Redraw.For([], map, made, start.Row));
        strokes.Count(stroke => stroke.Erases).ShouldBe(made.Count);
        // The line that the player drew by hand crosses the plan, and comes back.
        strokes.Where(stroke => !stroke.Erases).ShouldHaveSingleItem().Points.ShouldBe(byHand.Points);
        map.AddRange(strokes.Select(OnMap));
        All(Redraw.For([], map, made, start.Row)).ShouldBeEmpty();
    }

    [Fact]
    public void RepairsWhatTheEraserCutOnTheWay()
    {
        _ = Draw();
        planner.Toggle(shop);
        Mark circle = Pieces()[0].Marks[^1];
        made.Add(new PenStroke(4, circle.Points.Select(place => place + new Vector2(6, 0)).ToList()));
        map.Add(new Stroke(false, made[^1].Points));

        IReadOnlyList<PenStroke> strokes = Missing().Rubout;
        _ = Draw();

        strokes.ShouldContain(stroke => !stroke.Erases && stroke.Points.SequenceEqual(circle.Points));
        All(Missing()).ShouldBeEmpty();
    }

    [Fact]
    public void RepairsThePlayersOwnMarkInTheSameRubout()
    {
        _ = Draw();
        Vector2 on = Loose(OpenPiece())[1].Points[5];
        Vector2[] own = [on - new Vector2(80, 60), on, on + new Vector2(80, 60)];
        map.Add(OnMap(new PenStroke(0, own)));
        planner.Toggle(shop);
        Redraw redraw = Missing();
        redraw.Rubout.ShouldContain(stroke => !stroke.Erases && stroke.Points.SequenceEqual(own));
        redraw.Missing.ShouldNotContain(stroke => stroke.Points.SequenceEqual(own));

        _ = Draw();
        Stroke.Holds(map, stroke => stroke.Follows(own)).ShouldBeTrue();

        // The mark stays the player's own. No later plan rubs it out.
        planner.Toggle(shop);
        _ = Draw();
        Stroke.Holds(map, stroke => stroke.Follows(own)).ShouldBeTrue();
        Missing().Rubout.ShouldBeEmpty();
    }

    [Fact]
    public void RepairsTheCircleRoundThePlayersRoom()
    {
        _ = Draw();
        planner.Move(new RoomMap(rooms, enemy));
        planner.Toggle(shop);
        IReadOnlyList<Vector2> old = made.First(stroke => stroke.Row == last.Row - 1).Points;
        // The old line starts on the circle, and the eraser cuts both.
        IReadOnlyList<PenStroke> strokes = Draw();
        strokes.ShouldContain(stroke => stroke.Erases && stroke.Points.SequenceEqual(old));
        strokes.ShouldContain(stroke => !stroke.Erases && stroke.Row < enemy.Row);
        made
            .Where(stroke => stroke.Row < enemy.Row)
            .ShouldAllBe(stroke => Stroke.Holds(map, on => on.Follows(stroke.Points)));
        All(Missing()).ShouldBeEmpty();
    }

    [Fact]
    public void NeverRubsOutWhatItDoesNotRememberDrawing()
    {
        _ = Draw();
        // After a restart the strokes are still on the map, and the pen remembers none of them.
        made.Clear();
        planner.Toggle(shop);
        Draw().ShouldAllBe(stroke => !stroke.Erases);
    }

    [Fact]
    public void LeavesTheMapAloneOnceItIsCleared()
    {
        _ = Draw();
        map.Clear();
        planner.Toggle(shop);
        Draw().ShouldAllBe(stroke => !stroke.Erases);
    }

    [Fact]
    public void KeepsTheWayBehindThePlayer()
    {
        _ = Draw();
        planner.Move(new RoomMap(rooms, last));
        planner.Toggle(boss);
        _ = planner.Look().Plan.ShouldNotBeNull();
        Draw().ShouldBeEmpty();
    }

    [Fact]
    public void RubsOutTheLoopThatThePlayerIsInside()
    {
        _ = Draw();
        List<PenStroke> loop = made.Where(old => old.Row == last.Row - 1).SkipLast(2).ToList();
        planner.Move(new RoomMap(rooms, fire));
        _ = Draw();
        loop.Count.ShouldBeGreaterThan(3);
        loop.ShouldAllBe(old => IsRubbedOut(old));
        // The circle round the first room stays, and so does the one round the room after the loop.
        made.Except(loop).ShouldAllBe(stroke => Stroke.Holds(map, on => on.Follows(stroke.Points)));
        All(Missing()).ShouldBeEmpty();
    }

    /// <summary>
    ///     The loop and its two lines, without the circle round the room that comes after.
    /// </summary>
    private static List<Mark> Loose(Piece piece)
    {
        return piece.Marks.SkipLast(2).ToList();
    }

    private bool IsRubbedOut(PenStroke old)
    {
        return Stroke.Left(map, old.Points).Count == 0;
    }

    private static Vector2 Place(Spot room)
    {
        return new Vector2(200 + (room.Col * 150), 2000 - (room.Row * 155));
    }

    private static Ring RingOf(Spot room)
    {
        return room == boss ? new Ring(Place(room) - new Vector2(0, 150), 190, 157) : new Ring(Place(room), 51, 46);
    }

    private IReadOnlyList<Piece> Pieces()
    {
        return new Sketch(planner.Look().Plan!, RingOf, [.. rooms.Keys, .. beside]).Pieces();
    }

    private Piece OpenPiece()
    {
        return Pieces().First(piece => piece.Step.To == last);
    }

    private Redraw Missing()
    {
        return Redraw.For(Pieces(), map, made, planner.Map.Here.Row);
    }

    /// <summary>
    ///     Draws what is missing, the way the pen does.
    /// </summary>
    private IReadOnlyList<PenStroke> Draw()
    {
        Redraw redraw = Missing();
        map.AddRange(All(redraw).Select(OnMap));
        made.AddRange(redraw.Missing);
        return All(redraw);
    }

    /// <summary>
    ///     A stroke as the game keeps it, with the dot that it starts every stroke with.
    /// </summary>
    private static Stroke OnMap(PenStroke stroke)
    {
        return new Stroke(
            stroke.Erases,
            [stroke.Points[0], stroke.Points[0] + Vector2.UnitY, .. stroke.Points.Skip(1)]
        );
    }

    private static IReadOnlyList<PenStroke> All(Redraw redraw)
    {
        return [.. redraw.Rubout, .. redraw.Missing];
    }
}
