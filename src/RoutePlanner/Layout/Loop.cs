using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace RoutePlanner.Layout;

/// <summary>
///     The outline round a part of the map where several routes are still open.
/// </summary>
/// <param name="Middle">Where a line that ends here aims.</param>
/// <param name="Outline">
///     The outline, whose last place meets its first.
/// </param>
public sealed record Loop(Vector2 Middle, IReadOnlyList<Vector2> Outline) : IShape
{
    /// <summary>
    ///     How far the outline keeps from the rooms inside. The next room beside them is about twice as
    ///     far away, so it stays outside.
    /// </summary>
    private const float DISTANCE = 80;

    /// <summary>
    ///     The least distance it keeps from any room on either side of it when first built, or from
    ///     outside rooms when offset.
    /// </summary>
    private const float CLEAR = 60;

    /// <summary>
    ///     The target distance an offset loop clears from uncircled rooms inside it before outside-room
    ///     clearance and smoothing run.
    /// </summary>
    private const float INSIDE_CLEAR = 48;

    /// <summary>
    ///     The space between two places on the outline.
    /// </summary>
    private const float SPACING = 10;

    /// <summary>
    ///     How far off the outline a line can end and still belong to it.
    /// </summary>
    private const float SLACK = 14;

    /// <summary>How long the outline is.</summary>
    public float Length => Sides().Sum(side => Vector2.Distance(side.From, side.To));

    /// <inheritdoc/>
    public bool Holds(Vector2 place)
    {
        bool inside = false;

        foreach ((Vector2 from, Vector2 to) in Sides())
        {
            if ((from.Y > place.Y) != (to.Y > place.Y)
                && place.X < from.X + ((to.X - from.X) * ((place.Y - from.Y) / (to.Y - from.Y))))
                inside = !inside;
        }

        return inside;
    }

    /// <inheritdoc/>
    public bool Touches(Vector2 place)
    {
        return Outline.Any(mine => Vector2.Distance(mine, place) <= SLACK);
    }

    /// <summary>
    ///     Follows the outermost rooms of each row, so that it bends round the rooms beside them.
    /// </summary>
    /// <param name="rows">
    ///     The rooms of each row, from the bottom of the map to the top.
    /// </param>
    /// <param name="others">
    ///     The rooms that belong outside. One between two rooms of a row still ends up inside.
    /// </param>
    public static Loop Round(IReadOnlyList<IReadOnlyList<Vector2>> rows, IReadOnlyList<Vector2> others)
    {
        List<Vector2> left = rows.Select(row => row.MinBy(room => room.X)).ToList();
        List<Vector2> right = rows.Select(row => row.MaxBy(room => room.X)).ToList();
        const float CORNER = 0.7f;

        List<Vector2> corners =
        [
            .. left.Select(room => Beside(room, -1, 0)), Beside(left[^1], -CORNER, -CORNER),
            Beside(left[^1], 0, -1), Beside(right[^1], 0, -1), Beside(right[^1], CORNER, -CORNER),
            .. Enumerable.Reverse(right).Select(room => Beside(room, 1, 0)), Beside(right[0], CORNER, CORNER),
            Beside(right[0], 0, 1), Beside(left[0], 0, 1), Beside(left[0], -CORNER, CORNER),
        ];
        List<Vector2> rounded = Smooth(Spread(corners), 5);
        return new Loop(Vector2.Zero, Smooth(Clear(rounded, [.. rows.SelectMany(row => row), .. others], CLEAR), 2));

        static Vector2 Beside(Vector2 room, float across, float down)
        {
            return room + (new Vector2(across, down) * DISTANCE);
        }
    }

    /// <summary>
    ///     Shifts the outline outward (positive) or inward (negative) along its normal. It keeps clear of
    ///     the rooms on both sides.
    /// </summary>
    public Loop Offset(float distance, IReadOnlyList<Vector2> inside, IReadOnlyList<Vector2> outside)
    {
        int count = Outline.Count;
        List<Vector2> shifted = new(count);

        for (int i = 0; i < count; i++)
        {
            Vector2 way = Outline[(i + 1) % count] - Outline[i == 0 ? count - 1 : i - 1];
            Vector2 outWay = way.LengthSquared() < 1e-6f ? Vector2.Zero : new Vector2(way.Y, -way.X) / way.Length();
            shifted.Add(Outline[i] + (outWay * distance));
        }

        List<Vector2> cleared = Clear(Clear(shifted, inside, INSIDE_CLEAR), outside, CLEAR);
        return new Loop(Middle, Smooth(cleared, 2));
    }

    /// <summary>
    ///     The place a share of the way round, and the way out of the loop there.
    /// </summary>
    public (Vector2 Place, Vector2 Out) At(float share)
    {
        float index = (share - MathF.Floor(share)) * Outline.Count;
        int side = (int)index % Outline.Count;
        (Vector2 from, Vector2 to) = (Outline[side], Outline[(side + 1) % Outline.Count]);
        // The outline starts up the left side, so the way out is on the left of the way round.
        Vector2 way = Vector2.Normalize(Outline[(side + 2) % Outline.Count] - Outline[side == 0 ? ^1 : side - 1]);
        return (Vector2.Lerp(from, to, index - (int)index), new Vector2(way.Y, -way.X));
    }

    /// <summary>
    ///     Puts places at even distances along the corners.
    /// </summary>
    private static List<Vector2> Spread(List<Vector2> corners)
    {
        List<Vector2> places = [];

        for (int corner = 0; corner < corners.Count; corner++)
        {
            (Vector2 from, Vector2 to) = (corners[corner], corners[(corner + 1) % corners.Count]);
            int parts = (int)MathF.Ceiling(Vector2.Distance(from, to) / SPACING);
            places.AddRange(Enumerable.Range(0, parts).Select(part => Vector2.Lerp(from, to, part / (float)parts)));
        }

        return places;
    }

    /// <summary>
    ///     Moves each place away from a room that it comes too near to.
    /// </summary>
    private static List<Vector2> Clear(List<Vector2> places, IReadOnlyList<Vector2> rooms, float clearance)
    {
        return places.Select(place => rooms.Aggregate(rooms.Aggregate(place, Away), Away)).ToList();

        Vector2 Away(Vector2 place, Vector2 room)
        {
            float distance = Vector2.Distance(place, room);
            return distance > 0 && distance < clearance ? room + ((place - room) * (clearance / distance)) : place;
        }
    }

    /// <summary>
    ///     Rounds off the corners, with this many places on each side of one.
    /// </summary>
    private static List<Vector2> Smooth(List<Vector2> places, int reach)
    {
        return places.Select((_, place) => Around(place)).ToList();

        Vector2 Around(int place)
        {
            return Enumerable
                    .Range(place - reach, (reach * 2) + 1)
                    .Select(near => places[(near + places.Count) % places.Count])
                    .Aggregate(Vector2.Add)
                / ((reach * 2) + 1);
        }
    }

    private IEnumerable<(Vector2 From, Vector2 To)> Sides()
    {
        return Outline.Zip(Outline.Skip(1).Append(Outline[0]));
    }
}
