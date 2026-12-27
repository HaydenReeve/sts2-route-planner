using System;
using System.Collections.Generic;
using System.Linq;

namespace RoutePlanner.Routes;

/// <summary>
///     The first line of a stretch where the elites ahead can no longer be avoided.
/// </summary>
public readonly record struct Lock(Step Step, int Elites);

/// <summary>
///     What the map and the legend show for one set of picks.
/// </summary>
public sealed class RouteView
{
    private readonly Dictionary<RoomKind, IReadOnlySet<int>> open = [];

    /// <summary>The routes that fit the picks.</summary>
    public IReadOnlyList<Route> Fitting { get; }

    /// <summary>
    ///     Whether the picks leave one route, and it is lit.
    /// </summary>
    public bool IsOneRoute => Lit.Count > 0 && Fitting.Count == 1;

    /// <summary>
    ///     The lines of every fitting route. Empty until something is picked.
    /// </summary>
    public IReadOnlySet<Step> Lit { get; } = new HashSet<Step>();

    /// <summary>The rooms the lit lines touch.</summary>
    public IReadOnlySet<Spot> LitRooms { get; } = new HashSet<Spot>();

    /// <summary>
    ///     What the pen can draw of the lit routes. There is none while they split too often.
    /// </summary>
    public Plan? Plan { get; }

    /// <summary>
    ///     The turn-offs to a route with fewer elites than any that fits, and the route each one leads to.
    /// </summary>
    public IReadOnlyDictionary<Step, Route> Exits { get; } = new Dictionary<Step, Route>();

    public IReadOnlyList<Lock> Locks { get; } = [];

    /// <summary>
    ///     The lines from each lock to the end of the act.
    /// </summary>
    public IReadOnlySet<Step> Locked { get; } = new HashSet<Step>();

    /// <summary>
    ///     Whether elites come as a surprise. Once the player asks for a number of them, nothing warns.
    /// </summary>
    public bool WarnsOfElites { get; }

    internal RouteView(RoomMap map, Picks picks, Spot? hoveredRoom = null)
    {
        WarnsOfElites = picks.CountOf(RoomKind.Elite) is null;
        List<Route> pool = Pinned(map, picks).ToList();

        foreach (RoomKind kind in Enum.GetValues<RoomKind>())
            open[kind] = pool.Where(route => Fits(route, picks, kind)).Select(route => route[kind]).ToHashSet();

        List<Route> fitting = pool.Where(route => Fits(route, picks)).ToList();

        if (hoveredRoom is
                { } hovered
            && fitting.Any(route => route.Rooms.Contains(hovered)))
            _ = fitting.RemoveAll(route => !route.Rooms.Contains(hovered));

        Fitting = fitting;

        if (fitting.Count == 0 || (!picks.Any && hoveredRoom is null))
            return;

        HashSet<Step> lit = fitting.SelectMany(route => route.Steps).ToHashSet();
        Lit = lit;
        LitRooms = lit.SelectMany(step => new[] { step.From, step.To }).ToHashSet();
        Plan = Plan.Of(fitting, lit);
        Exits = FindExits(map, lit, fitting.Min(route => route[RoomKind.Elite]));

        // With free travel, a player can leave any stretch.
        if (map.FreeTravel || !WarnsOfElites)
            return;

        HashSet<Step> locked = [];
        List<Lock> locks = [];

        foreach (Step step in lit)
        {
            if (step.From != map.Here && map.NextFrom(step.From).Count < 2)
                continue;

            if (map.OnlyWayFrom(step.To) is not
                { } way)
                continue;

            int elites = way.Count(spot => map.KindOf(spot) == RoomKind.Elite);

            if (elites == 0)
                continue;

            locks.Add(new Lock(step, elites));
            _ = locked.Add(step);
            locked.UnionWith(way.Zip(way.Skip(1), (from, to) => new Step(from, to)));
        }

        Locks = locks;
        Locked = locked;
    }

    /// <summary>
    ///     The counts of one type that still fit every other pick.
    /// </summary>
    public IReadOnlySet<int> Open(RoomKind kind)
    {
        return open[kind];
    }

    public (int Least, int Most) Range(RoomKind kind)
    {
        return Fitting.Count == 0 ? (0, 0) : (Fitting.Min(route => route[kind]), Fitting.Max(route => route[kind]));
    }

    internal static bool AnyFits(RoomMap map, Picks picks)
    {
        return Pinned(map, picks).Any(route => Fits(route, picks));
    }

    /// <summary>
    ///     A pin stops counting once no route ahead can pass it.
    /// </summary>
    internal static IReadOnlyList<Pin> Usable(RoomMap map, Picks picks)
    {
        return picks.Pins.Where(pin => map.Routes.Any(pin.Holds)).ToList();
    }

    private static IEnumerable<Route> Pinned(RoomMap map, Picks picks)
    {
        IReadOnlyList<Pin> pins = Usable(map, picks);
        return map.Routes.Where(route => pins.All(pin => pin.Holds(route)));
    }

    private static bool Fits(Route route, Picks picks, RoomKind? except = null)
    {
        return picks.Asks.All(ask => ask.Kind == except || route[ask.Kind] == ask.Count);
    }

    private static Dictionary<Step, Route> FindExits(RoomMap map, HashSet<Step> lit, int fewestElites)
    {
        Dictionary<Step, Route> exits = [];

        foreach (Route route in map.Routes)
        {
            Step? exit = route.Steps.Where(line => !lit.Contains(line)).Select(line => (Step?)line).FirstOrDefault();

            if (exit is
                    { } step
                && (!exits.TryGetValue(step, out Route? best) || Rank(route).CompareTo(Rank(best)) < 0))
                exits[step] = route;
        }

        return exits
            .Where(exit => exit.Value[RoomKind.Elite] < fewestElites)
            .ToDictionary(exit => exit.Key, exit => exit.Value);
    }

    /// <summary>
    ///     One tag stands for every route past a turn-off: fewest elites, then most campfires, then most
    ///     shops.
    /// </summary>
    private static (int, int, int) Rank(Route route)
    {
        return (route[RoomKind.Elite], -route[RoomKind.RestSite], -route[RoomKind.Shop]);
    }
}
