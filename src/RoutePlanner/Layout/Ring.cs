using System;
using System.Numerics;

namespace RoutePlanner.Layout;

/// <summary>
///     The space round one room that the pen keeps clear, and circles.
/// </summary>
/// <param name="Middle">The middle of the room.</param>
/// <param name="Across">Half its width.</param>
/// <param name="Down">Half its height.</param>
public readonly record struct Ring(Vector2 Middle, float Across, float Down) : IShape
{
    /// <summary>
    ///     How far off the ring a line can end and still belong to the room.
    /// </summary>
    private const float SLACK = 0.15f;

    public bool Holds(Vector2 place)
    {
        return Reach(place) < 1;
    }

    public bool Touches(Vector2 place)
    {
        return Math.Abs(Reach(place) - 1) <= SLACK;
    }

    /// <summary>
    ///     How far out a place is. 1 is on the ring.
    /// </summary>
    private float Reach(Vector2 place)
    {
        return ((place - Middle) / new Vector2(Across, Down)).Length();
    }
}
