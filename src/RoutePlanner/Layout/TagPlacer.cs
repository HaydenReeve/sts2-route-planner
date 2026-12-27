using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace RoutePlanner.Layout;

/// <summary>An upright box on the map.</summary>
public readonly record struct Box(float X, float Y, float Width, float Height)
{
    public static Box Around(Vector2 middle, float width, float height)
    {
        return new Box(middle.X - (width / 2), middle.Y - (height / 2), width, height);
    }

    /// <summary>The area two boxes share.</summary>
    public float Shared(Box other)
    {
        float width = Math.Min(X + Width, other.X + other.Width) - Math.Max(X, other.X);
        float height = Math.Min(Y + Height, other.Y + other.Height) - Math.Max(Y, other.Y);
        return width > 0 && height > 0 ? width * height : 0;
    }
}

/// <summary>
///     Finds a clear place for each tag, as near as it can to the line the tag belongs to.
/// </summary>
/// <param name="left">Where the space for tags starts.</param>
/// <param name="right">Where the space for tags ends.</param>
public sealed class TagPlacer(float left, float right)
{
    /// <summary>
    ///     What it costs to cover one square pixel, against one pixel further from the line.
    /// </summary>
    private const float ROOM_COST = 20;

    private const float TAG_COST = 40;
    private const float LIT_LINE_COST = 12;
    private const float PLAIN_LINE_COST = 0.08f;

    /// <summary>Half the width of the parchment.</summary>
    private const float HALF_MAP = 610;

    /// <summary>
    ///     How far across the screen the game puts the legend, and how much further its torn edge starts.
    /// </summary>
    private const float LEGEND = 0.8f, TORN_EDGE = 20;

    private const float LINE_STEP = 10;
    private const float GAP = 10;

    /// <summary>
    ///     A place further from the line than this no longer reads as the line's own.
    /// </summary>
    private const float REACH = 100;

    private static readonly float[] alongs = [0.5f, 0.35f, 0.65f, 0.2f, 0.8f];
    private static readonly float[] shifts = [0, 15, 30, 50, 75, REACH];

    private readonly List<(Box Box, float Cost)> taken = [];

    /// <summary>
    ///     Keeps the tags on the parchment, and off the legend. The parchment stays in the middle of the
    ///     screen at one size. On a narrower screen, the legend covers its right edge.
    /// </summary>
    /// <param name="width">The width of the screen.</param>
    public static TagPlacer For(float width)
    {
        return new TagPlacer((width / 2) - HALF_MAP, Math.Min((width / 2) + HALF_MAP, (width * LEGEND) + TORN_EDGE));
    }

    public void AvoidRoom(Vector2 middle, float size)
    {
        taken.Add((Box.Around(middle, size, size), ROOM_COST));
    }

    public void AvoidLine(Vector2 from, Vector2 to, bool lit)
    {
        float length = Vector2.Distance(from, to);
        float size = lit ? 16 : 8;

        for (float at = 0; at <= length; at += LINE_STEP)
        {
            Vector2 middle = Vector2.Lerp(from, to, length > 0 ? at / length : 0);
            taken.Add((Box.Around(middle, size, size), lit ? LIT_LINE_COST : PLAIN_LINE_COST));
        }
    }

    /// <summary>
    ///     Takes the best place beside a line, and keeps later tags off it.
    /// </summary>
    public Box Place(Vector2 from, Vector2 to, float width, float height)
    {
        Box best = default;
        float lowest = float.MaxValue;
        Box area = Box.Around(
            (from + to) / 2,
            Math.Abs(from.X - to.X) + (2 * (width + REACH + GAP)),
            Math.Abs(from.Y - to.Y) + (2 * (height + REACH + GAP))
        );
        List<(Box Box, float Cost)> near = taken.Where(other => other.Box.Shared(area) > 0).ToList();

        foreach (float along in alongs)
        {
            Vector2 anchor = Vector2.Lerp(from, to, along);

            foreach (Vector2 offset in Offsets(width, height))
            {
                Box place = Box.Around(anchor + offset, width, height);

                if (place.X < left || place.X + width > right)
                    continue;

                float cost = Distance(place, anchor) + (Math.Abs(along - 0.5f) * 40);

                // Covering things only adds to the cost, so most places need no further look.
                if (cost >= lowest)
                    continue;

                cost += near.Sum(other => place.Shared(other.Box) * other.Cost);

                if (cost < lowest)
                    (lowest, best) = (cost, place);
            }
        }

        taken.Add((best, TAG_COST));
        return best;
    }

    /// <summary>
    ///     To the right and left of the line first, then above and below it, then the corners.
    /// </summary>
    private static IEnumerable<Vector2> Offsets(float width, float height)
    {
        foreach (float x in shifts)
        {
            foreach (float y in shifts)
            {
                yield return new Vector2((width / 2) + GAP + x, y);
                yield return new Vector2((-width / 2) - GAP - x, y);
                yield return new Vector2((width / 2) + GAP + x, -y);
                yield return new Vector2((-width / 2) - GAP - x, -y);
                yield return new Vector2(x, (height / 2) + GAP + y);
                yield return new Vector2(-x, (height / 2) + GAP + y);
                yield return new Vector2(x, (-height / 2) - GAP - y);
                yield return new Vector2(-x, (-height / 2) - GAP - y);
            }
        }
    }

    private static float Distance(Box place, Vector2 point)
    {
        float x = Math.Max(Math.Max(place.X - point.X, point.X - (place.X + place.Width)), 0);
        float y = Math.Max(Math.Max(place.Y - point.Y, point.Y - (place.Y + place.Height)), 0);
        return MathF.Sqrt((x * x) + (y * y));
    }
}
