using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using RoutePlanner.Layout;

namespace RoutePlanner.Stickers;

/// <summary>
///     Turns a picture into loose-sketch pen strokes: an outline, Difference-of-Gaussians (DoG) inner
///     lines, and one-way 45° hatching over dark areas.
/// </summary>
public static class Inker
{
    /// <summary>
    ///     Count of detail steps the player can pick.
    /// </summary>
    public const int DETAIL_LEVELS = 5;

    /// <summary>The starting detail step.</summary>
    public const int DEFAULT_DETAIL = 2;

    /// <summary>
    ///     Empty pixels round the picture, so that its edge has something to stand out from.
    /// </summary>
    private const int PAD = 6;

    /// <summary>
    ///     The pen's own width is about 8, so shorter lines than these would only be blots.
    /// </summary>
    private const float SHORTEST_OUTLINE = 20;

    private const float SHORTEST_HATCH = 7;

    /// <summary>
    ///     Fraction of the strong DoG threshold required for a weak edge to join a strong edge by
    ///     hysteresis.
    /// </summary>
    private const float WEAK_SHARE = 0.4f;

    /// <summary>
    ///     Maximum gap, in pixels, bridged between aligned traced line ends.
    /// </summary>
    private const float JOIN_REACH = 8;

    /// <summary>
    ///     Darker than this gets every line of the hatching, and darker than the second every other one.
    /// </summary>
    private const float DARK = 0.14f;

    private const float SHADED = 0.36f;
    private const float SHADE_BLUR = 2.2f;
    private const int LINE_MARGIN = 3;

    private static readonly (float Sigma, float Strong, float ShortestLine)[] details =
    [
        (1.8f, 0.06f, 22), (1.4f, 0.05f, 18), (1.0f, 0.04f, 14), (0.9f, 0.03f, 12), (0.8f, 0.022f, 10),
    ];

    /// <summary>
    ///     The strokes of a picture at the size it has, measured from its middle. Each one fits in one
    ///     message.
    /// </summary>
    /// <param name="picture">The RGBA8 picture to ink.</param>
    /// <param name="detail">
    ///     Detail step from <c>0</c> (coarsest) to <c>4</c> (finest). Out-of-range values clamp to those
    ///     bounds.
    /// </param>
    public static IReadOnlyList<IReadOnlyList<Vector2>> Draw(Picture picture, int detail = DEFAULT_DETAIL)
    {
        (Plane rawLight, Plane rawLook, Mask inside) = Read(picture);

        if (inside.Pixels.Take(2).Count() < 2)
            return [];

        int level = Math.Clamp(detail, 0, DETAIL_LEVELS - 1);
        (float sigma, float strong, float shortestLine) = details[level];
        float big = Math.Clamp((Math.Max(picture.Width, picture.Height) - 260f) / 380f, 0f, 1f);
        float hatchSpacing = float.Lerp(7.2f, 11.0f, big);
        float stray = float.Lerp(0.9f, 1.8f, big);
        float wobbleStep = float.Lerp(10f, 18f, big);

        Plane light = Tone(rawLight, inside);
        Plane look = Tone(rawLook, inside);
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

        // Scale the rim margin with sigma so coarse DoG blurs avoid drawing extra inner rings inside the silhouette.
        Plane near = rim.ToPlane().Blur(Math.Max(1.5f, sigma * 1.4f));
        Mask free = Where(inside, (x, y) => near[x, y] <= 0.06f);
        Mask dark = Dog(look, inside, sigma, strong);
        Mask cores = dark.Thin();
        List<List<Vector2>> inner = Trace(cores, free, shortestLine);

        Plane depth = inside.ToPlane().Blur(2);
        Plane shade = light.Blur(SHADE_BLUR);
        Mask onLines = cores.Grow(LINE_MARGIN);
        Mask open = Where(inside, (x, y) => depth[x, y] > 0.8f && !onLines[x, y]);
        IEnumerable<List<Vector2>> hatching = Hatch(open, shade, hatchSpacing);

        Vector2 middle = new(inside.Width / 2f, inside.Height / 2f);
        return outline
            .Concat(inner.OrderByDescending(Lines.Length))
            .Select(line => Lines.Simplify(line, stray))
            .Select((line, index) => Lines.Simplify(WobbleLine(line, index, wobbleStep), stray * 0.45f))
            .Concat(hatching)
            .SelectMany(Scribble.Cut)
            .Select(IReadOnlyList<Vector2> (line) => line.Select(place => place - middle).ToList())
            .ToList();
    }

