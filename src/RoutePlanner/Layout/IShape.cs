using System.Numerics;

namespace RoutePlanner.Layout;

/// <summary>
///     A closed line that the pen draws, and that a line of the route can end on.
/// </summary>
public interface IShape
{
    /// <summary>Where a line that ends here aims.</summary>
    Vector2 Middle { get; }

    /// <summary>Whether a place is inside.</summary>
    bool Holds(Vector2 place);

    /// <summary>
    ///     Whether a line that ends at this place ends on this shape.
    /// </summary>
    bool Touches(Vector2 place);
}
