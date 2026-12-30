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
        return Find(strokes, stroke => stroke.Follows(points)) is not var (_, erasers) ? [] : Parts(points, erasers);
    }

    /// <summary>
    ///     The surviving drawing segments from one player's strokes, oldest first.
    /// </summary>
    public static IReadOnlyList<Stroke> Live(IReadOnlyList<Stroke> strokes)
    {
        List<Stroke> live = [];

        for (int i = 0; i < strokes.Count; i++)
        {
            Stroke stroke = strokes[i];

            if (stroke.Erases || stroke.Points.Count < 2)
                continue;

            List<Stroke> erasers = strokes.Skip(i + 1).Where(later => later.Erases && later.Nears(stroke)).ToList();

            if (erasers.Count == 0)
                live.Add(stroke);
            else
                // Filter before projecting so one surviving sample cannot become a zero-length stroke.
                live.AddRange(Parts(stroke.Points, erasers, 2).Select(part => new Stroke(false, part)));
        }

        return live;
    }

    /// <summary>
    ///     Scores how near a candidate polyline runs to existing strokes, from 0 (clear) to 1 (on top),
    ///     using quadratic falloff within <paramref name="clearance"/>.
    /// </summary>
    public static float Overlap(
        IReadOnlyList<IReadOnlyList<Vector2>> candidate,
        IReadOnlyList<Stroke> others,
        float clearance = 10f
    )
    {
        if (others.Count == 0 || clearance <= 0)
            return 0;

        Vector2 min = new(float.PositiveInfinity);
        Vector2 max = new(float.NegativeInfinity);

        foreach (Vector2 place in candidate.SelectMany(stroke => stroke))
        {
            min = Vector2.Min(min, place);
            max = Vector2.Max(max, place);
        }

        if (min.X > max.X)
            return 0;

        Vector2 pad = new(clearance);
        Vector2 low = min - pad;
        Vector2 high = max + pad;
        List<Stroke> nearby = others.Where(other => other.Points.Count >= 2 && other.Intersects(low, high)).ToList();

        if (nearby.Count == 0)
            return 0;

        const float MAX_STEP = 16f;
        float total = 0;
        int samples = 0;

        foreach (IReadOnlyList<Vector2> stroke in candidate.Where(stroke => stroke.Count > 0))
        {
            foreach ((Vector2 place, _) in Places(stroke, MAX_STEP))
                Score(place);
        }

        return samples > 0 ? total / samples : 0;

        void Score(Vector2 place)
        {
            float best = clearance;
            Vector2 pLow = place - pad;
            Vector2 pHigh = place + pad;

            foreach (Stroke other in nearby)
            {
                if (!other.Intersects(pLow, pHigh))
                    continue;

                for (int j = 0; j < other.Points.Count - 1; j++)
                {
                    float distance = Distance(place, (other.Points[j], other.Points[j + 1]));

                    if (distance < best)
                        best = distance;
                }
            }

            if (best < clearance)
            {
                float ratio = (clearance - best) / clearance;
                total += ratio * ratio;
            }

            samples++;
        }
    }

    private static List<IReadOnlyList<Vector2>> Parts(
        IReadOnlyList<Vector2> points,
        IReadOnlyList<Stroke> erasers,
        int minCount = 1
    )
    {
        List<List<(Vector2 Place, bool IsPoint)>> parts = [[]];

        foreach ((Vector2 Place, bool IsPoint) place in Places(points))
        {
            if (!IsGone(place.Place, erasers))
                parts[^1].Add(place);
            else if (parts[^1].Count > 0)
                parts.Add([]);
        }

        return parts
            .Where(part => part.Count >= minCount)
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
        return Intersects(other.least - new Vector2(ERASER_REACH), other.most + new Vector2(ERASER_REACH));
    }

    private bool Intersects(Vector2 low, Vector2 high)
    {
        Vector2 nearest = Vector2.Max(least, low);
        Vector2 furthest = Vector2.Min(most, high);
        return nearest.X <= furthest.X && nearest.Y <= furthest.Y;
    }

    /// <summary>
    ///     Places all along a line, and whether each is one of the line's own points.
    /// </summary>
    private static IEnumerable<(Vector2 Place, bool IsPoint)> Places(
        IReadOnlyList<Vector2> points,
        float step = CHECK_EVERY
    )
    {
        foreach ((Vector2 from, Vector2 to) in points.Zip(points.Skip(1)))
        {
            int checks = (int)(Vector2.Distance(from, to) / step) + 1;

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
