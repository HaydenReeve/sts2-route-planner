using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using RoutePlanner.Layout;
using RoutePlanner.Routes;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

/// <summary>
///     Tests dynamic multiplayer route-drawing offsets across solo identity, dodging, erasing,
///     stacking, latching, repair, rub-out, and loop safety.
/// </summary>
public sealed class MultiplayerOffsetTests
{
    private static readonly Spot start = new(2, 0);
    private static readonly Spot enemy = new(2, 1);
    private static readonly Spot mid = new(2, 2);
    private static readonly Spot fire = new(1, 2);
    private static readonly Spot shop = new(2, 2);
    private static readonly Spot elite = new(1, 3);
    private static readonly Spot unknown = new(2, 3);
    private static readonly Spot last = new(2, 4);
    private static readonly Spot boss = new(2, 5);

    private static readonly Spot[] open = [fire, shop, elite, unknown];
    private static readonly Spot[] beside = [new(0, 2), new(0, 3), new(3, 2), new(3, 3)];

    private static readonly Dictionary<Spot, Room> lineRooms = new[]
    {
        new Room(start, null, [enemy]), new Room(enemy, RoomKind.Monster, [mid]),
        new Room(mid, RoomKind.RestSite, [last]), new Room(last, RoomKind.Monster, [boss]),
        new Room(boss, null, []),
    }.ToDictionary(room => room.Spot);

    private static readonly Dictionary<Spot, Room> openRooms = new[]
    {
        new Room(start, null, [enemy]), new Room(enemy, RoomKind.Monster, [fire, shop]),
        new Room(fire, RoomKind.RestSite, [elite]), new Room(shop, RoomKind.Shop, [unknown]),
        new Room(elite, RoomKind.Elite, [last]), new Room(unknown, RoomKind.Unknown, [last]),
        new Room(last, RoomKind.Monster, [boss]), new Room(boss, null, []),
    }.ToDictionary(room => room.Spot);

    private static readonly Dictionary<Spot, Room> divergeRooms = new[]
    {
        new Room(start, null, [enemy]), new Room(enemy, RoomKind.Monster, [new Spot(1, 2), new Spot(3, 2)]),
        new Room(new Spot(1, 2), RoomKind.RestSite, [boss]), new Room(new Spot(3, 2), RoomKind.Shop, [boss]),
        new Room(boss, null, []),
    }.ToDictionary(room => room.Spot);

    [Fact]
    public void KeepsSoloAndClearCoOpRoomsCentred()
    {
        Plan plan = LinePlan();
        IReadOnlyList<Piece> solo = new Sketch(plan, RingOf, lineRooms.Keys).Pieces();
        IReadOnlyList<Piece> clearCoOp = new Sketch(plan, RingOf, lineRooms.Keys, true).Pieces();

        // Solo stays on the default double-circle drawing (3 strokes normal, 6 boss).
        solo[0].Marks.Count(mark => mark.From is null).ShouldBe(3);
        solo[^1].Marks.Count(mark => mark.From is null).ShouldBe(6);

        // Clear co-op uses the lighter varied wrap (2 strokes normal, 4 boss) on the centred ring.
        clearCoOp[0].Marks.Count(mark => mark.From is null).ShouldBe(2);
        clearCoOp[^1].Marks.Count(mark => mark.From is null).ShouldBe(4);
        Mark firstLine = clearCoOp[0].Marks.First(mark => mark.From is not null);
        firstLine.From.ShouldBe(RingOf(start));
        firstLine.To.ShouldBe(RingOf(enemy));
    }

