using System;
using System.Collections.Generic;
using System.Linq;

namespace RoutePlanner.Routes;

/// <summary>
///     The room types a player plans for. Every other room is left uncounted.
/// </summary>
public enum RoomKind
{
    RestSite,
    Elite,
    Shop,
    Unknown,
    Monster,
}

/// <summary>
///     A direction on the act map, with the boss at the top.
/// </summary>
public enum Push
{
    /// <summary>Towards the boss.</summary>
    Up,

    /// <summary>Back towards the player.</summary>
    Down,

    /// <summary>To the left in the same row.</summary>
    Left,

    /// <summary>To the right in the same row.</summary>
    Right,
}

/// <summary>Where a room sits on the act map.</summary>
public readonly record struct Spot(int Col, int Row);

/// <summary>One line between two rooms.</summary>
public readonly record struct Step(Spot From, Spot To);

/// <summary>
///     One room, and the rooms its lines lead to.
/// </summary>
public sealed record Room(Spot Spot, RoomKind? Kind, IReadOnlyList<Spot> Next);

/// <summary>
///     One way from the player's room to the end of the act.
/// </summary>
public sealed class Route
{
    private readonly int[] counts = new int[5];

    /// <summary>
    ///     The player's room first. It isn't counted, because it is already behind them.
    /// </summary>
    public IReadOnlyList<Spot> Rooms { get; }

    public int this[RoomKind kind] => counts[(int)kind];

    public IEnumerable<Step> Steps => Rooms.Zip(Rooms.Skip(1), (from, to) => new Step(from, to));

    internal Route(IReadOnlyList<Room> rooms)
    {
        Rooms = rooms.Select(room => room.Spot).ToList();

        foreach (Room room in rooms.Skip(1))
        {
            if (room.Kind is
                { } kind)
                counts[(int)kind]++;
        }
    }
}

/// <summary>
///     The rooms of one act and where the player stands on them.
/// </summary>
public sealed class RoomMap
{
    /// <summary>
    ///     The act maps measured so far start with 1,153 routes at most.
    /// </summary>
    private const int MOST_ROUTES = 5000;

    private readonly IReadOnlySet<Spot> ahead;
    private readonly IReadOnlyList<Spot> reachable;

    private readonly IReadOnlyDictionary<Spot, Room> rooms;

    public Spot Here { get; }

    /// <summary>
    ///     The player can step to a room that no line leads to. Routes then cover each room they can step
    ///     to next, and follow the lines from there.
    /// </summary>
    public bool FreeTravel { get; }

    /// <summary>
    ///     Every route ahead, or nothing when the map has too many to list.
    /// </summary>
    public IReadOnlyList<Route> Routes { get; }

    public bool TooManyRoutes { get; }

    /// <summary>Every line of the act, walked or not.</summary>
    public IEnumerable<Step> Steps =>
        rooms.Values.SelectMany(room => room.Next.Select(next => new Step(room.Spot, next)));

    public RoomMap(
        IReadOnlyDictionary<Spot, Room> rooms,
        Spot here,
        IReadOnlyList<Spot>? reachable = null,
        bool freeTravel = false
    )
    {
        this.rooms = rooms;
        this.reachable = reachable ?? rooms[here].Next;
        Here = here;
        FreeTravel = freeTravel;

        TooManyRoutes = CountRoutes(here, []) > MOST_ROUTES;
        List<Route> found = [];

        if (!TooManyRoutes)
            Follow([rooms[here]], found);

        Routes = found;
        ahead = found.SelectMany(route => route.Rooms).Where(room => room != here).ToHashSet();
    }

    public RoomKind? KindOf(Spot spot)
    {
        return rooms[spot].Kind;
    }

    /// <summary>
    ///     Whether a route ahead passes this room. The room the player stands in is behind them.
    /// </summary>
    public bool IsAhead(Spot spot)
    {
        return ahead.Contains(spot);
    }

    public IReadOnlyList<Spot> NextFrom(Spot spot)
    {
        return spot == Here ? reachable : rooms[spot].Next;
    }

    /// <summary>
    ///     The room that a push leads to: the one in the closest column that a route ahead passes. Down
    ///     also leads back to the player's own room.
    /// </summary>
    /// <param name="from">The room to start from.</param>
    /// <param name="push">The direction.</param>
    /// <param name="lit">
    ///     The rooms that fit the picks. Up and down try these first, and left and right ignore them.
    /// </param>
    public Spot? Beside(Spot from, Push push, IReadOnlySet<Spot> lit)
    {
        bool onLines = push is Push.Up or Push.Down;
        IEnumerable<Spot> found = push switch
        {
            Push.Up => NextFrom(from).Where(IsAhead),
            Push.Down => ahead.Append(Here).Where(room => NextFrom(room).Contains(from)),
            Push.Left => ahead.Where(room => room.Row == from.Row && room.Col < from.Col),
            _ => ahead.Where(room => room.Row == from.Row && room.Col > from.Col),
        };
        return found
            .OrderBy(room => onLines && !lit.Contains(room))
            .ThenBy(room => Math.Abs(room.Col - from.Col))
            .ThenBy(room => room.Col)
            .Select(room => (Spot?)room)
            .FirstOrDefault();
    }

    /// <summary>
    ///     Whether the map draws this step, so taking it needs no free travel.
    /// </summary>
    internal bool HasLine(Step step)
    {
        return rooms[step.From].Next.Contains(step.To);
    }

    /// <summary>
    ///     The rooms from this one to the end of the act, or null while a fork is still ahead.
    /// </summary>
    internal IReadOnlyList<Spot>? OnlyWayFrom(Spot spot)
    {
        List<Spot> way = [spot];

        while (NextFrom(spot) is
               {
                   Count: > 0,
               } next)
        {
            if (next.Count > 1)
                return null;

            spot = next[0];
            way.Add(spot);
        }

        return way;
    }

    private long CountRoutes(Spot spot, Dictionary<Spot, long> known)
    {
        if (known.TryGetValue(spot, out long count))
            return count;

        IReadOnlyList<Spot> next = NextFrom(spot);
        return known[spot] = next.Count == 0 ? 1 : next.Sum(room => CountRoutes(room, known));
    }

    private void Follow(List<Room> way, List<Route> found)
    {
        IReadOnlyList<Spot> next = NextFrom(way[^1].Spot);

        if (next.Count == 0)
            found.Add(new Route(way));

        foreach (Spot spot in next)
        {
            way.Add(rooms[spot]);
            Follow(way, found);
            way.RemoveAt(way.Count - 1);
        }
    }
}
