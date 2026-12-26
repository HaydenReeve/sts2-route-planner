using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace RoutePlanner.Routes;

/// <summary>
///     Holds the player's picks and answers what they leave open. It reads the map it is given and
///     changes nothing else.
/// </summary>
public sealed class Planner(RoomMap map)
{
    private readonly Stack<Picks> undo = [];

    /// <summary>
    ///     Whether the last move left a kept room out of reach, and the player hasn't picked since.
    /// </summary>
    private bool lostRoom;

    public RoomMap Map { get; private set; } = map;

    public Picks Picks { get; private set; } = Picks.None;

    /// <summary>
    ///     The numbers the last pick let go of, because no route has them any more.
    /// </summary>
    public IReadOnlyList<Ask> Dropped { get; private set; } = [];

    public bool CanUndo => undo.Count > 0;

    /// <summary>
    ///     The room to step to when there is no choice left: the only one, or the next on the one route
    ///     that fits the picks. Picks that no longer hold in full may not lead where the player wants.
    ///     Flying can use up a relic, so that stays the player's choice too.
    /// </summary>
    public Spot? OnlyNext
    {
        get
        {
            Spot? next = Map.NextFrom(Map.Here) is [{ } only] ? only :
                Dropped.Count == 0
                && !lostRoom
                && Look() is
                {
                    IsOneRoute: true,
                } view ? view.Fitting[0].Rooms[1] : null;

            return next is
                    { } spot
                && Map.HasLine(new Step(Map.Here, spot))
                    ? spot
                    : null;
        }
    }

    public RouteView Look()
    {
        return new RouteView(Map, Picks);
    }

    public RouteView LookAt(Ask hovered)
    {
        return new RouteView(Map, Picks.With(hovered));
    }

    public RouteView LookAt(Spot hovered)
    {
        return new RouteView(Map, Picks, hovered);
    }

    /// <summary>
    ///     Asks for a number, or lets go of it when it is already asked for.
    /// </summary>
    public void Toggle(Ask ask)
    {
        Change(Picks.CountOf(ask.Kind) == ask.Count ? Picks with { Asks = Picks.Asks.Remove(ask) } : Picks.With(ask));
    }

    /// <summary>
    ///     Keeps a room, or lets go of it. Older pins that can't share a route with it go.
    /// </summary>
    public void Toggle(Spot room)
    {
        Pin pin = new(room);

        if (Picks.Pins.Contains(pin))
            Change(Picks with { Pins = Picks.Pins.Remove(pin) });
        else if (Map.IsAhead(room))
            Change(Picks with { Pins = Keep(pin) });
    }

    /// <summary>
    ///     Takes a turn-off, and asks for the campfires and elites its tag promised.
    /// </summary>
    public void Take(Step exit, Route route)
    {
        Change(
            new Picks(
                [new Ask(RoomKind.RestSite, route[RoomKind.RestSite]), new Ask(RoomKind.Elite, route[RoomKind.Elite])],
                Picks.Pins.RemoveAll(pin => !pin.Holds(route)).Add(new Pin(exit.To, exit.From))
            )
        );
    }

    public void Undo()
    {
        if (undo.TryPop(out Picks? before))
            (Picks, Dropped, lostRoom) = (before, [], false);
    }

    public void Clear()
    {
        if (Picks.Any)
            Change(Picks.None);
    }

    /// <summary>
    ///     Follows the player into another room. A number asked for counts the rooms ahead, so the room
    ///     they enter comes off it.
    /// </summary>
    public void Move(RoomMap map)
    {
        bool moved = map.Here != Map.Here;
        Map = map;

        if (moved)
        {
            undo.Clear();

            if (map.KindOf(map.Here) is
                    { } kind
                && Picks.CountOf(kind) is > 0 and
                    { } count)
                Picks = Picks.With(new Ask(kind, count - 1));
        }

        IReadOnlyList<Ask> before = Dropped;
        ImmutableList<Pin> ahead = Picks.Pins.RemoveAll(pin => pin.Room == map.Here);
        Picks = Picks with { Pins = [.. RouteView.Usable(map, Picks with { Pins = ahead })] };
        lostRoom = Picks.Pins.Count < ahead.Count || (!moved && lostRoom);
        DropWhatNoRouteHas();

        // Opening the map reads the run again, and the player may not have seen this yet.
        if (!moved && Dropped.Count == 0)
            Dropped = before;
    }

    private void Change(Picks picks)
    {
        undo.Push(Picks);
        (Picks, lostRoom) = (picks, false);
        DropWhatNoRouteHas();
    }

    private void DropWhatNoRouteHas()
    {
        Picks kept = Picks with { Asks = [] };
        List<Ask> dropped = [];

        foreach (Ask ask in Picks.Asks)
        {
            Picks more = kept.With(ask);

            if (RouteView.AnyFits(Map, more))
                kept = more;
            else
                dropped.Add(ask);
        }

        (Picks, Dropped) = (kept, dropped);
    }

    private ImmutableList<Pin> Keep(Pin pin)
    {
        List<Pin> kept = [pin];

        foreach (Pin older in Picks.Pins.Reverse())
        {
            if (Map.Routes.Any(route => older.Holds(route) && kept.All(other => other.Holds(route))))
                kept.Add(older);
        }

        kept.Reverse();
        return [.. kept];
    }
}