    private static Mask Dog(Plane look, Mask inside, float sigma, float strong)
    {
        Plane near = look.Blur(sigma);
        Plane far = look.Blur(sigma * 1.6f);
        Plane diff = Plane.Of(look.Width, look.Height, (x, y) => far[x, y] - near[x, y]);
        Mask weak = Where(inside, (x, y) => diff[x, y] > strong * WEAK_SHARE);
        return Where(weak, (x, y) => diff[x, y] > strong).Spread(weak);
    }

    private static List<List<Vector2>> Trace(Mask thin, Mask free, float shortestLine)
    {
        List<List<Vector2>> raw = Lines.Trace(Where(thin, (x, y) => free[x, y])).Where(line => line.Count > 2).ToList();
        return Join(raw, JOIN_REACH)
            .Where(line => Lines.Length(line) >= shortestLine)
            .Select(line => Lines.Smooth(line, 2))
            .ToList();
    }

    private static List<List<Vector2>> Join(List<List<Vector2>> lines, float reach)
    {
        List<List<Vector2>> all = [.. lines];
        List<(Vector2 Start, Vector2 StartWay, Vector2 End, Vector2 EndWay, bool Closed)> ends
            = all.Select(Measure).ToList();
        float reachSq = reach * reach;

        while (true)
        {
            float bestCost = float.MaxValue;
            int bestA = -1;
            int bestB = -1;
            bool bestRevA = false;
            bool bestRevB = false;

            for (int a = 0; a < all.Count; a++)
            {
                if (ends[a].Closed)
                    continue;

                for (int b = a + 1; b < all.Count; b++)
                {
                    if (ends[b].Closed)
                        continue;

                    for (int ra = 0; ra < 2; ra++)
                    {
                        bool revA = ra == 1;
                        Vector2 end = revA ? ends[a].Start : ends[a].End;
                        Vector2 way = revA ? ends[a].StartWay : ends[a].EndWay;

                        for (int rb = 0; rb < 2; rb++)
                        {
                            bool revB = rb == 1;
                            Vector2 start = revB ? ends[b].End : ends[b].Start;
                            Vector2 back = revB ? ends[b].EndWay : ends[b].StartWay;
                            float gapSq = Vector2.DistanceSquared(end, start);

                            if (gapSq > reachSq)
                                continue;

                            float gap = MathF.Sqrt(gapSq);
                            Vector2 link = gap < 2 ? way : Vector2.Normalize(start - end);
                            float bend = MathF.Min(Vector2.Dot(way, link), Vector2.Dot(-back, link));

                            if (bend < 0.6f)
                                continue;

                            float cost = gap * (2 - bend);

                            if (cost < bestCost)
                                (bestCost, bestA, bestB, bestRevA, bestRevB) = (cost, a, b, revA, revB);
                        }
                    }
                }
            }

            if (bestA < 0)
                return all;

            if (bestRevA)
                all[bestA].Reverse();

            if (bestRevB)
                all[bestB].Reverse();

            all[bestA].AddRange(all[bestB]);
            ends[bestA] = Measure(all[bestA]);
            all.RemoveAt(bestB);
            ends.RemoveAt(bestB);
        }

        static (Vector2 Start, Vector2 StartWay, Vector2 End, Vector2 EndWay, bool Closed) Measure(List<Vector2> line)
        {
            Vector2 start = line[0];
            Vector2 end = line[^1];
            Vector2 startDir = start - line[Math.Min(6, line.Count - 1)];
            Vector2 endDir = end - line[Math.Max(0, line.Count - 7)];
            return (start, startDir.Length() < 0.01f ? Vector2.UnitX : Vector2.Normalize(startDir), end,
                endDir.Length() < 0.01f ? Vector2.UnitX : Vector2.Normalize(endDir), start == end);
        }
    }

