using System.Collections.Generic;
using System.Linq;

using RoutePlanner.Routes;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

/// <summary>
///     What the recording leaves out: walking the route, free travel, and maps with too many routes.
///     The small map forks once, into a campfire then an elite, or a shop then an enemy.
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

    /// <summary>
    ///     The shop leads to both second rooms here.
    /// </summary>
    private static readonly Dictionary<Spot, Room> twoForks = new(rooms)
    {
        [shop] = new Room(shop, RoomKind.Shop, [elite, enemy]),
    };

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
    public void TheOnlyLineAheadLeavesNoChoice()
    {
        Planner planner = new(new RoomMap(rooms, start));
        planner.OnlyNext().ShouldBeNull();

        planner.Move(new RoomMap(rooms, shop));
        planner.OnlyNext().ShouldBe(enemy);
        planner.Move(new RoomMap(rooms, enemy));
        planner.OnlyNext().ShouldBe(boss);
        planner.Move(new RoomMap(rooms, boss));
        planner.OnlyNext().ShouldBeNull();
    }

    [Fact]
    public void AtAForkTheOneFittingRouteLeads()
    {
        AtSecondFork(new Ask(RoomKind.Elite, 1)).OnlyNext().ShouldBe(elite);
    }

    [Fact]
    public void AtAForkTwoFittingRoutesLeadNowhere()
    {
        Planner planner = AtSecondFork(new Ask(RoomKind.RestSite, 0));

        planner.Look().Fitting.Count.ShouldBe(2);
        planner.OnlyNext().ShouldBeNull();
    }

    /// <summary>
    ///     The planner lets go of a pick that no route has, which leaves both ways open.
    /// </summary>
    [Fact]
    public void AtAForkAPickThatNoRouteFitsLeadsNowhere()
    {
        Planner planner = new(new RoomMap(twoForks, shop));
        planner.Toggle(new Ask(RoomKind.RestSite, 1));
        planner.Dropped.ShouldNotBeEmpty();

        planner.IsUnsettled = false;

        planner.OnlyNext().ShouldBeNull();
    }

    /// <summary>
    ///     Pressing Auto settles the plan, and a later pick or vote for another room unsettles it.
    /// </summary>
    [Fact]
    public void SettlingFollowsAPickMadeAtThisFork()
    {
        Planner planner = new(new RoomMap(twoForks, shop));
        planner.Toggle(new Ask(RoomKind.Elite, 1));
        planner.OnlyNext().ShouldBeNull();

        planner.IsUnsettled = false;
        planner.OnlyNext().ShouldBe(elite);

        planner.Move(planner.Map);
        planner.OnlyNext().ShouldBe(elite);

        planner.Toggle(new Ask(RoomKind.Monster, 0));
        planner.Look().Fitting.Count.ShouldBe(1);
        planner.OnlyNext().ShouldBeNull();
    }

    /// <summary>
    ///     A pick can be a slip or the first of several, and a move can't be taken back.
    /// </summary>
    [Fact]
    public void ANewPickLeavesThisForkToThePlayer()
    {
        Planner planner = AtSecondFork(new Ask(RoomKind.Elite, 1));

        planner.Clear();
        planner.Undo();
        planner.Look().Fitting.Count.ShouldBe(1);
        planner.OnlyNext().ShouldBeNull();

        planner.Toggle(new Ask(RoomKind.Monster, 0));
        planner.OnlyNext().ShouldBeNull();

        planner.Move(planner.Map);
        planner.OnlyNext().ShouldBeNull();
    }

    /// <summary>
    ///     Entering an act's first room settles the plan and leaves picked numbers unchanged, because no
    ///     route counts that room.
    /// </summary>
    [Fact]
    public void EnteringTheFirstRoomSettlesThePlan()
    {
        Dictionary<Spot, Room> fightFirst = new(rooms) { [start] = new Room(start, RoomKind.Monster, [fire, shop]) };
        RoomMap map = new(fightFirst, start);
        Planner planner = new(map);
        planner.Toggle(new Ask(RoomKind.Monster, 1));
        planner.OnlyNext().ShouldBeNull();

        planner.Move(map, true);

        planner.OnlyNext().ShouldBe(shop);
        planner.Picks.CountOf(RoomKind.Monster).ShouldBe(1);
    }

    [Fact]
    public void ABrokenPlanLeadsNowhere()
    {
        Planner lostNumber = AtSecondFork(new Ask(RoomKind.Monster, 0), new Ask(RoomKind.RestSite, 1));
        lostNumber.Look().Fitting.Count.ShouldBe(1);
        lostNumber.OnlyNext().ShouldBeNull();
        lostNumber.Move(lostNumber.Map);
        lostNumber.OnlyNext().ShouldBeNull();
        lostNumber.IsUnsettled = false;
        lostNumber.Move(lostNumber.Map);
        lostNumber.OnlyNext().ShouldBe(elite);
        lostNumber.Dropped.ShouldNotBeEmpty();

        Planner lostRoom = new(new RoomMap(twoForks, start));
        lostRoom.Toggle(new Ask(RoomKind.Monster, 0));
        lostRoom.Toggle(fire);
        lostRoom.Move(new RoomMap(twoForks, shop));
        lostRoom.Look().Fitting.Count.ShouldBe(1);
        lostRoom.OnlyNext().ShouldBeNull();
    }

    /// <summary>
    ///     From the campfire, a line leads to the elite, and only flying leads to the enemy.
    /// </summary>
    [Fact]
    public void FlyingStaysThePlayersChoice()
    {
        new Planner(new RoomMap(rooms, fire, [elite], true)).OnlyNext().ShouldBe(elite);
        new Planner(new RoomMap(rooms, fire, [enemy], true)).OnlyNext().ShouldBeNull();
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

    /// <summary>
    ///     Walks from the start into the shop, with these numbers asked for on the way.
    /// </summary>
    private static Planner AtSecondFork(params Ask[] asks)
    {
        Planner planner = new(new RoomMap(twoForks, start));

        foreach (Ask ask in asks)
            planner.Toggle(ask);

        planner.Move(new RoomMap(twoForks, shop));
        return planner;
    }
}
