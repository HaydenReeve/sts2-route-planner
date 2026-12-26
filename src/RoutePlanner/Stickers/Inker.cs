using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using RoutePlanner.Layout;

namespace RoutePlanner.Stickers;

/// <summary>
///     Turns a picture into pen strokes: its outline, its strongest inner lines, and straight hatching
///     over its dark parts. The pen has one colour and one width, so the hatching stands for the
///     shades.
/// </summary>
public static class Inker
{
    /// <summary>
    ///     Empty pixels round the picture, so that its edge has something to stand out from.
    /// </summary>
    private const int PAD = 6;

    /// <summary>
    ///     The pen's own width is about 8, so shorter lines than these would only be blots.
    /// </summary>
    private const float SHORTEST_OUTLINE = 20;

    private const float SHORTEST_LINE = 14;
    private const float SHORTEST_HATCH = 7;

    /// <summary>
    ///     How far a stroke may stray from the picture's own line.
    /// </summary>
    private const float STRAY = 0.9f;

    /// <summary>
    ///     How much darker than both its sides a line has to be before the pen draws it as one stroke.
    ///     Other edges have a dark and a light side.
    /// </summary>
    private const float DRAWN_LINE = 0.38f;

    /// <summary>
    ///     The share of the picture that is no edge, from its weakest pixel up.
    /// </summary>
    private const float PLAIN_SHARE = 0.82f;

    private const float EDGE_BLUR = 1.2f;

    /// <summary>
    ///     Darker than this gets every line of the hatching, and darker than the second every other one.
    /// </summary>
    private const float DARK = 0.22f;

    private const float SHADED = 0.45f;
    private const float HATCH_SPACING = 6.5f;

    /// <summary>
    ///     The strokes of a picture at the size it has, measured from its middle. None holds more places
    ///     than fit in one message.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<Vector2>> Draw(Picture picture)
    {
        (Colours colours, Mask inside) = Read(picture);

        if (inside.Pixels.Take(2).Count() < 2)
            return [];

        Plane light = Tone(colours.Light, inside);
        Mask rim = Mask.Of(
            inside.Width,
            inside.Height,
            (x, y) => inside[x, y] && !(inside[x - 1, y] && inside[x + 1, y] && inside[x, y - 1] && inside[x, y + 1])
        );
        List<List<Vector2>> outline = Lines
            .Trace(rim.Thin())
            .Where(line => Lines.Length(line) > SHORTEST_OUTLINE)
            .Select(line => Lines.Smooth(line, 3))
            .ToList();
        Plane near = rim.ToPlane().Blur(1.5f);
        Mask free = Where(inside, (x, y) => near[x, y] <= 0.06f);

        Mask dark = DrawnLines(light, inside, Math.Max(4, Math.Max(picture.Width, picture.Height) / 55));
        Mask cores = dark.Thin();
        List<List<Vector2>> inner = Trace(cores, free);

        // Both sides of a drawn line are edges too, and would draw it twice more.
        if (inner.Count > 2)
        {
            Mask around = dark.Grow(3);
            free = Where(free, (x, y) => !around[x, y]);
        }

        Mask edges = Edges(colours, inside);
        inner.AddRange(Trace(Where(edges, (x, y) => free[x, y]).Thin(), free));

        Plane depth = inside.ToPlane().Blur(2);
        Plane shade = light.Blur(2.2f);
        Mask onLines = cores.Grow(4);
        Mask open = Where(inside, (x, y) => depth[x, y] > 0.8f && !onLines[x, y]);
        IEnumerable<List<Vector2>> hatching = Hatch(open, shade);

        Vector2 middle = new(inside.Width / 2f, inside.Height / 2f);
        return outline
            .Concat(inner.OrderByDescending(Lines.Length))
            .Select(line => Lines.Simplify(line, STRAY))
            .Concat(hatching)
            .SelectMany(Cut)
            .Select(IReadOnlyList<Vector2> (line) => line.Select(place => place - middle).ToList())
            .ToList();
    }

    private static List<List<Vector2>> Trace(Mask thin, Mask free)
    {
        return Lines
            .Trace(Where(thin, (x, y) => free[x, y]))
            .Where(line => Lines.Length(line) >= SHORTEST_LINE)
            .Select(line => Lines.Smooth(line, 2))
            .ToList();
    }

    /// <summary>
    ///     A stroke starts where the last one ended, so a long line stays whole.
    /// </summary>
    private static IEnumerable<List<Vector2>> Cut(List<Vector2> line)
    {
        const int STEP = Scribble.POINTS - 1;

        for (int at = 0; at < line.Count - 1; at += STEP)
            yield return line.GetRange(at, Math.Min(Scribble.POINTS, line.Count - at));
    }