    /// <summary>
    ///     Reads luma, a blend of luma and the minimum RGB channel, and the subject mask.
    /// </summary>
    private static (Plane Light, Plane Look, Mask Inside) Read(Picture picture)
    {
        (int width, int height) = (picture.Width + (PAD * 2), picture.Height + (PAD * 2));
        Plane[] channels = Enumerable
            .Range(0, 4)
            .Select(channel => Plane.Of(width, height, (x, y) => Pixel(x - PAD, y - PAD, channel)))
            .ToArray();
        Plane light = Plane.Of(
            width,
            height,
            (x, y) => (0.3f * channels[0][x, y]) + (0.59f * channels[1][x, y]) + (0.11f * channels[2][x, y])
        );
        Plane look = Plane.Of(
            width,
            height,
            (x, y) =>
            {
                float least = Math.Min(channels[0][x, y], Math.Min(channels[1][x, y], channels[2][x, y]));
                return (0.5f * light[x, y]) + (0.5f * least);
            }
        );
        Mask inside = Mask.Of(width, height, (x, y) => channels[3][x, y] > 0.5f);
        List<(int X, int Y)> edges = [];
        int borderCount = 0;

        for (int x = PAD; x < PAD + picture.Width; x++)
        {
            VisitEdge(x, PAD);

            if (picture.Height > 1)
                VisitEdge(x, (PAD + picture.Height) - 1);
        }

        for (int y = PAD + 1; y < (PAD + picture.Height) - 1; y++)
        {
            VisitEdge(PAD, y);

            if (picture.Width > 1)
                VisitEdge((PAD + picture.Width) - 1, y);
        }

        if (borderCount == 0 || edges.Count / (float)borderCount <= 0.85f)
            return (light, look, inside);

        Mask subject = CutBackground(channels, inside, edges, picture.Width, picture.Height);
        return (light, look, subject);

        void VisitEdge(int x, int y)
        {
            borderCount++;

            if (inside[x, y])
                edges.Add((x, y));
        }

        float Pixel(int x, int y, int channel)
        {
            return x < 0 || y < 0 || x >= picture.Width || y >= picture.Height
                ? 0
                : picture.Pixels[(((y * picture.Width) + x) * 4) + channel] / 255f;
        }
    }

    /// <summary>
    ///     Removes low-gradient backdrops starting from the dominant border colour cluster or four
    ///     matching corners. Leaves strong subject edges and near-total removals intact.
    /// </summary>
    private static Mask CutBackground(Plane[] channels, Mask inside, List<(int X, int Y)> edges, int imgW, int imgH)
    {
        int width = inside.Width;
        int height = inside.Height;
        Plane r = ClampPad(channels[0]).Blur(1.2f);
        Plane g = ClampPad(channels[1]).Blur(1.2f);
        Plane b = ClampPad(channels[2]).Blur(1.2f);

        Vector3 median = new(Median(edges, r), Median(edges, g), Median(edges, b));
        List<(int X, int Y)> matchingSeeds = edges
            .Where(pixel => Vector3.Distance(ColorAt(pixel.X, pixel.Y), median) < 0.28f)
            .ToList();

        // Require a dominant border colour (or matching corners) so split frames and edge-touching busts stay intact.
        (int X, int Y)[] corners =
        [
            (PAD, PAD), ((PAD + imgW) - 1, PAD), (PAD, (PAD + imgH) - 1), ((PAD + imgW) - 1, (PAD + imgH) - 1),
        ];
        Vector3 topLeft = ColorAt(PAD, PAD);
        bool cornersMatch = corners.All(pixel =>
            inside[pixel.X, pixel.Y] && Vector3.Distance(ColorAt(pixel.X, pixel.Y), topLeft) < 0.28f
        );
        List<(int X, int Y)> seeds = matchingSeeds.Count > edges.Count * 0.6f ? matchingSeeds :
            cornersMatch ? [.. corners] : [];

        if (seeds.Count == 0)
            return inside;

        Plane grad = new(width, height);

        for (int y = 1; y < height - 1; y++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                if (!inside[x, y])
                    continue;

                float rx = (r[x + 1, y] - r[x - 1, y]) * 0.5f;
                float ry = (r[x, y + 1] - r[x, y - 1]) * 0.5f;
                float gx = (g[x + 1, y] - g[x - 1, y]) * 0.5f;
                float gy = (g[x, y + 1] - g[x, y - 1]) * 0.5f;
                float bx = (b[x + 1, y] - b[x - 1, y]) * 0.5f;
                float by = (b[x, y + 1] - b[x, y - 1]) * 0.5f;
                grad[x, y] = MathF.Sqrt((rx * rx) + (ry * ry) + (gx * gx) + (gy * gy) + (bx * bx) + (by * by));
            }
        }

