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
    /// <param name="offset">
    ///     Lateral shift along the curve normal, for running parallel to another player's line.
    /// </param>
    /// <param name="variant">
    ///     Variation index. Zero keeps the default curve and sway; positive values use calmer sway and a
    ///     distinct wobble seed.
    /// </param>
    public static IReadOnlyList<Vector2> Line(
        Vector2 before,
        IShape from,
        IShape to,
        Vector2 after,
        int seed,
        float offset = 0,
        int variant = 0
    )
    {
        const int CHECKS = 200;
        List<float> clear = Enumerable
            .Range(0, CHECKS + 1)
            .Select(check => check / (float)CHECKS)
            .Where(along => !from.Holds(Shifted(along)) && !to.Holds(Shifted(along)))
            .ToList();

        if (clear.Count < 2 || (offset != 0 && (clear[0] <= 0 || clear[^1] >= 1)))
            return [];

        Random random = new(variant == 0 ? seed : seed + (variant * 53));
        (float slow, float quick) = (Turn(random), Turn(random));
        (float start, float end) = (clear[0], clear[^1]);
        float maxSway = variant == 0 ? SWAY : 4.5f;
        float sway = Math.Min(maxSway, Vector2.Distance(Shifted(start), Shifted(end)) * MOST_SWAY);
        List<Vector2> points = Enumerable.Range(0, POINTS).Select(point => Place(point / (POINTS - 1f))).ToList();
        return offset != 0 && (!from.Touches(points[0]) || !to.Touches(points[^1])) ? [] : points;

        Vector2 Curve(float along)
        {
            // A Catmull-Rom curve, which passes through the middle of both shapes.
            Vector2 way = (to.Middle - before) / 2;
            Vector2 next = (after - from.Middle) / 2;
            Vector2 gap = to.Middle - from.Middle;
            return from.Middle
                + (along * (way + (along * (((3 * gap) - (2 * way) - next) + (along * ((way + next) - (2 * gap)))))));
        }

        Vector2 Normal(float along)
        {
            Vector2 tangent = Curve(along + 0.01f) - Curve(along - 0.01f);
            return tangent.LengthSquared() < 1e-6f
                ? Vector2.Zero
                : new Vector2(-tangent.Y, tangent.X) / tangent.Length();
        }

        Vector2 Shifted(float along)
        {
            return offset == 0 ? Curve(along) : Curve(along) + (Normal(along) * offset);
        }

        Vector2 Place(float share)
        {
            float along = float.Lerp(start, end, share);
            // Both ends stay on their shapes.
            float room = Math.Min(1, 2.2f * MathF.Sin(MathF.PI * share));
            float shift = (0.75f * MathF.Sin((MathF.Tau * 1.5f * share) + slow))
                + (0.35f * MathF.Sin((MathF.Tau * 2.2f * share) + quick));
            return Curve(along) + (Normal(along) * (offset + (shift * room * sway)));
        }
    }

    /// <summary>
    ///     Returns a shifted and expanded ring for a circle variation. Zero leaves the ring unchanged so
    ///     untouched rooms stay centred.
    /// </summary>
    public static Ring Vary(Ring ring, int seed, int variant)
    {
        if (variant == 0)
            return ring;

        bool large = ring.Across > WIDEST_SMALL_RING;
        Random random = new(seed + (variant * 97));
        float baseAngle = (seed * 1.6180339f) % MathF.Tau;
        float angle = baseAngle + ((variant - 1) * (MathF.Tau / 6f));
        float shift = large ? 12f : 6.5f;
        Vector2 middle = ring.Middle + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * shift);
        float sign = variant % 2 == 1 ? 1f : -1f;
        float scale = large
            ? float.Lerp(1.02f, 1.05f, random.NextSingle())
            : float.Lerp(1.05f, 1.10f, random.NextSingle());
        float stretch = (large
                ? float.Lerp(0.015f, 0.03f, random.NextSingle())
                : float.Lerp(0.03f, 0.055f, random.NextSingle()))
            * sign;
        float minScale = large ? 1.01f : 1.02f;
        float across = Math.Max(ring.Across * minScale, ring.Across * scale * (1 + stretch));
        float down = Math.Max(ring.Down * minScale, ring.Down * scale * (1 - stretch));
        return new Ring(middle, across, down);
    }

    /// <summary>
    ///     A loose circle round a room, as strokes that each start where the last one ends. Full circles
    ///     sweep 700 to 745 degrees; light circles sweep 390 to 560 degrees to cut clutter.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<Vector2>> Circle(Ring ring, int seed, bool light = false, int variant = 0)
    {
        // A large ring needs more points to look round, and less wobble to keep its distance.
        bool large = ring.Across > WIDEST_SMALL_RING;
        float calm = large ? 0.4f : 1;
        Random random = new(variant == 0 ? seed : seed + (variant * 97));
        int strokes = light ? large ? 4 : 2 : large ? 6 : 3;
        float first = variant == 0 ? Between(-2.4f, -1.2f) : Between(-MathF.PI, MathF.PI);
        // Draw degrees before direction so variant 0 preserves the original RNG sequence.
        float degrees = light ? Between(390, 560) : Between(700, 745);
        float direction = variant == 0 ? Side(0.75f) : variant % 2 == 1 ? -1 : 1;
        float turn = degrees * (MathF.PI / 180) * direction;
        float lean = light ? Between(-0.65f, 0.65f) : Between(-0.6f, 0.6f);
        float leanSpan = light ? 0.65f : 1.2f;
        (float slow, float quick) = (Turn(random), Turn(random));
        float slowWeight = variant == 0 ? 0.0315f : Between(0.026f, 0.040f);
        float quickWeight = variant == 0 ? 0.02f : Between(0.015f, 0.026f);
        float spread = (light ? Between(0.05f, 0.10f) : Between(0.1f, 0.15f)) * Side();
        Vector2 drift = light
            ? new Vector2(Between(1.8f, 3.5f) * Side(), Between(1.8f, 3.5f) * Side())
            : new Vector2(Between(3, 5) * Side(), Between(3, 5) * Side());

        return Strokes(strokes, Place);

        Vector2 Place(float share)
        {
            float middle = share - 0.5f;
            float angle = first + (turn * share);
            float tilt = lean + (middle * leanSpan);
            float wobble = (slowWeight * MathF.Cos(angle + slow)) + (quickWeight * MathF.Cos((angle * 1.6f) + quick));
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
