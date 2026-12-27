using System;
using System.Collections.Generic;
using System.Linq;

namespace RoutePlanner.Stickers;

/// <summary>One number for each pixel of a picture.</summary>
internal sealed class Plane(int width, int height)
{
    private readonly float[] values = new float[width * height];

    public int Width => width;

    public int Height => height;

    /// <summary>
    ///     A place outside the picture reads as the nearest pixel inside it.
    /// </summary>
    public float this[int x, int y]
    {
        get => values[(Math.Clamp(y, 0, height - 1) * width) + Math.Clamp(x, 0, width - 1)];
        set => values[(y * width) + x] = value;
    }

    public static Plane Of(int width, int height, Func<int, int, float> value)
    {
        Plane plane = new(width, height);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
                plane[x, y] = value(x, y);
        }

        return plane;
    }

    /// <summary>
    ///     Softens the picture. A larger reach takes in pixels from further away.
    /// </summary>
    public Plane Blur(float reach)
    {
        int radius = (int)(3 * reach) + 1;
        float[] weights = Enumerable
            .Range(-radius, (radius * 2) + 1)
            .Select(far => MathF.Exp(-(far * far) / (2 * reach * reach)))
            .ToArray();
        float whole = weights.Sum();
        Plane across = Of(width, height, (x, y) => Sum(far => this[x + far, y]));
        return Of(width, height, (x, y) => Sum(far => across[x, y + far]));

        float Sum(Func<int, float> at)
        {
            float sum = 0;

            for (int i = 0; i < weights.Length; i++)
                sum += weights[i] * at(i - radius);

            return sum / whole;
        }
    }

    /// <summary>
    ///     The highest value within a square round each pixel.
    /// </summary>
    public Plane Highest(int reach)
    {
        return Most(reach, Math.Max);
    }

    /// <summary>
    ///     The lowest value within a square round each pixel.
    /// </summary>
    public Plane Lowest(int reach)
    {
        return Most(reach, Math.Min);
    }

    private Plane Most(int reach, Func<float, float, float> better)
    {
        IEnumerable<int> near = Enumerable.Range(-reach, (reach * 2) + 1).ToArray();
        Plane across = Of(width, height, (x, y) => near.Select(far => this[x + far, y]).Aggregate(better));
        return Of(width, height, (x, y) => near.Select(far => across[x, y + far]).Aggregate(better));
    }
}