    /// <summary>
    ///     Reads the colours, and which pixels belong to the picture. A flat backdrop doesn't.
    /// </summary>
    private static (Colours Colours, Mask Inside) Read(Picture picture)
    {
        (int width, int height) = (picture.Width + (PAD * 2), picture.Height + (PAD * 2));
        Plane[] channels = Enumerable
            .Range(0, 4)
            .Select(channel => Plane.Of(width, height, (x, y) => Pixel(x - PAD, y - PAD, channel)))
            .ToArray();
        Colours colours = new(channels[0], channels[1], channels[2]);
        Mask inside = Mask.Of(width, height, (x, y) => channels[3][x, y] > 0.5f);
        List<(int X, int Y)> border = Mask
            .Of(width, height, (x, y) => IsBorder(x - PAD, picture.Width, y - PAD, picture.Height))
            .Pixels.ToList();

        if (Share(border, (x, y) => inside[x, y]) <= 0.9f)
            return (colours, inside);

        float[] backdrop = channels
            .Take(3)
            .Select(channel => border.Select(pixel => channel[pixel.X, pixel.Y]).Order().ElementAt(border.Count / 2))
            .ToArray();
        Mask flat = Where(
            inside,
            (x, y) => Enumerable.Range(0, 3).All(i => Math.Abs(channels[i][x, y] - backdrop[i]) < 0.06f)
        );

        if (Share(border, (x, y) => flat[x, y]) <= 0.6f)
            return (colours, inside);

        Mask behind = Mask.Of(width, height, (x, y) => !inside[x, y]).Spread(flat);
        return (colours, Where(inside, (x, y) => !behind[x, y]));

        float Pixel(int x, int y, int channel)
        {
            return x < 0 || y < 0 || x >= picture.Width || y >= picture.Height
                ? 0
                : picture.Pixels[(((y * picture.Width) + x) * 4) + channel] / 255f;
        }

        static bool IsBorder(int x, int width, int y, int height)
        {
            bool within = x >= 0 && y >= 0 && x < width && y < height;
            return within && (x < 2 || y < 2 || x >= width - 2 || y >= height - 2);
        }

        static float Share(List<(int X, int Y)> pixels, Func<int, int, bool> holds)
        {
            return pixels.Count(pixel => holds(pixel.X, pixel.Y)) / (float)pixels.Count;
        }
    }

    /// <summary>
    ///     Stretches the lightness over what the picture has, so a dark painting still has light parts. A
    ///     picture of one shade keeps it. Everything outside is light.
    /// </summary>
    private static Plane Tone(Plane light, Mask inside)
    {
        Plane bright = Plane.Of(light.Width, light.Height, (x, y) => MathF.Pow(light[x, y], 0.8f));
        (float least, float most) = (Percentile(bright, inside, 0.03f), Percentile(bright, inside, 0.97f));

        if (most - least < 0.05f)
            (least, most) = (0, 1);

        return Plane.Of(
            light.Width,
            light.Height,
            (x, y) => inside[x, y] ? Math.Clamp((bright[x, y] - least) / (most - least), 0, 1) : 1
        );
    }

    /// <summary>
    ///     The thin lines that are darker than both of their sides, such as the ones in a cartoon.
    /// </summary>
    private static Mask DrawnLines(Plane light, Mask inside, int width)
    {
        Plane soft = light.Blur(0.7f);
        Plane without = soft.Highest(width).Lowest(width);
        return Where(inside, (x, y) => without[x, y] - soft[x, y] > DRAWN_LINE);
    }

    /// <summary>
    ///     The edges between two shades or two colours, one pixel wide, after Canny. An edge counts for
    ///     more where little else happens round it.
    /// </summary>
    private static Mask Edges(Colours colours, Mask inside)
    {
        (int width, int height) = (inside.Width, inside.Height);
        Plane[] soft = colours.Contrasts(inside).Select(plane => plane.Blur(EDGE_BLUR)).ToArray();
        Plane strength = new(width, height);
        Plane angle = new(width, height);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
                (strength[x, y], angle[x, y]) = Slope(soft, x, y);
        }

        Plane share = inside.ToPlane().Blur(18);
        Plane busy = Plane.Of(width, height, (x, y) => inside[x, y] ? strength[x, y] : 0).Blur(18);
        Plane evened = Plane.Of(
            width,
            height,
            (x, y) => strength[x, y] / MathF.Pow(0.035f + (busy[x, y] / (share[x, y] + 0.001f)), 0.7f)
        );
        float strong = Percentile(evened, inside, PLAIN_SHARE);
        Mask peaks = Where(inside, (x, y) => IsPeak(x, y) && evened[x, y] > strong * 0.45f);
        return Where(peaks, (x, y) => evened[x, y] > strong).Spread(peaks);

