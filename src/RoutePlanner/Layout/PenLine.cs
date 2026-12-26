using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace RoutePlanner.Layout;

/// <summary>
///     One stroke a player has drawn on the map, with the pen or with the eraser.
/// </summary>
public sealed record Stroke(bool Erases, IReadOnlyList<Vector2> Points);

/// <summary>
///     The straight line between two rooms, as it is drawn.
/// </summary>
public readonly record struct PenLine(Vector2 Start, Vector2 End)
{
    /// <summary>
    ///     How far a saved stroke can move, because the game rounds the places it sends.
    /// </summary>
    private const float ROUNDING = 4;

    /// <summary>
    ///     How near the middle of an eraser stroke has to come to cut the line.
    /// </summary>
    private const float ERASER_REACH = 12;

    private const float CHECK_EVERY = 4;

    /// <summary>Leaves the rooms at both ends clear.</summary>
    /// <param name="from">The middle of the first room.</param>
    /// <param name="to">The middle of the second room.</param>
    /// <param name="leave">
    ///     The space to keep clear at the first room.
    /// </param>
    /// <param name="arrive">
    ///     The space to keep clear at the second room.
    /// </param>
    public static PenLine Between(Vector2 from, Vector2 to, float leave, float arrive)
    {
        float length = Vector2.Distance(from, to);

        if (length <= 0)
            return new PenLine(from, to);

        // Two rooms can sit closer than their pictures are wide.
        float fit = Math.Min(1, (length * 0.8f) / Math.Max(leave + arrive, 1));
        Vector2 way = (to - from) / length;
        return new PenLine(from + (way * leave * fit), to - (way * arrive * fit));
    }

    /// <summary>
    ///     Whether these strokes, oldest first, already hold this line, and no eraser has cut it since.
    /// </summary>
    public bool IsIn(IEnumerable<Stroke> strokes)
    {
        bool drawn = false;

        foreach (Stroke stroke in strokes)
            drawn = stroke.Erases ? drawn && !IsCutBy(stroke) : drawn || IsSame(stroke);

        return drawn;
    }

    private bool IsSame(Stroke stroke)
    {
        // The game starts every stroke with a dot, which adds a point.
        return stroke.Points.Count is 2 or 3
            && Vector2.Distance(stroke.Points[0], Start) <= ROUNDING
            && Vector2.Distance(stroke.Points[^1], End) <= ROUNDING;
    }

    private bool IsCutBy(Stroke eraser)
    {
        PenLine line = this;
        int checks = (int)(Vector2.Distance(Start, End) / CHECK_EVERY) + 1;
        return Enumerable
            .Range(0, checks + 1)
            .Select(check => Vector2.Lerp(line.Start, line.End, check / (float)checks))
            .Any(place => eraser.Points.Zip(eraser.Points.Skip(1)).Any(part => Distance(place, part) < ERASER_REACH));
    }

    private static float Distance(Vector2 place, (Vector2 From, Vector2 To) part)
    {
        Vector2 way = part.To - part.From;
        float square = way.LengthSquared();
        float along = square > 0 ? Math.Clamp(Vector2.Dot(place - part.From, way) / square, 0, 1) : 0;
        return Vector2.Distance(place, part.From + (way * along));
    }
}