        bool[,] bg = new bool[width, height];
        Queue<(int X, int Y, Vector3 Origin)> queue = new();

        foreach ((int sx, int sy) in seeds)
        {
            if (bg[sx, sy])
                continue;

            bg[sx, sy] = true;
            queue.Enqueue((sx, sy, ColorAt(sx, sy)));
        }

        int[] dx = [1, -1, 0, 0];
        int[] dy = [0, 0, 1, -1];

        while (queue.Count > 0)
        {
            (int cx, int cy, Vector3 origin) = queue.Dequeue();
            Vector3 current = ColorAt(cx, cy);

            for (int d = 0; d < 4; d++)
            {
                int nx = cx + dx[d];
                int ny = cy + dy[d];

                if (nx < PAD || ny < PAD || nx >= PAD + imgW || ny >= PAD + imgH)
                    continue;

                if (!inside[nx, ny] || bg[nx, ny])
                    continue;

                Vector3 next = ColorAt(nx, ny);

                if (Vector3.Distance(next, current) < 0.08f
                    && grad[nx, ny] < 0.075f
                    && Vector3.Distance(next, origin) < 0.36f)
                {
                    bg[nx, ny] = true;
                    queue.Enqueue((nx, ny, origin));
                }
            }
        }

        int insideCount = 0;
        int removedCount = 0;

        for (int y = PAD; y < PAD + imgH; y++)
        {
            for (int x = PAD; x < PAD + imgW; x++)
            {
                if (!inside[x, y])
                    continue;

                insideCount++;

                if (bg[x, y])
                    removedCount++;
            }
        }

        if (insideCount == 0 || removedCount / (float)insideCount > 0.96f || insideCount - removedCount < 64)
            return inside;

        Mask keep = Mask.Of(width, height, (x, y) => inside[x, y] && !bg[x, y]);
        return Where(
            inside,
            (x, y) => keep[x, y] || keep[x - 1, y] || keep[x + 1, y] || keep[x, y - 1] || keep[x, y + 1]
        );

        Vector3 ColorAt(int x, int y)
        {
            return new Vector3(r[x, y], g[x, y], b[x, y]);
        }

        Plane ClampPad(Plane source)
        {
            return Plane.Of(
                width,
                height,
                (x, y) => source[Math.Clamp(x, PAD, (PAD + imgW) - 1), Math.Clamp(y, PAD, (PAD + imgH) - 1)]
            );
        }

        static float Median(List<(int X, int Y)> pixels, Plane plane)
        {
            return pixels.Select(pixel => plane[pixel.X, pixel.Y]).Order().ElementAt(pixels.Count / 2);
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
    ///     Adds seeded low-frequency wobble along stroke normals and overshoot on open strokes longer than
    ///     18 px.
    /// </summary>
    private static List<Vector2> WobbleLine(List<Vector2> line, int seed, float step)
    {
        if (line.Count < 2)
            return line;

        bool closed = line.Count > 2 && Vector2.Distance(line[0], line[^1]) < 1.5f;
        List<Vector2> dense = [line[0]];

        for (int i = 1; i < line.Count; i++)
        {
            Vector2 prev = line[i - 1];
            Vector2 curr = line[i];
            int steps = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(prev, curr) / step));

            for (int s = 1; s <= steps; s++)
                dense.Add(Vector2.Lerp(prev, curr, s / (float)steps));
        }

