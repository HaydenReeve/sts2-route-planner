using System;
using System.Collections.Generic;
using System.Linq;

namespace RoutePlanner.Stickers;

/// <summary>
///     Some of the pixels of a picture. A pixel outside the picture is never one of them.
/// </summary>
internal sealed class Mask(int width, int height)
{
    /// <summary>
    ///     The eight pixels round one, starting below it, in the order they touch each other.
    /// </summary>
    private static readonly (int X, int Y)[] round =
    [
        (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1), (1, 0), (1, 1),
    ];

    private readonly bool[] values = new bool[width * height];

    public int Width => width;

    public int Height => height;

    public bool this[int x, int y]
    {
        get => x >= 0 && y >= 0 && x < width && y < height && values[(y * width) + x];
        set => values[(y * width) + x] = value;
    }

    public IEnumerable<(int X, int Y)> Pixels =>
        Enumerable.Range(0, values.Length).Where(at => values[at]).Select(at => (at % width, at / width));

    public static Mask Of(int width, int height, Func<int, int, bool> holds)
    {
        Mask mask = new(width, height);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
                mask[x, y] = holds(x, y);
        }

        return mask;
    }

    public Plane ToPlane()
    {
        return Plane.Of(width, height, (x, y) => this[x, y] ? 1 : 0);
    }

    /// <summary>
    ///     Adds every pixel within a square round each one.
    /// </summary>
    public Mask Grow(int reach)
    {
        Plane near = ToPlane().Highest(reach);
        return Of(width, height, (x, y) => near[x, y] > 0);
    }

    /// <summary>
    ///     Adds the pixels of <paramref name="open"/> that touch one of these, and the ones that touch
    ///     those, until no more do.
    /// </summary>
    public Mask Spread(Mask open)
    {
        Mask reached = Of(width, height, (x, y) => this[x, y]);
        Stack<(int X, int Y)> next = new(Pixels);

        while (next.TryPop(out (int X, int Y) from))
        {
            foreach ((int x, int y) in round.Select(way => (from.X + way.X, from.Y + way.Y)))
            {
                if (!open[x, y] || reached[x, y])
                    continue;

                reached[x, y] = true;
                next.Push((x, y));
            }
        }

        return reached;
    }

    /// <summary>
    ///     Wears thick lines down to one pixel, with the method of Zhang and Suen.
    /// </summary>
    public Mask Thin()
    {
        Mask thin = Of(width, height, (x, y) => this[x, y]);
        bool changed = true;

        while (changed)
        {
            changed = false;

            foreach (bool first in new[] { true, false })
            {
                List<(int X, int Y)> worn = thin.Pixels.Where(pixel => thin.CanWear(pixel.X, pixel.Y, first)).ToList();
                changed |= worn.Count > 0;

                foreach ((int x, int y) in worn)
                    thin[x, y] = false;
            }
        }

        return thin;
    }

    private bool CanWear(int x, int y, bool first)
    {
        bool[] near = round.Select(way => this[x + way.X, y + way.Y]).ToArray();
        int turns = Enumerable.Range(0, 8).Count(i => !near[i] && near[(i + 1) % 8]);

        if (near.Count(there => there) is < 2 or > 6 || turns != 1)
            return false;

        (bool below, bool left, bool above, bool right) = (near[0], near[2], near[4], near[6]);
        return first
            ? !(below && left && above) && !(left && above && right)
            : !(below && left && right) && !(below && above && right);
    }
}
