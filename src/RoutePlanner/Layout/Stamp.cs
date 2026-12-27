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
    ///     The eraser's strokes for all that is left of the sticker, which follow its own strokes and no
    ///     others. The eraser is wide and can cut other marks too. The pen's strokes after it bring those
    ///     back.
    /// </summary>
    /// <param name="onMap">The player's own strokes, oldest first.</param>
    public IReadOnlyList<PenStroke> RubOut(IReadOnlyList<Stroke> onMap)
    {
        List<Stroke> erasers = Strokes
            .SelectMany(stroke => Stroke.Left(onMap, stroke.Points))
            .Select(part => new Stroke(true, part))
            .ToList();
        IEnumerable<IReadOnlyList<Vector2>> cut = onMap
            .Where((stroke, at) => !stroke.Erases
                && erasers.Any(eraser => eraser.Nears(stroke))
                && !Strokes.Any(own => stroke.Follows(own.Points))
                && !onMap.Skip(at + 1).Any(later => later.Follows(WithoutDot(stroke)))
            )
            .SelectMany(stroke => Stroke.Left(onMap, WithoutDot(stroke)))
            .Where(part => Stroke.IsCut(part, erasers))
            .SelectMany(part => Scribble.Cut([.. part]));
        return
        [
            .. erasers.Select(eraser => new PenStroke(0, eraser.Points, true)),
            .. cut.Select(part => new PenStroke(0, part)),
        ];
    }

    /// <summary>
    ///     The points of a stroke on the map. The game starts every stroke with a dot, which adds a second
    ///     point a little lower.
    /// </summary>
    private static IReadOnlyList<Vector2> WithoutDot(Stroke stroke)
    {
        return stroke.Points.Count > 2 ? [stroke.Points[0], .. stroke.Points.Skip(2)] : stroke.Points;
    }
}
