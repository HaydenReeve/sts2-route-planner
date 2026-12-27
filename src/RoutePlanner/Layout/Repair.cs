using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace RoutePlanner.Layout;

/// <summary>
///     Brings back the marks that the eraser cuts on its way along the mod's own lines.
/// </summary>
public static class Repair
{
    /// <summary>
    ///     The pen's strokes that bring back each mark that these erasers will cut. A gap from an older
    ///     eraser stays a gap.
    /// </summary>
    /// <param name="onMap">The player's own strokes, oldest first.</param>
    /// <param name="erasers">The erasers on their way.</param>
    /// <param name="isOwn">
    ///     Whether a stroke is one that the mod drew and looks after by itself.
    /// </param>
    public static IEnumerable<PenStroke> For(
        IReadOnlyList<Stroke> onMap,
        IEnumerable<PenStroke> erasers,
        Func<Stroke, bool> isOwn
    )
    {
        List<Stroke> cuts = erasers.Select(eraser => new Stroke(true, eraser.Points)).ToList();
        return onMap
            .Where((stroke, at) => !stroke.Erases
                && cuts.Any(cut => cut.Nears(stroke))
                && !isOwn(stroke)
                && !onMap.Skip(at + 1).Any(later => later.Follows(WithoutDot(stroke)))
            )
            .SelectMany(stroke => Stroke.Left(onMap, WithoutDot(stroke)))
            .Where(part => Stroke.IsCut(part, cuts))
            .SelectMany(part => Scribble.Cut([.. part]))
            .Select(part => new PenStroke(0, part));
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