    [Fact]
    public void DodgesExistingModRouteUsingInnerLaneAndOffsetLoop()
    {
        Plan plan = OpenPlan();
        IReadOnlyList<Piece> p1 = new Sketch(plan, RingOf, [.. openRooms.Keys, .. beside], true).Pieces();
        List<Stroke> p1Live
            = p1.SelectMany(piece => piece.Marks).Select(mark => OnMap(new PenStroke(0, mark.Points))).ToList();
        List<Stroke> p1Stripped = Stroke.Live(p1Live).ToList();

        IReadOnlyList<Piece> p2
            = new Sketch(plan, RingOf, [.. openRooms.Keys, .. beside], true, [], p1Stripped).Pieces();

        // The connecting line on the straight segment differs from p1's line and keeps overlap below 0.25.
        Mark p1Line = p1[0].Marks.First(mark => mark.From is not null);
        Mark p2Line = p2[0].Marks.First(mark => mark.From is not null);
        p2Line.Points.ShouldNotBe(p1Line.Points);
        Stroke.Overlap([p2Line.Points.Skip(1).SkipLast(1).ToList()], p1Stripped).ShouldBeLessThan(0.25f);

        // The open-part loop differs from p1's loop, clears adjacent rooms, and encloses open rooms.
        Piece p1Open = p1.First(piece => piece.Step.To == last);
        Piece p2Open = p2.First(piece => piece.Step.To == last);
        Loop p2Loop = p2Open.Marks.Select(mark => mark.To).OfType<Loop>().Single();
        open.ShouldAllBe(room => p2Loop.Holds(Place(room)));
        beside.ShouldAllBe(room => !p2Loop.Holds(Place(room)));
        p2Open.Marks.Where(mark => mark.From is not null).Count().ShouldBe(2);

        List<Mark> p1LoopMarks = p1Open.Marks.Skip(1).SkipLast(3).ToList();
        List<Mark> p2LoopMarks = p2Open.Marks.Skip(1).SkipLast(3).ToList();
        p2LoopMarks[0].Points.ShouldNotBe(p1LoopMarks[0].Points);
        Stroke.Overlap(p2LoopMarks.Select(mark => mark.Points).ToList(), p1Stripped).ShouldBeLessThan(0.25f);
        p2LoopMarks
            .SelectMany(mark => mark.Points)
            .ShouldAllBe(point => open.Concat(beside).All(room => Vector2.Distance(point, Place(room)) >= 45f));

        // The enemy room's circle shifts away from p1's circle.
        IReadOnlyList<Vector2> p1Circle = p1[0].Marks.Last(mark => mark.From is null).Points;
        IReadOnlyList<Vector2> p2Circle = p2[0].Marks.Last(mark => mark.From is null).Points;
        p2Circle.ShouldNotBe(p1Circle);
    }

    [Fact]
    public void PicksInnerLineLaneInsteadOfSkippingToOuterTier()
    {
        Plan plan = LinePlan();
        IReadOnlyList<Piece> p1 = new Sketch(plan, RingOf, lineRooms.Keys, true).Pieces();
        List<Stroke> p1Live = Raw(p1);

        IReadOnlyList<Piece> p2 = new Sketch(plan, RingOf, lineRooms.Keys, true, [], p1Live).Pieces();
        Mark p1Line = p1[0].Marks.First(mark => mark.From is not null);
        Mark p2Line = p2[0].Marks.First(mark => mark.From is not null);

        // Midpoint separation stays within the inner-lane bounds (more than 2, less than 18).
        float midGap = Vector2.Distance(p1Line.Points[Scribble.POINTS / 2], p2Line.Points[Scribble.POINTS / 2]);
        midGap.ShouldBeGreaterThan(2f);
        midGap.ShouldBeLessThan(18f);
    }

    [Fact]
    public void DodgesVanillaHandDrawnTeammateStrokes()
    {
        Plan plan = LinePlan();
        IReadOnlyList<Piece> basePieces = new Sketch(plan, RingOf, lineRooms.Keys, true).Pieces();
        Mark baseLine = basePieces[0].Marks.First(mark => mark.From is not null);
        // Simulate a noisy hand-drawn stroke tracing down the base line.
        List<Stroke> handDrawn =
        [
            new(false, baseLine.Points.Select((p, i) => p + new Vector2(i % 2 == 0 ? 1 : -1, 0)).ToList()),
        ];

        IReadOnlyList<Piece> dodged = new Sketch(plan, RingOf, lineRooms.Keys, true, [], handDrawn).Pieces();
        Mark dodgedLine = dodged[0].Marks.First(mark => mark.From is not null);
        dodgedLine.Points.ShouldNotBe(baseLine.Points);
        Stroke.Overlap([dodgedLine.Points.Skip(1).SkipLast(1).ToList()], handDrawn).ShouldBeLessThan(0.20f);
    }