        Random random = new((seed * 7919) + 101);
        float p1 = (float)random.NextDouble() * MathF.Tau;
        float p2 = (float)random.NextDouble() * MathF.Tau;
        float along = 0;
        List<Vector2> wobbled = new(dense.Count);

        for (int i = 0; i < dense.Count; i++)
        {
            if (i > 0)
                along += Vector2.Distance(dense[i - 1], dense[i]);

            Vector2 prev = i > 0 ? dense[i - 1] : closed ? dense[^2] : dense[i];
            Vector2 next = i < dense.Count - 1 ? dense[i + 1] : closed ? dense[1] : dense[i];
            Vector2 tangent = next - prev;

            if (tangent.LengthSquared() < 0.0001f)
            {
                wobbled.Add(dense[i]);
                continue;
            }

            tangent = Vector2.Normalize(tangent);
            Vector2 normal = new(-tangent.Y, tangent.X);
            float cornerCalm = 1;

            if (i > 0 && i < dense.Count - 1)
            {
                Vector2 v1 = dense[i] - dense[i - 1];
                Vector2 v2 = dense[i + 1] - dense[i];

                if (v1.LengthSquared() > 0.001f && v2.LengthSquared() > 0.001f)
                {
                    cornerCalm = Math.Clamp(
                        (Vector2.Dot(Vector2.Normalize(v1), Vector2.Normalize(v2)) + 0.3f) / 1.3f,
                        0.25f,
                        1f
                    );
                }
            }

            float wave = (0.7f * MathF.Sin((along * 0.09f) + p1)) + (0.3f * MathF.Sin((along * 0.23f) + p2));
            wobbled.Add(dense[i] + (normal * wave * 1.65f * cornerCalm));
        }

        if (closed)
        {
            Vector2 join = (wobbled[0] + wobbled[^1]) * 0.5f;
            wobbled[0] = join;
            wobbled[^1] = join;
        }
        else if (wobbled.Count >= 2 && along > 18f)
        {
            float overshoot = 2.8f + ((float)random.NextDouble() * 1.6f);
            Vector2 d0 = wobbled[0] - wobbled[1];

            if (d0.LengthSquared() > 0.001f)
                wobbled[0] += Vector2.Normalize(d0) * overshoot;

            Vector2 d1 = wobbled[^1] - wobbled[^2];

            if (d1.LengthSquared() > 0.001f)
                wobbled[^1] += Vector2.Normalize(d1) * overshoot;
        }

        return wobbled;
    }

    /// <summary>
    ///     Draws 45° hatching strokes over dark areas using jittered spacing and slight midpoint sway.
    /// </summary>
    private static IEnumerable<List<Vector2>> Hatch(Mask open, Plane shade, float spacing)
    {
        const int SMALLEST_GAP = 5;

        float reach = new Vector2(open.Width, open.Height).Length() / 2;
        Vector2 middle = new(open.Width / 2f, open.Height / 2f);
        Vector2 way = Vector2.Normalize(new Vector2(1, -1));
        Vector2 aside = new(-way.Y, way.X);
        int count = (int)((reach * 2) / spacing);
        Random random = new(17);

        for (int line = 0; line <= count; line++)
        {
            float shift = (((float)random.NextDouble() * 2) - 1) * 0.9f;
            Vector2 start = (middle + (aside * (((line * spacing) - reach) + shift))) - (way * reach);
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
                float pad = Math.Min(2f, (to - from) * 0.25f);
                (Vector2 first, Vector2 last) = (start + (way * (from + pad)), start + (way * (to - pad)));
                float sway = (((float)random.NextDouble() * 2) - 1) * 1.1f;
                Vector2 mid = ((first + last) / 2f) + (aside * sway);
                yield return line % 2 == 0 ? [last, mid, first] : [first, mid, last];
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
}
