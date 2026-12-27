using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using RoutePlanner.Routes;

namespace RoutePlanner.Layout;

/// <summary>One stroke for the pen or the eraser.</summary>
/// <param name="Row">
///     The last row from which the player still has some of it ahead.
/// </param>
/// <param name="Points">The places it goes through.</param>
/// <param name="Erases">Whether it is for the eraser.</param>
public sealed record PenStroke(int Row, IReadOnlyList<Vector2> Points, bool Erases = false);

/// <summary>
///     What has to change on the map before it shows a plan and no older one.
/// </summary>
/// <param name="Rubout">The eraser's strokes, then the repairs.</param>
/// <param name="Missing">The strokes that the plan still needs.</param>
/// <param name="Drawn">
///     The steps of the plan that are on the map in full.
/// </param>
public sealed record Redraw(IReadOnlyList<PenStroke> Rubout, IReadOnlyList<PenStroke> Missing, IReadOnlySet<Step> Drawn)
{
    /// <param name="plan">
    ///     The pieces that the map should show. Without any, the older plans still have to go.
    /// </param>
    /// <param name="onMap">
    ///     The player's own strokes, oldest first. The map itself knows about strokes from a saved run,
    ///     the eraser, and the button that clears them all.
    /// </param>
    /// <param name="made">
    ///     Every stroke that the pen remembers drawing on this map. The eraser follows these and no
    ///     others.
    /// </param>
    /// <param name="here">
    ///     The player's row. A piece that ends behind them or at their room stays, because it shows the
    ///     way they came.
    /// </param>
    public static Redraw For(
        IReadOnlyList<Piece> plan,
        IReadOnlyList<Stroke> onMap,
        IReadOnlyList<PenStroke> made,
        int here
    )
    {
        List<Mark> wanted = plan.SelectMany(piece => piece.Marks).ToList();
        List<PenStroke> gone = made
            .Where(old => old.Row >= here && !wanted.Any(mark => mark.Is(new Stroke(false, old.Points))))
            .ToList();
        List<PenStroke> erasers = gone
            .SelectMany(old => Stroke.Left(onMap, old.Points).Select(part => new PenStroke(old.Row, part, true)))
            .ToList();
        // The eraser also cuts a mark that stays where it crosses a stroke that goes.
        List<PenStroke> rubout =
        [
            .. erasers, .. Repair.For(onMap, erasers, stroke => gone.Any(old => stroke.Follows(old.Points))),
        ];
        List<Stroke> after = [.. onMap, .. rubout.Select(stroke => new Stroke(stroke.Erases, stroke.Points))];
        List<(Piece Piece, List<PenStroke> Strokes)> missing = plan
            .Select(piece => (piece,
                piece
                    .Marks.Where(mark => !Stroke.Holds(after, mark.Is))
                    .Select(mark => new PenStroke(piece.Row, mark.Points))
                    .ToList())
            )
            .ToList();
        return new Redraw(
            rubout,
            missing.SelectMany(piece => piece.Strokes).ToList(),
            missing.Where(piece => piece.Strokes.Count == 0).Select(piece => piece.Piece.Step).ToHashSet()
        );
    }
}
