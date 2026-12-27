using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace RoutePlanner.Stickers;

/// <summary>
///     Turns lines of pixels into lines of places, with few enough places for the pen.
/// </summary>
internal static class Lines
{
    /// <summary>
    ///     Follows thin lines from end to end, and keeps going straight where they cross.
    /// </summary>
    public static List<List<Vector2>> Trace(Mask thin)
    {
        HashSet<(int X, int Y)> left = [.. thin.Pixels];
        List<List<Vector2>> lines = [];

        // The ends come first, so a line isn't started in its middle.
        foreach ((int X, int Y) start in left.OrderBy(pixel => Near(pixel).Count() != 1).ToList())
        {
            if (!left.Contains(start))
                continue;

            List<(int X, int Y)> line = Walk(start);

            if (Near(start).Any())
                line = [.. Enumerable.Reverse(Walk(start)).SkipLast(1), .. line];

            List<Vector2> places = line.Select(pixel => new Vector2(pixel.X, pixel.Y)).ToList();

            if (places.Count > 2 && Vector2.Distance(places[0], places[^1]) < 2.9f)
                places.Add(places[0]);

            lines.Add(places);
        }

        return lines;

        List<(int X, int Y)> Walk((int X, int Y) from)
        {
            List<(int X, int Y)> line = [from];
            _ = left.Remove(from);

            while (Near(line[^1]).ToList() is
                   {
                       Count: > 0,
                   } next)
            {
                (int X, int Y) here = line[^1];
                (int X, int Y) before = line[Math.Max(line.Count - 3, 0)];
                Vector2 way = new(here.X - before.X, here.Y - before.Y);
                (int X, int Y) best = next.MaxBy(pixel => Along(way, new Vector2(pixel.X - here.X, pixel.Y - here.Y)));
                line.Add(best);
                _ = left.Remove(best);
            }

            return line;
        }

        IEnumerable<(int X, int Y)> Near((int X, int Y) pixel)
        {
            (int X, int Y)[] sides = [(0, 1), (1, 0), (0, -1), (-1, 0), (1, 1), (1, -1), (-1, -1), (-1, 1)];
            return sides.Select(side => (pixel.X + side.X, pixel.Y + side.Y)).Where(left.Contains);
        }

        static float Along(Vector2 way, Vector2 next)
        {
            return Vector2.Dot(way, next) / next.Length();
        }
    }

    public static float Length(IReadOnlyList<Vector2> line)
    {
        return line.Zip(line.Skip(1), Vector2.Distance).Sum();
    }

    /// <summary>
    ///     Evens out the steps between pixels. A line that ends where it starts stays closed.
    /// </summary>
    public static List<Vector2> Smooth(List<Vector2> line, int times)
    {
        if (line.Count < 5)
            return line;

        bool closed = line[0] == line[^1];

        for (int i = 0; i < times; i++)
        {
            List<Vector2> from = line;
            line = from
                .Select((place, at) => at > 0 && at < from.Count - 1 ? (from[at - 1] + (2 * place) + from[at + 1]) / 4 :
                    closed ? (from[^2] + (2 * place) + from[1]) / 4 : place
                )
                .ToList();
        }

        return line;
    }

    /// <summary>
    ///     Leaves out every place that a straight line comes near enough to, with the method of Douglas
    ///     and Peucker.
    /// </summary>
    public static List<Vector2> Simplify(List<Vector2> line, float near)
    {
        if (line.Count < 3)
            return line;

        (Vector2 from, Vector2 to) = (line[0], line[^1]);
        int furthest = Enumerable.Range(0, line.Count).MaxBy(at => Off(line[at]));
        return Off(line[furthest]) <= near
            ? [from, to]
            :
            [
                .. Simplify(line.GetRange(0, furthest + 1), near).SkipLast(1),
                .. Simplify(line.GetRange(furthest, line.Count - furthest), near),
            ];

        float Off(Vector2 place)
        {
            (Vector2 way, Vector2 mine) = (to - from, place - from);
            float length = way.Length();
            return length > 0.001f ? Math.Abs((way.X * mine.Y) - (way.Y * mine.X)) / length : mine.Length();
        }
    }
}
