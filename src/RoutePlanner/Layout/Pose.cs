using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace RoutePlanner.Layout;

/// <summary>
///     How a sticker lies on the map: how far it is turned, and whether it is a mirror image.
/// </summary>
/// <param name="Turns">
///     How many steps of 15° it is turned clockwise.
/// </param>
/// <param name="IsFlipped">
///     Whether left and right change places before the turn.
/// </param>
public readonly record struct Pose(int Turns, bool IsFlipped)
{
    private const int FULL_TURN = 24;

    /// <summary>
    ///     Turns the sticker clockwise by this many steps, or back when the number is negative.
    /// </summary>
    public Pose Turn(int by)
    {
        return this with { Turns = (Turns + by) % FULL_TURN };
    }

    /// <summary>
    ///     Mirrors the sticker as the player sees it, so a sticker that leans left then leans right.
    /// </summary>
    public Pose Flip()
    {
        return new Pose(-Turns, !IsFlipped);
    }

    /// <summary>
    ///     Lays out the strokes of a picture, measured from its middle.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<Vector2>> Lay(IReadOnlyList<IReadOnlyList<Vector2>> drawing)
    {
        // A positive angle turns clockwise here, because the map's y axis points down.
        Matrix3x2 way = Matrix3x2.CreateScale(IsFlipped ? -1 : 1, 1)
            * Matrix3x2.CreateRotation((float.Tau * Turns) / FULL_TURN);
        return drawing
            .Select(IReadOnlyList<Vector2> (stroke) => stroke.Select(place => Vector2.Transform(place, way)).ToList())
            .ToList();
    }
}