    [Fact]
    public void TreatsFullyErasedTeammateRouteAsClear()
    {
        Plan plan = LinePlan();
        IReadOnlyList<Piece> p1 = new Sketch(plan, RingOf, lineRooms.Keys, true).Pieces();
        List<Stroke> raw = Raw(p1);
        raw.AddRange(p1.SelectMany(piece => piece.Marks).Select(mark => new Stroke(true, mark.Points)));
        IReadOnlyList<Stroke> live = Stroke.Live(raw);

        live.ShouldBeEmpty();
        IReadOnlyList<Piece> p2 = new Sketch(plan, RingOf, lineRooms.Keys, true, [], live).Pieces();
        p2
            .SelectMany(piece => piece.Marks)
            .Select(mark => mark.Points)
            .ShouldBe(p1.SelectMany(piece => piece.Marks).Select(mark => mark.Points));
    }

    [Fact]
    public void StacksFourPlayersOnTightJitteredMapWithoutClippingIcons()
    {
        // Tight column spacing (108) and row spacing (130) used for stacking stress checks.
        List<Stroke> remote = [];
        Vector2 iconNeighbour = TightPlace(mid) + new Vector2(108, 0);

        for (int player = 0; player < 4; player++)
        {
            IReadOnlyList<Piece> pieces = new Sketch(
                LinePlan(),
                TightRingOf,
                lineRooms.Keys,
                true,
                [],
                remote
            ).Pieces();
            pieces.SelectMany(piece => piece.Marks).ShouldAllBe(mark => mark.Points.Count == Scribble.POINTS);

            foreach (Piece piece in pieces)
            {
                Mark line = piece.Marks.First(mark => mark.From is not null);
                line.From!.Touches(line.Points[0]).ShouldBeTrue();
                line.To!.Touches(line.Points[^1]).ShouldBeTrue();

                Vector2 targetMiddle = TightRingOf(piece.Step.To).Middle;
                float minIcon = piece.Step.To == boss ? 110f : 33f;

                foreach (Mark circle in piece.Marks.Where(mark => mark.From is null))
                {
                    circle.Points.ShouldAllBe(point => Vector2.Distance(point, targetMiddle) > minIcon);
                    if (piece.Step.To == mid)
                        circle.Points.ShouldAllBe(point => Vector2.Distance(point, iconNeighbour) > 30f);
                }
            }

            remote.AddRange(Raw(pieces));
        }
    }

    [Fact]
    public void KeepsUncontestedDivergingEdgeCentred()
    {
        Planner p1Planner = new(new RoomMap(divergeRooms, start));
        p1Planner.Toggle(new Spot(1, 2));
        Plan p1Plan = p1Planner.Look().Plan.ShouldNotBeNull();
        IReadOnlyList<Piece> p1 = new Sketch(p1Plan, RingOf, divergeRooms.Keys, true).Pieces();
        List<Stroke> p1Live = Raw(p1);

        Planner p2Planner = new(new RoomMap(divergeRooms, start));
        p2Planner.Toggle(new Spot(3, 2));
        Plan p2Plan = p2Planner.Look().Plan.ShouldNotBeNull();
        IReadOnlyList<Piece> p2 = new Sketch(p2Plan, RingOf, divergeRooms.Keys, true, [], p1Live).Pieces();

        // The edge enemy -> (3,2) is uncontested, so it stays on lane 0 (matching Sketch's own tangents).
        Piece p2Edge = p2.First(piece => piece.Step.From == enemy && piece.Step.To == new Spot(3, 2));
        Mark actual = p2Edge.Marks.First(mark => mark.From is not null);
        Vector2 startMiddle = p2.First(piece => piece.Step.To == enemy).Marks.First(mark => mark.From is not null).From!
            .Middle;
        Vector2 bossMiddle = p2.First(piece => piece.Step.To == boss).Marks.First(mark => mark.From is not null).To!
            .Middle;
        IReadOnlyList<Vector2> lane0 = Scribble.Line(
            startMiddle,
            actual.From!,
            actual.To!,
            bossMiddle,
            (Seed(enemy) * 64) + Seed(new Spot(3, 2))
        );
        actual.Points.ShouldBe(lane0);
    }

