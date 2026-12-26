using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace RoutePlanner.Layout;

/// <summary>
///     One stroke a player has drawn on the map, with the pen or with the eraser.
/// </summary>
public sealed record Stroke(bool Erases, IReadOnlyList<Vector2> Points)
{
    /// <summary>
    ///     How far a saved stroke can move, because the game rounds the places it sends.
    /// </summary>
    private const float ROUNDING = 4;

    /// <summary>
    ///     How near the middle of an eraser stroke has to come to cut a stroke.
    /// </summary>
    private const float ERASER_REACH = 12;

    private const float CHECK_EVERY = 4;

    /// <summary>
    ///     The game starts every stroke with a dot, which adds a point.
    /// </summary>
    private bool IsScribble => !Erases && Points.Count is Scribble.POINTS or Scribble.POINTS + 1;

    /// <summary>
    ///     Whether this is a curve between two rooms. The rooms before and after them bend the curve, so
    ///     only its ends count.
    /// </summary>
    public bool Joins(Ring from, Ring to)
    {
        return IsScribble && from.Touches(Points[0]) && to.Touches(Points[^1]);
    }

    /// <summary>
    ///     Whether this is the same stroke as the one that has these points.
    /// </summary>
    public bool Follows(IReadOnlyList<Vector2> points)
    {
        return IsScribble
            && Points
                .TakeLast(points.Count)
                .Zip(points)
                .All(pair => Vector2.Distance(pair.First, pair.Second) <= ROUNDING);
    }

    /// <summary>
    ///     Whether these strokes, oldest first, hold the wanted one, and no eraser has cut it since.
    /// </summary>
    public static bool Holds(IEnumerable<Stroke> strokes, Func<Stroke, bool> wanted)
    {
        Stroke? found = null;

        foreach (Stroke stroke in strokes)
        {
            if (wanted(stroke))
                found = stroke;
            else if (stroke.Erases && found?.IsCutBy(stroke) == true)
                found = null;
        }

        return found is not null;
    }

    private bool IsCutBy(Stroke eraser)
    {
        return Points
            .Zip(Points.Skip(1))
            .SelectMany(part => Places(part.First, part.Second))
            .Any(place => eraser.Points.Zip(eraser.Points.Skip(1)).Any(part => Distance(place, part) < ERASER_REACH));
    }

    private static IEnumerable<Vector2> Places(Vector2 from, Vector2 to)
    {
        int checks = (int)(Vector2.Distance(from, to) / CHECK_EVERY) + 1;
        return Enumerable.Range(0, checks + 1).Select(check => Vector2.Lerp(from, to, check / (float)checks));
    }

    private static float Distance(Vector2 place, (Vector2 From, Vector2 To) part)
    {
        Vector2 way = part.To - part.From;
        float square = way.LengthSquared();
        float along = square > 0 ? Math.Clamp(Vector2.Dot(place - part.From, way) / square, 0, 1) : 0;
        return Vector2.Distance(place, part.From + (way * along));
    }
}
