using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

using RoutePlanner.Routes;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

/// <summary>
///     Where the right stick leads. The small map starts with three rooms to choose from. A fourth
///     room in their row has no line leading to it.
/// </summary>
public sealed class BesideTests
{
    private static readonly Spot start = new(2, 0);
    private static readonly Spot left = new(0, 1);
    private static readonly Spot middle = new(2, 1);
    private static readonly Spot right = new(5, 1);
    private static readonly Spot alone = new(3, 1);
    private static readonly Spot top = new(1, 2);
    private static readonly Spot far = new(4, 2);
    private static readonly Spot boss = new(2, 3);

    private static readonly IReadOnlySet<Spot> nothing = new HashSet<Spot>();

    private static readonly Dictionary<Spot, Room> rooms = new[]
    {
        new Room(start, null, [left, middle, right]), new Room(left, RoomKind.Shop, [top]),
        new Room(middle, RoomKind.Monster, [top]), new Room(right, RoomKind.Elite, [boss]),
        new Room(alone, RoomKind.Monster, [boss]), new Room(top, RoomKind.RestSite, [boss]),
        new Room(boss, null, []),
    }.ToDictionary(room => room.Spot);

    private readonly RoomMap map = new(rooms, start);

    [Fact]
    public void GoesUpAndDownToTheNearestRoomOnALine()
    {
        map.Beside(start, Push.Up, nothing).ShouldBe(middle);
        map.Beside(top, Push.Up, nothing).ShouldBe(boss);
        map.Beside(boss, Push.Up, nothing).ShouldBeNull();

        // Both rooms under the top one are a column away. The left one comes first.
        map.Beside(top, Push.Down, nothing).ShouldBe(left);
        map.Beside(middle, Push.Down, nothing).ShouldBe(start);
        map.Beside(start, Push.Down, nothing).ShouldBeNull();
    }

    [Fact]
    public void PrefersTheLitRoomsOnALine()
    {
        map.Beside(start, Push.Up, new HashSet<Spot> { right }).ShouldBe(right);
        map.Beside(top, Push.Down, new HashSet<Spot> { middle }).ShouldBe(middle);
    }

    [Fact]
    public void GoesSidewaysPastRoomsThatNoRouteReaches()
    {
        map.Beside(middle, Push.Right, nothing).ShouldBe(right);
        map.Beside(right, Push.Left, nothing).ShouldBe(middle);
        map.Beside(right, Push.Left, new HashSet<Spot> { left }).ShouldBe(middle);
        map.Beside(right, Push.Right, nothing).ShouldBeNull();
        map.Beside(left, Push.Left, nothing).ShouldBeNull();
    }

    [Fact]
    public void FreeTravelReachesRoomsThatNoLineLeadsTo()
    {
        RoomMap flying = new(
            new Dictionary<Spot, Room>(rooms) { [far] = new(far, RoomKind.Shop, [boss]) },
            left,
            [top, far],
            true
        );

        flying.Beside(left, Push.Up, nothing).ShouldBe(top);
        flying.Beside(top, Push.Right, nothing).ShouldBe(far);
        flying.Beside(far, Push.Down, nothing).ShouldBe(left);
    }

    [Fact]
    public void ReachesEveryRoomAheadOnRealMaps()
    {
        using JsonDocument page = PageTests.OpenRecording();

        foreach (JsonElement its in page.RootElement.EnumerateArray())
        {
            RoomMap act = PageTests.Read(its.GetProperty("nodes"));
            HashSet<Spot> seen = [act.Here];
            Queue<Spot> waiting = new(seen);

            while (waiting.TryDequeue(out Spot at))
            {
                foreach (Push push in Enum.GetValues<Push>())
                {
                    if (act.Beside(at, push, nothing) is
                            { } next
                        && seen.Add(next))
                        waiting.Enqueue(next);
                }
            }

            seen.ShouldBe(act.Routes.SelectMany(route => route.Rooms).Distinct(), true);
        }
    }
}