    [Fact]
    public void LatchesDrawnOffsetRouteWhenTeammateClears()
    {
        Plan plan = LinePlan();
        IReadOnlyList<Piece> p1 = new Sketch(plan, RingOf, lineRooms.Keys, true).Pieces();
        List<Stroke> p1Live = Raw(p1);

        // Player 2 draws offset route while p1 is on the map.
        IReadOnlyList<Piece> p2Initial = new Sketch(plan, RingOf, lineRooms.Keys, true, [], p1Live).Pieces();
        List<PenStroke> made = p2Initial
            .SelectMany(piece => piece.Marks.Select(mark => new PenStroke(piece.Row, mark.Points)))
            .ToList();
        List<Stroke> own = made.Select(OnMap).ToList();

        // Teammate clears their drawings (others is now empty).
        IReadOnlyList<Piece> p2AfterClear = new Sketch(plan, RingOf, lineRooms.Keys, true, own, []).Pieces();
        Redraw redraw = Redraw.For(p2AfterClear, own, made, start.Row);
        redraw.Rubout.ShouldBeEmpty();
        redraw.Missing.ShouldBeEmpty();
        redraw.Drawn.Count.ShouldBe(p2Initial.Count);
    }

    [Fact]
    public void AttachesOutgoingLinesToLatchedStartRoomCircleAfterMoving()
    {
        Plan full = LinePlan();
        IReadOnlyList<Piece> p1 = new Sketch(full, RingOf, lineRooms.Keys, true).Pieces();
        List<Stroke> p1Live = Raw(p1);

        // Player 2 draws full offset route while at start.
        IReadOnlyList<Piece> p2Full = new Sketch(full, RingOf, lineRooms.Keys, true, [], p1Live).Pieces();
        List<Stroke> own = p2Full
            .SelectMany(piece => piece.Marks)
            .Select(mark => OnMap(new PenStroke(0, mark.Points)))
            .ToList();
        Mark p2EnemyCircle = p2Full[0].Marks.Last(mark => mark.From is null);

        // Player 2 moves to enemy; plan now starts at enemy.
        Planner moved = new(new RoomMap(lineRooms, enemy));
        moved.Toggle(last);
        Plan nextPlan = moved.Look().Plan.ShouldNotBeNull();
        IReadOnlyList<Piece> next = new Sketch(nextPlan, RingOf, lineRooms.Keys, true, own, []).Pieces();
        Mark outgoing = next[0].Marks.First(mark => mark.From is not null);
        // The outgoing line starts on the latched shifted circle round enemy. Its origin differs from RingOf(enemy).
        outgoing.From!.Middle.ShouldNotBe(RingOf(enemy).Middle);
        Vector2.Distance(outgoing.Points[0], outgoing.From.Middle).ShouldBeGreaterThan(RingOf(enemy).Down * 0.9f);
        p2EnemyCircle.Points.ShouldAllBe(point => outgoing.From.Touches(point));
    }

