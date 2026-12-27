using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace RoutePlanner.Layout;

/// <summary>
///     One sticker on the map, as the strokes that the pen draws for it.
/// </summary>
public sealed class Stamp
{
    /// <summary>The strokes to draw, in order.</summary>
    public IReadOnlyList<PenStroke> Strokes { get; }

    /// <param name="drawing">
    ///     The strokes of the picture, measured from its middle.
    /// </param>
    /// <param name="middle">The place of its middle on the map.</param>
    public Stamp(IEnumerable<IReadOnlyList<Vector2>> drawing, Vector2 middle)
    {
        Strokes = drawing.Select(stroke => new PenStroke(0, stroke.Select(place => place + middle).ToList())).ToList();
    }

    /// <summary>
    ///     The eraser's strokes for all that is left of the sticker. They follow its own strokes and no
    ///     others.
    /// </summary>
    /// <param name="onMap">The player's own strokes, oldest first.</param>
    public IReadOnlyList<PenStroke> RubOut(IReadOnlyList<Stroke> onMap)
    {
        return Strokes
            .SelectMany(stroke => Stroke.Left(onMap, stroke.Points))
            .Select(part => new PenStroke(0, part, true))
            .ToList();
    }
}
