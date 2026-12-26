using System.Collections.Generic;
using System.Linq;

using RoutePlanner.Routes;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

/// <summary>
///     What the design page has no answer for: walking the route, free travel, and maps with too many
///     routes. The small map forks once, into a campfire then an elite, or a shop then an enemy.
/// </summary>
public sealed class PlannerTests
{
    private static readonly Spot start = new(1, 0);
    private static readonly Spot fire = new(0, 1);
    private static readonly Spot shop = new(2, 1);
    private static readonly Spot elite = new(0, 2);
    private static readonly Spot enemy = new(2, 2);
    private static readonly Spot boss = new(1, 3);

    private static readonly Dictionary<Spot, Room> rooms = new[]
    {
        new Room(start, null, [fire, shop]), new Room(fire, RoomKind.RestSite, [elite]),
        new Room(shop, RoomKind.Shop, [enemy]), new Room(elite, RoomKind.Elite, [boss]),
        new Room(enemy, RoomKind.Monster, [boss]), new Room(boss, null, []),
    }.ToDictionary(room => room.Spot);

    [Fact]
    public void AnAskedRoomComesOffTheNumberOnceYouEnterIt()
    {
        Planner planner = new(new RoomMap(rooms, start));
        planner.Toggle(new Ask(RoomKind.RestSite, 1));
        planner.Toggle(new Ask(RoomKind.Elite, 1));

        planner.Move(new RoomMap(rooms, fire));

        planner.Picks.CountOf(RoomKind.RestSite).ShouldBe(0);
        planner.Picks.CountOf(RoomKind.Elite).ShouldBe(1);
        planner.Dropped.ShouldBeEmpty();
        planner.Look().Fitting.Count.ShouldBe(1);
    }

    [Fact]
    public void LeavingThePlannedRouteDropsOnlyWhatNoRouteHas()
    {
        Planner planner = new(new RoomMap(rooms, start));
        planner.Toggle(new Ask(RoomKind.Elite, 1));

        planner.Move(new RoomMap(rooms, shop));

        planner.Dropped.ShouldBe([new Ask(RoomKind.Elite, 1)]);
        planner.Picks.Any.ShouldBeFalse();
    }

    [Fact]
    public void SaysWhatItDroppedUntilYouMoveOn()
    {
        Planner planner = new(new RoomMap(rooms, start));
        planner.Toggle(new Ask(RoomKind.Elite, 1));
        planner.Move(new RoomMap(rooms, shop));

        planner.Move(new RoomMap(rooms, shop));
        planner.Dropped.ShouldBe([new Ask(RoomKind.Elite, 1)]);

        planner.Move(new RoomMap(rooms, enemy));
        planner.Dropped.ShouldBeEmpty();
    }

    [Fact]
    public void LetsGoOfAKeptRoomOnceYouEnterIt()
    {
        Planner planner = new(new RoomMap(rooms, start));
        planner.Toggle(fire);

        planner.Move(new RoomMap(rooms, fire));

        planner.Picks.Any.ShouldBeFalse();
    }

    [Fact]
    public void FreeTravelReachesRoomsNoLineLeadsToAndLocksNothing()
    {
        RoomMap map = new(rooms, fire, [elite, enemy], true);

        RouteView view = new Planner(map).LookAt(new Ask(RoomKind.Elite, 1));

        map.Routes.Count.ShouldBe(2);
        view.Lit.ShouldContain(new Step(fire, elite));
        view.Locks.ShouldBeEmpty();
        view.Exits.Keys.ShouldBe([new Step(fire, enemy)]);
    }

    [Fact]
    public void ListsNoRoutesOnAMapWithTooMany()
    {
        // Two rooms on each of 14 floors, with every room joined to both above it, gives 16,384 routes.
        Dictionary<Spot, Room> wide = [];

        for (int row = 0; row <= 14; row++)
        {
            Spot[] next = row == 14 ? [] : [new Spot(0, row + 1), new Spot(1, row + 1)];
            wide[new Spot(0, row)] = new Room(new Spot(0, row), RoomKind.Monster, next);
            wide[new Spot(1, row)] = new Room(new Spot(1, row), RoomKind.Monster, next);
        }

        RoomMap map = new(wide, new Spot(0, 0));

        map.TooManyRoutes.ShouldBeTrue();
        new Planner(map).Look().Fitting.ShouldBeEmpty();
    }

    [Fact]
    public void KeepsOnlyRoomsAhead()
    {
        Planner planner = new(new RoomMap(rooms, fire));

        planner.Toggle(fire);
        planner.Toggle(shop);
        planner.Picks.Any.ShouldBeFalse();

        planner.Toggle(elite);
        planner.Picks.Pins.ShouldBe([new Pin(elite)]);
    }

    [Fact]
    public void KnowsTheNextRoomOnlyWhenThereIsNoChoice()
    {
        Planner planner = new(new RoomMap(rooms, start));
        planner.OnlyNext.ShouldBeNull();

        planner.Toggle(new Ask(RoomKind.Elite, 1));
        planner.OnlyNext.ShouldBe(fire);

        // One line leads on from here, whatever is picked.
        planner.Move(new RoomMap(rooms, shop));
        planner.Picks.Any.ShouldBeFalse();
        planner.OnlyNext.ShouldBe(enemy);

        planner.Move(new RoomMap(rooms, enemy));
        planner.OnlyNext.ShouldBe(boss);
        planner.Move(new RoomMap(rooms, boss));
        planner.OnlyNext.ShouldBeNull();
    }

    [Fact]
    public void KnowsTheNextRoomOnlyWhereALineLeads()
    {
        Planner planner = new(new RoomMap(rooms, fire, [elite, enemy], true));
        planner.OnlyNext.ShouldBeNull();

        planner.Toggle(elite);
        planner.OnlyNext.ShouldBe(elite);

        planner.Toggle(enemy);
        planner.Look().IsOneRoute.ShouldBeTrue();
        planner.OnlyNext.ShouldBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KnowsNoNextRoomAfterTheMoveBreaksThePlan(bool keepsRoom)
    {
        Dictionary<Spot, Room> twoForks = new(rooms) { [shop] = new Room(shop, RoomKind.Shop, [elite, enemy]) };
        Planner planner = new(new RoomMap(twoForks, start));
        planner.Toggle(new Ask(RoomKind.Monster, 0));

        if (keepsRoom)
            planner.Toggle(fire);
        else
            planner.Toggle(new Ask(RoomKind.RestSite, 1));

        planner.OnlyNext.ShouldBe(fire);
        planner.Move(new RoomMap(twoForks, shop));
        planner.Look().IsOneRoute.ShouldBeTrue();
        planner.OnlyNext.ShouldBeNull();

        planner.Move(new RoomMap(twoForks, shop));
        planner.OnlyNext.ShouldBeNull();

        planner.Toggle(new Ask(RoomKind.Elite, 1));
        planner.OnlyNext.ShouldBe(elite);
    }

    [Fact]
    public void UndoBringsBackWhatClearTookAway()
    {
        Planner planner = new(new RoomMap(rooms, start));
        planner.Toggle(new Ask(RoomKind.Elite, 1));
        planner.Clear();

        planner.Undo();

        planner.Picks.CountOf(RoomKind.Elite).ShouldBe(1);
    }
}
