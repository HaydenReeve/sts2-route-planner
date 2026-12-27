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
    ///     The corners of the box round the stroke, kept because a map can hold hundreds of strokes.
    /// </summary>
    private readonly Vector2 least = Points.Aggregate(Vector2.Min);

    private readonly Vector2 most = Points.Aggregate(Vector2.Max);

    /// <summary>
    ///     Whether this is a curve between two shapes. The rooms before and after them bend the curve, so
    ///     only its ends count.
    /// </summary>
    public bool Joins(IShape from, IShape to)
    {
        return HasPoints(Scribble.POINTS) && from.Touches(Points[0]) && to.Touches(Points[^1]);
    }

    /// <summary>
    ///     Whether this is the same stroke as the one that has these points.
    /// </summary>
    public bool Follows(IReadOnlyList<Vector2> points)
    {
        return HasPoints(points.Count)
            && Points
                .TakeLast(points.Count)
                .Zip(points)
                .All(pair => Vector2.Distance(pair.First, pair.Second) <= ROUNDING);
    }

    /// <summary>
    ///     Whether these strokes, oldest first, hold the wanted one, and no eraser has cut it since.
    /// </summary>
    public static bool Holds(IReadOnlyList<Stroke> strokes, Func<Stroke, bool> wanted)
    {
        return Find(strokes, wanted) is var (found, erasers) && !IsCut(found.Points, erasers);
    }

    /// <summary>
    ///     The parts of the stroke with these points that are still on the map. An eraser that follows
    ///     them stays out of the gaps, where the player may have drawn something else.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<Vector2>> Left(
        IReadOnlyList<Stroke> strokes,
        IReadOnlyList<Vector2> points
    )
    {
        if (Find(strokes, stroke => stroke.Follows(points)) is not var (_, erasers))
            return [];

        List<List<(Vector2 Place, bool IsPoint)>> parts = [[]];

        foreach ((Vector2 Place, bool IsPoint) place in Places(points))
        {
            if (!IsGone(place.Place, erasers))
                parts[^1].Add(place);
            else if (parts[^1].Count > 0)
                parts.Add([]);
        }

        return parts
            .Where(part => part.Count > 0)
            .Select(IReadOnlyList<Vector2> (part) =>
                [
                    part[0].Place,
                    .. part.Skip(1).SkipLast(1).Where(place => place.IsPoint).Select(place => place.Place),
                    part[^1].Place,
                ]
            )
            .ToList();
    }

    /// <summary>
    ///     Whether one of these erasers cuts the line through these points.
    /// </summary>
    public static bool IsCut(IReadOnlyList<Vector2> points, IReadOnlyList<Stroke> erasers)
    {
        return Places(points).Any(place => IsGone(place.Place, erasers));
    }

    /// <summary>
    ///     The last of these strokes that is the wanted one, and the erasers that came near it since.
    /// </summary>
    private static (Stroke Found, IReadOnlyList<Stroke> Erasers)? Find(
        IReadOnlyList<Stroke> strokes,
        Func<Stroke, bool> wanted
    )
    {
        for (int i = strokes.Count - 1; i >= 0; i--)
        {
            if (wanted(strokes[i]))
            {
                return (strokes[i],
                    strokes.Skip(i + 1).Where(later => later.Erases && later.Nears(strokes[i])).ToList());
            }
        }

        return null;
    }

    /// <summary>
    ///     Whether the pen went through this many places. The game starts every stroke with a dot, which
    ///     adds one.
    /// </summary>
    private bool HasPoints(int count)
    {
        return !Erases && (Points.Count == count || Points.Count == count + 1);
    }

    private static bool IsGone(Vector2 place, IReadOnlyList<Stroke> erasers)
    {
        return erasers.Any(eraser =>
            eraser.Points.Zip(eraser.Points.Skip(1)).Any(part => Distance(place, part) < ERASER_REACH)
        );
    }

    /// <summary>
    ///     A quick look at whether the two could meet.
    /// </summary>
    public bool Nears(Stroke other)
    {
        Vector2 nearest = Vector2.Max(least - new Vector2(ERASER_REACH), other.least);
        Vector2 furthest = Vector2.Min(most + new Vector2(ERASER_REACH), other.most);
        return nearest.X <= furthest.X && nearest.Y <= furthest.Y;
    }

    /// <summary>
    ///     Places all along a line, and whether each is one of the line's own points.
    /// </summary>
    private static IEnumerable<(Vector2 Place, bool IsPoint)> Places(IReadOnlyList<Vector2> points)
    {
        foreach ((Vector2 from, Vector2 to) in points.Zip(points.Skip(1)))
        {
            int checks = (int)(Vector2.Distance(from, to) / CHECK_EVERY) + 1;

            for (int check = 0; check < checks; check++)
                yield return (Vector2.Lerp(from, to, check / (float)checks), check == 0);
        }

        yield return (points[^1], true);
    }

    private static float Distance(Vector2 place, (Vector2 From, Vector2 To) part)
    {
        Vector2 way = part.To - part.From;
        float square = way.LengthSquared();
        float along = square > 0 ? Math.Clamp(Vector2.Dot(place - part.From, way) / square, 0, 1) : 0;
        return Vector2.Distance(place, part.From + (way * along));
    }
}
