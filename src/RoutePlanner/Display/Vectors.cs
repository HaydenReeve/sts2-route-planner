using Godot;

using Numerics = System.Numerics;

namespace RoutePlanner.Display;

/// <summary>
///     Carries places between Godot and the layout code, which runs without Godot.
/// </summary>
internal static class Vectors
{
    public static Numerics.Vector2 ToLayout(this Vector2 place)
    {
        return new Numerics.Vector2(place.X, place.Y);
    }

    public static Vector2 ToGodot(this Numerics.Vector2 place)
    {
        return new Vector2(place.X, place.Y);
    }
}
