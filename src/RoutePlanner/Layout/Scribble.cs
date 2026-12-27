using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace RoutePlanner.Layout;

/// <summary>
///     Works out the pen strokes that look drawn by hand: a wobbly curve between two rooms, two loose
///     circles round a room, and one loose loop round several. The same seed always gives the same
///     stroke.
/// </summary>
public static class Scribble
{
    /// <summary>
    ///     One stroke of this many points, with its end, fills one of the game's messages. A lost message
    ///     then costs one whole stroke.
    /// </summary>
    public const int POINTS = 14;

    /// <summary>
    ///     How far the line sways to each side, and the most of its length that may be.
    /// </summary>
    private const float SWAY = 8;

    private const float MOST_SWAY = 0.09f;

    private const float WIDEST_SMALL_RING = 100;

    /// <summary>
    ///     How far apart the places on a loop are, at most.
    /// </summary>
    private const float LOOP_SPACING = 32;

    /// <summary>
    ///     A curve from the edge of one shape to the edge of the next. It has no points when the shapes
    ///     leave no space between them.
    /// </summary>
    /// <param name="before">
    ///     The place before the first shape, which bends the curve.
    /// </param>
    /// <param name="from">The first shape.</param>
    /// <param name="to">The second shape.</param>
    /// <param name="after">
    ///     The place after the second shape, which bends the curve.
    /// </param>
    /// <param name="seed">Belongs to these two shapes.</param>
    public static IReadOnlyList<Vector2> Line(Vector2 before, IShape from, IShape to, Vector2 after, int seed)
    {
        const int CHECKS = 200;
        List<float> clear = Enumerable
            .Range(0, CHECKS + 1)
            .Select(check => check / (float)CHECKS)
            .Where(along => !from.Holds(Curve(along)) && !to.Holds(Curve(along)))
            .ToList();

        if (clear.Count < 2)
            return [];

        Random random = new(seed);
        (float slow, float quick) = (Turn(random), Turn(random));
        (float start, float end) = (clear[0], clear[^1]);
        float sway = Math.Min(SWAY, Vector2.Distance(Curve(start), Curve(end)) * MOST_SWAY);
        return Enumerable.Range(0, POINTS).Select(point => Place(point / (POINTS - 1f))).ToList();

        Vector2 Curve(float along)
        {
            // A Catmull-Rom curve, which passes through the middle of both shapes.
            Vector2 way = (to.Middle - before) / 2;
            Vector2 next = (after - from.Middle) / 2;
            Vector2 gap = to.Middle - from.Middle;
            return from.Middle
                + (along * (way + (along * (((3 * gap) - (2 * way) - next) + (along * ((way + next) - (2 * gap)))))));
        }

        Vector2 Place(float share)
        {
            float along = float.Lerp(start, end, share);
            Vector2 way = Vector2.Normalize(Curve(along + 0.01f) - Curve(along - 0.01f));
            // Both ends stay on their shapes.
            float room = Math.Min(1, 2.2f * MathF.Sin(MathF.PI * share));
            float shift = (0.75f * MathF.Sin((MathF.Tau * 1.5f * share) + slow))
                + (0.35f * MathF.Sin((MathF.Tau * 2.2f * share) + quick));
            return Curve(along) + (new Vector2(-way.Y, way.X) * shift * room * sway);
        }
    }

    /// <summary>
    ///     A loose double circle round a room, as strokes that each start where the last one ends.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<Vector2>> Circle(Ring ring, int seed)
    {
        Random random = new(seed);
        // A large ring needs more points to look round, and less wobble to keep its distance.
        bool large = ring.Across > WIDEST_SMALL_RING;
        int strokes = large ? 6 : 3;
        float calm = large ? 0.4f : 1;

        float first = Between(-2.4f, -1.2f);
        float turn = Between(700, 745) * (MathF.PI / 180) * Side(0.75f);
        float lean = Between(-0.6f, 0.6f);
        (float slow, float quick) = (Turn(random), Turn(random));
        float spread = Between(0.1f, 0.15f) * Side();
        Vector2 drift = new(Between(3, 5) * Side(), Between(3, 5) * Side());

        return Strokes(strokes, Place);

        Vector2 Place(float share)
        {
            float middle = share - 0.5f;
            float angle = first + (turn * share);
            float tilt = lean + (middle * 1.2f);
            float wobble = (0.0315f * MathF.Cos(angle + slow)) + (0.02f * MathF.Cos((angle * 1.6f) + quick));
            float size = 1 + (wobble * calm) + (spread * middle);
            Vector2 flat = new(ring.Across * MathF.Cos(angle - tilt), ring.Down * MathF.Sin(angle - tilt));
            return ring.Middle
                + Vector2.Transform(flat * size, Matrix3x2.CreateRotation(large ? 0 : tilt))
                + (drift * middle * 2);
        }

        float Between(float least, float most)
        {
            return float.Lerp(least, most, random.NextSingle());
        }

        float Side(float chance = 0.5f)
        {
            return random.NextSingle() < chance ? 1 : -1;
        }
    }

    /// <summary>
    ///     One loose loop along an outline, as strokes that each start where the last one ends. It ends a
    ///     little past its start.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<Vector2>> Round(Loop loop, int seed)
    {
        const float OVERLAP = 70;
        const float SPREAD = 10;
        const float WOBBLE = 3;
        const float WAVES = 5;

        Random random = new(seed);
        float turns = 1 + (OVERLAP / loop.Length);
        float first = random.NextSingle();
        float slow = Turn(random);
        float side = random.NextSingle() < 0.5f ? 1 : -1;
        return Strokes((int)MathF.Ceiling((loop.Length + OVERLAP) / (LOOP_SPACING * (POINTS - 1))), Place);

        Vector2 Place(float share)
        {
            (Vector2 place, Vector2 way) = loop.At(first + (turns * share));
            return place
                + (way * ((SPREAD * side * (share - 0.5f)) + (WOBBLE * MathF.Sin((MathF.Tau * WAVES * share) + slow))));
        }
    }

    /// <summary>
    ///     Cuts a line into strokes. Each one starts where the last one ended, which keeps the line whole.
    /// </summary>
    public static IEnumerable<List<Vector2>> Cut(List<Vector2> line)
    {
        for (int at = 0; at < line.Count - 1; at += POINTS - 1)
            yield return line.GetRange(at, Math.Min(POINTS, line.Count - at));
    }

    private static List<List<Vector2>> Strokes(int count, Func<float, Vector2> place)
    {
        int last = count * (POINTS - 1);
        List<Vector2> places = Enumerable.Range(0, last + 1).Select(point => place(point / (float)last)).ToList();
        return Cut(places).ToList();
    }

    private static float Turn(Random random)
    {
        return random.NextSingle() * MathF.Tau;
    }
}
