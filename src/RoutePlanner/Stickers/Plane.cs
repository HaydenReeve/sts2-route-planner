using System;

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
        float[] weights = new float[(radius * 2) + 1];
        float whole = 0;

        for (int i = 0; i < weights.Length; i++)
        {
            int far = i - radius;
            float weight = MathF.Exp(-(far * far) / (2 * reach * reach));
            weights[i] = weight;
            whole += weight;
        }

        Plane across = new(width, height);

        for (int y = 0; y < height; y++)
        {
            int row = y * width;

            for (int x = 0; x < width; x++)
            {
                float sum = 0;

                for (int i = 0; i < weights.Length; i++)
                    sum += weights[i] * values[row + Math.Clamp((x + i) - radius, 0, width - 1)];

                across.values[row + x] = sum / whole;
            }
        }

        Plane result = new(width, height);

        for (int y = 0; y < height; y++)
        {
            int row = y * width;

            for (int x = 0; x < width; x++)
            {
                float sum = 0;

                for (int i = 0; i < weights.Length; i++)
                    sum += weights[i] * across.values[(Math.Clamp((y + i) - radius, 0, height - 1) * width) + x];

                result.values[row + x] = sum / whole;
            }
        }

        return result;
    }

    /// <summary>
    ///     The highest value within a square round each pixel.
    /// </summary>
    public Plane Highest(int reach)
    {
        Plane across = new(width, height);

        for (int y = 0; y < height; y++)
        {
            int row = y * width;

            for (int x = 0; x < width; x++)
            {
                float best = float.NegativeInfinity;

                for (int far = -reach; far <= reach; far++)
                {
                    float sample = values[row + Math.Clamp(x + far, 0, width - 1)];

                    if (sample > best)
                        best = sample;
                }

                across.values[row + x] = best;
            }
        }

        Plane result = new(width, height);

        for (int y = 0; y < height; y++)
        {
            int row = y * width;

            for (int x = 0; x < width; x++)
            {
                float best = float.NegativeInfinity;

                for (int far = -reach; far <= reach; far++)
                {
                    float sample = across.values[(Math.Clamp(y + far, 0, height - 1) * width) + x];

                    if (sample > best)
                        best = sample;
                }

                result.values[row + x] = best;
            }
        }

        return result;
    }
}
