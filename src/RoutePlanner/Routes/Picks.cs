using System.Collections.Immutable;
using System.Linq;

namespace RoutePlanner.Routes;

/// <summary>
///     How many rooms of one type the player asked for.
/// </summary>
public readonly record struct Ask(RoomKind Kind, int Count);

/// <summary>
///     A room the route must pass. With <see cref="From"/>, it must also arrive from that room.
/// </summary>
public readonly record struct Pin(Spot Room, Spot? From = null)
{
    internal bool Holds(Route route)
    {
        return route.Rooms.Contains(Room)
            && (From is not
                    { } from
                || route.Rooms.Contains(from));
    }
}

/// <summary>
///     Everything the player has picked, oldest first.
/// </summary>
public sealed record Picks(ImmutableList<Ask> Asks, ImmutableList<Pin> Pins)
{
    public static Picks None { get; } = new([], []);

    public bool Any => Asks.Count + Pins.Count > 0;

    public int? CountOf(RoomKind kind)
    {
        return Asks.Where(ask => ask.Kind == kind).Select(ask => (int?)ask.Count).FirstOrDefault();
    }

    /// <summary>
    ///     Changes the number asked for, and keeps its place in the order.
    /// </summary>
    internal Picks With(Ask ask)
    {
        int index = Asks.FindIndex(old => old.Kind == ask.Kind);
        return this with { Asks = index < 0 ? Asks.Add(ask) : Asks.SetItem(index, ask) };
    }
}