        // Whether the edge is at its strongest here, going across it.
        bool IsPeak(int x, int y)
        {
            (float down, float across) = MathF.SinCos(angle[x, y]);
            (int right, int below) = ((int)MathF.Round(across), (int)MathF.Round(down));
            return evened[x, y] >= evened[x + right, y + below] && evened[x, y] > evened[x - right, y - below];
        }
    }

    /// <summary>
    ///     How fast the colour changes at a pixel, and in which direction, over all channels at once.
    /// </summary>
    private static (float Strength, float Angle) Slope(Plane[] channels, int x, int y)
    {
        (float across, float both, float down) = (0, 0, 0);

        foreach (Plane channel in channels)
        {
            float right = (channel[x + 1, y] - channel[x - 1, y]) / 2;
            float below = (channel[x, y + 1] - channel[x, y - 1]) / 2;
            (across, both, down) = (across + (right * right), both + (right * below), down + (below * below));
        }

        float half = (across - down) / 2;
        float most = ((across + down) / 2) + MathF.Sqrt((half * half) + (both * both));
        return (MathF.Sqrt(most), 0.5f * MathF.Atan2(2 * both, across - down));
    }

    /// <summary>
    ///     Straight strokes at 45° over the dark parts, each in the other direction from the last.
    /// </summary>
    private static IEnumerable<List<Vector2>> Hatch(Mask open, Plane shade)
    {
        const int SMALLEST_GAP = 5;

        float reach = new Vector2(open.Width, open.Height).Length() / 2;
        Vector2 middle = new(open.Width / 2f, open.Height / 2f);
        Vector2 way = Vector2.Normalize(new Vector2(1, -1));
        Vector2 aside = new(-way.Y, way.X);
        int count = (int)((reach * 2) / HATCH_SPACING);

        for (int line = 0; line <= count; line++)
        {
            Vector2 start = (middle + (aside * ((line * HATCH_SPACING) - reach))) - (way * reach);
            float darkest = line % 2 == 0 ? SHADED : DARK;
            List<(int From, int To)> runs = [];

            for (int along = 0; along < reach * 2; along++)
            {
                Vector2 place = start + (way * along);
                (int x, int y) = ((int)MathF.Round(place.X), (int)MathF.Round(place.Y));

                if (!open[x, y] || shade[x, y] >= darkest)
                    continue;

                if (runs.Count > 0 && along - runs[^1].To <= SMALLEST_GAP)
                    runs[^1] = (runs[^1].From, along);
                else
                    runs.Add((along, along));
            }

            foreach ((int from, int to) in runs.Where(run => run.To - run.From >= SHORTEST_HATCH))
            {
                // The pen's round ends reach a little further.
                (Vector2 first, Vector2 last) = (start + (way * (from + 2)), start + (way * (to - 2)));
                yield return line % 2 == 0 ? [last, first] : [first, last];
            }
        }
    }

    private static float Percentile(Plane plane, Mask inside, float share)
    {
        List<float> values = inside.Pixels.Select(pixel => plane[pixel.X, pixel.Y]).Order().ToList();
        return values[(int)(share * (values.Count - 1))];
    }

    private static Mask Where(Mask mask, Func<int, int, bool> also)
    {
        return Mask.Of(mask.Width, mask.Height, (x, y) => mask[x, y] && also(x, y));
    }

    private sealed record Colours(Plane Red, Plane Green, Plane Blue)
    {
        public Plane Light { get; } = Plane.Of(
            Red.Width,
            Red.Height,
            (x, y) => (0.3f * Red[x, y]) + (0.59f * Green[x, y]) + (0.11f * Blue[x, y])
        );

        /// <summary>
        ///     Lightness, red against green, and blue against green. Outside the picture each has its average,
        ///     so the outline is no inner edge.
        /// </summary>
        public IEnumerable<Plane> Contrasts(Mask inside)
        {
            yield return Fill(Light);
            yield return Fill(Plane.Of(Red.Width, Red.Height, (x, y) => (Red[x, y] - Green[x, y]) * 0.96f));
            yield return Fill(Plane.Of(Red.Width, Red.Height, (x, y) => (Blue[x, y] - Green[x, y]) * 0.64f));

            Plane Fill(Plane plane)
            {
                float middle = inside.Pixels.Average(pixel => plane[pixel.X, pixel.Y]);
                return Plane.Of(plane.Width, plane.Height, (x, y) => inside[x, y] ? plane[x, y] : middle);
            }
        }
    }
}
