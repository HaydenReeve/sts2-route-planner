using System;
using System.Numerics;

namespace RoutePlanner.Layout;

/// <summary>
///     The straight line between two rooms, as the planner draws it.
/// </summary>
public readonly record struct RoomLine(Vector2 Start, Vector2 End)
{
    /// <summary>Leaves the rooms at both ends clear.</summary>
    /// <param name="from">The middle of the first room.</param>
    /// <param name="to">The middle of the second room.</param>
    /// <param name="leave">
    ///     The space to keep clear at the first room.
    /// </param>
    /// <param name="arrive">
    ///     The space to keep clear at the second room.
    /// </param>
    public static RoomLine Between(Vector2 from, Vector2 to, float leave, float arrive)
    {
        float length = Vector2.Distance(from, to);

        if (length <= 0)
            return new RoomLine(from, to);

        // Two rooms can sit closer than their pictures are wide.
        float fit = Math.Min(1, (length * 0.8f) / Math.Max(leave + arrive, 1));
        Vector2 way = (to - from) / length;
        return new RoomLine(from + (way * leave * fit), to - (way * arrive * fit));
    }
}