    [Fact]
    public void RepairsPartiallyErasedOffsetCircleInPlaceAndRubsOutCleanly()
    {
        Plan plan = LinePlan();
        IReadOnlyList<Piece> p1 = new Sketch(plan, RingOf, lineRooms.Keys, true).Pieces();
        List<Stroke> p1Live = Raw(p1);

        IReadOnlyList<Piece> p2 = new Sketch(plan, RingOf, lineRooms.Keys, true, [], p1Live).Pieces();
        List<PenStroke> made = p2
            .SelectMany(piece => piece.Marks.Select(mark => new PenStroke(piece.Row, mark.Points)))
            .ToList();
        List<Stroke> own = made.Select(OnMap).ToList();

        // Player hand-erases a short section of one offset boss-circle stroke, clear of the other strokes.
        List<Mark> bossCircle = p2[^1].Marks.Where(mark => mark.From is null).ToList();
        Mark erasedStroke = bossCircle[1];
        Vector2 clearPoint = erasedStroke
            .Points.Skip(2)
            .SkipLast(2)
            .First(point => bossCircle
                .Where(other => other != erasedStroke)
                .All(other => other.Points.All(otherPoint => Vector2.Distance(point, otherPoint) > 20f))
            );
        own.Add(new Stroke(true, [clearPoint - new Vector2(1, 0), clearPoint + new Vector2(1, 0)]));

        IReadOnlyList<Piece> refreshed = new Sketch(plan, RingOf, lineRooms.Keys, true, own, []).Pieces();
        Redraw repair = Redraw.For(refreshed, own, made, start.Row);
        // Only the cut stroke of the latched variant returns.
        repair.Missing.ShouldHaveSingleItem().Points.ShouldBe(erasedStroke.Points);

        // Simulate a save and reload: clear made, and keep own with the repaired stroke.
        own.Add(OnMap(repair.Missing[0]));
        IReadOnlyList<Piece> reloaded = new Sketch(plan, RingOf, lineRooms.Keys, true, own, []).Pieces();
        Redraw afterReload = Redraw.For(reloaded, own, [], start.Row);
        afterReload.Rubout.ShouldBeEmpty();
        afterReload.Missing.ShouldBeEmpty();

        // Full rub-out removes every offset stroke via made.
        Redraw rubout = Redraw.For([], own, made, start.Row);
        rubout.Rubout.Count(stroke => stroke.Erases).ShouldBeGreaterThanOrEqualTo(made.Count);
        own.AddRange(rubout.Rubout.Select(OnMap));
        Redraw.For([], own, made, start.Row).Rubout.ShouldBeEmpty();
    }

    private static Plan LinePlan()
    {
        Planner planner = new(new RoomMap(lineRooms, start));
        planner.Toggle(last);
        return planner.Look().Plan.ShouldNotBeNull();
    }

    private static Plan OpenPlan()
    {
        Planner planner = new(new RoomMap(openRooms, start));
        planner.Toggle(last);
        return planner.Look().Plan.ShouldNotBeNull();
    }

    private static Vector2 Place(Spot room)
    {
        return new Vector2(200 + (room.Col * 150), 2000 - (room.Row * 155));
    }

    private static Vector2 TightPlace(Spot room)
    {
        return new Vector2(200 + (room.Col * 108), 2000 - (room.Row * 130));
    }

    private static Ring RingOf(Spot room)
    {
        return room == boss ? new Ring(Place(room) - new Vector2(0, 150), 190, 157) : new Ring(Place(room), 51, 46);
    }

    private static Ring TightRingOf(Spot room)
    {
        return room == boss
            ? new Ring(TightPlace(room) - new Vector2(0, 160), 190, 157)
            : new Ring(TightPlace(room), 51, 46);
    }

    private static List<Stroke> Raw(IReadOnlyList<Piece> pieces)
    {
        return pieces.SelectMany(piece => piece.Marks).Select(mark => new Stroke(false, mark.Points)).ToList();
    }

    private static Stroke OnMap(PenStroke stroke)
    {
        return new Stroke(
            stroke.Erases,
            [stroke.Points[0], stroke.Points[0] + Vector2.UnitY, .. stroke.Points.Skip(1)]
        );
    }

    private static int Seed(Spot room)
    {
        return (room.Row * 8) + room.Col;
    }
}
