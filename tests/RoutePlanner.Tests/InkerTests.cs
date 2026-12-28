using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using RoutePlanner.Layout;
using RoutePlanner.Stickers;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

/// <summary>
///     How a picture turns into pen strokes. Every picture here is 120 wide and high, and the strokes
///     count from its middle.
/// </summary>
public sealed class InkerTests
{
    private const int SIZE = 120;

    private static readonly (byte, byte, byte, byte) white = (255, 255, 255, 255);
    private static readonly (byte, byte, byte, byte) black = (0, 0, 0, 255);
    private static readonly (byte, byte, byte, byte) clear = (0, 0, 0, 0);

    [Fact]
    public void DrawsTheOutlineOfALightShape()
    {
        IReadOnlyList<IReadOnlyList<Vector2>> strokes = Draw((x, y) => IsInDisc(x, y, 50) ? white : clear);
        strokes.ShouldNotBeEmpty();
        strokes.SelectMany(stroke => stroke).ShouldAllBe(place => Math.Abs(place.Length() - 50) < 4);
    }

    [Fact]
    public void FillsADarkShapeWithLines()
    {
        // A light half keeps the other half dark once the shades are stretched.
        IReadOnlyList<IReadOnlyList<Vector2>> strokes = Draw((x, _) => x < SIZE / 2 ? black : white);
        List<Vector2> middles = strokes
            .Where(stroke => stroke.Count is 2 or 3)
            .Select(stroke => stroke[stroke.Count / 2])
            .Where(place => Math.Abs(place.Y) < 40 && Math.Abs(place.X) is > 10 and < 50)
            .ToList();
        middles.Count.ShouldBeGreaterThan(5);
        middles.ShouldAllBe(place => place.X < 0);
    }

    [Fact]
    public void LeavesOutAFlatBackdrop()
    {
        // The same disc with a white sheet behind it has no frame round the sheet.
        IReadOnlyList<IReadOnlyList<Vector2>> strokes = Draw((x, y) => IsInDisc(x, y, 40) ? black : white);
        strokes.ShouldNotBeEmpty();
        strokes.SelectMany(stroke => stroke).ShouldAllBe(place => place.Length() < 46);
    }

    [Fact]
    public void DrawsAThinLineOnce()
    {
        // A white disc with lines inside it, each four wide. Both sides of a line are edges too.
        IReadOnlyList<IReadOnlyList<Vector2>> strokes = Draw((x, y) =>
            !IsInDisc(x, y, 55) ? clear :
            Math.Abs(y - 60) < 25 && (Math.Abs(x - 45) < 2 || Math.Abs(x - 60) < 2 || Math.Abs(x - 75) < 2) ? black :
            white
        );
        List<IReadOnlyList<Vector2>> inner = strokes.Where(stroke => stroke.All(place => place.Length() < 40)).ToList();
        inner.Count.ShouldBe(3);
    }

    [Fact]
    public void FitsEveryStrokeInOneMessage()
    {
        Random random = new(1);
        IReadOnlyList<IReadOnlyList<Vector2>> strokes = Draw((_, _) => random.Next(3) == 0 ? black : white);
        strokes.ShouldAllBe(stroke => stroke.Count >= 2 && stroke.Count <= Scribble.POINTS);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 80)]
    [InlineData(3, 2)]
    public void TakesPicturesOfAnySize(int width, int height)
    {
        _ = Should.NotThrow(() =>
            Inker.Draw(new Picture(width, height, Enumerable.Repeat((byte)255, width * height * 4).ToArray()))
        );
    }

    [Fact]
    public void DrawsNothingForAnEmptyPicture()
    {
        Draw((_, _) => clear).ShouldBeEmpty();
    }

    [Fact]
    public void HigherDetailCapturesFinerContrast()
    {
        // Concentric faint bands sit below coarse DoG thresholds but trigger fine detail.
        IReadOnlyList<IReadOnlyList<Vector2>> coarse = Draw(Bands, 0);
        IReadOnlyList<IReadOnlyList<Vector2>> fine = Draw(Bands, Inker.DETAIL_LEVELS - 1);
        float coarseLength = coarse.Sum(stroke => stroke.Zip(stroke.Skip(1), Vector2.Distance).Sum());
        float fineLength = fine.Sum(stroke => stroke.Zip(stroke.Skip(1), Vector2.Distance).Sum());
        fineLength.ShouldBeGreaterThan(coarseLength);

        static (byte, byte, byte, byte) Bands(int x, int y)
        {
            if (!IsInDisc(x, y, 52))
                return clear;

            // Keep full dynamic range via a tiny dark anchor at the top edge so Tone doesn't blow up faint bands.
            if (y < 24 && Math.Abs(x - (SIZE / 2)) < 8)
                return black;

            float radius = Vector2.Distance(new Vector2(x, y), new Vector2(SIZE / 2f));
            byte shade = (int)(radius / 6f) % 2 == 0 ? (byte)205 : (byte)170;
            return (shade, shade, shade, 255);
        }
    }

    [Fact]
    public void AdaptivePacingLimitsLargeStickerStrokes()
    {
        const int LARGE = 640;
        byte[] pixels = new byte[LARGE * LARGE * 4];

        for (int y = 0; y < LARGE; y++)
        {
            for (int x = 0; x < LARGE; x++)
            {
                bool inDisc = Vector2.Distance(new Vector2(x, y), new Vector2(LARGE / 2f)) < 280;
                int at = ((y * LARGE) + x) * 4;

                if (!inDisc)
                    continue;

                byte shade = x < LARGE / 2 ? (byte)20 : (byte)240;
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (shade, shade, shade, 255);
            }
        }

        IReadOnlyList<IReadOnlyList<Vector2>> strokes = Inker.Draw(new Picture(LARGE, LARGE, pixels));
        strokes.ShouldNotBeEmpty();
        strokes.ShouldAllBe(stroke => stroke.Count >= 2 && stroke.Count <= Scribble.POINTS);
        strokes.Count.ShouldBeLessThan(600);
    }

    [Fact]
    public void RemovesAGradientBackdrop()
    {
        Random noise = new(7);
        IEnumerable<byte> pixels = Enumerable
            .Range(0, SIZE * SIZE)
            .Select(at =>
                {
                    int x = at % SIZE;
                    int y = at / SIZE;

                    if (IsInDisc(x, y, 36))
                        return (R: (byte)220, G: (byte)110, B: (byte)35, A: (byte)255);

                    float t = y / (float)(SIZE - 1);
                    int jitter = noise.Next(-4, 5);
                    return (R: ClampByte(40 + (t * 60) + jitter), G: ClampByte(60 + (t * 65) + jitter),
                        B: ClampByte(90 + (t * 75) + jitter), A: (byte)255);
                }
            )
            .SelectMany(pixel => new[] { pixel.R, pixel.G, pixel.B, pixel.A });
        IReadOnlyList<IReadOnlyList<Vector2>> strokes = Inker.Draw(new Picture(SIZE, SIZE, pixels.ToArray()));
        strokes.ShouldNotBeEmpty();
        strokes.SelectMany(stroke => stroke).ShouldAllBe(place => place.Length() < 46);

        static byte ClampByte(float value)
        {
            return (byte)Math.Clamp((int)MathF.Round(value), 0, 255);
        }
    }

    [Fact]
    public void KeepsEdgeTouchingSubject()
    {
        // Dark torso touching the bottom border on a bright sheet must stay in the subject mask.
        IReadOnlyList<IReadOnlyList<Vector2>> strokes = Draw((x, y) =>
            y > 35 && Math.Abs(x - (SIZE / 2)) < 32 ? (byte.MinValue, byte.MinValue, byte.MinValue, (byte)255) : white
        );
        strokes.ShouldNotBeEmpty();
        strokes.SelectMany(stroke => stroke).ShouldContain(place => place.Y > 40);
    }

    [Fact]
    public void PictureHashMatchesIdenticalImagesAndDiffersOnChange()
    {
        Picture first = new(2, 2, [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255]);
        Picture copy = new(2, 2, [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255]);
        Picture reshaped = new(1, 4, [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255]);
        Picture tinted = new(2, 2, [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 13, 255]);

        string hash = first.Hash();
        hash.Length.ShouldBe(32);
        hash.ShouldBe(hash.ToLowerInvariant());
        copy.Hash().ShouldBe(hash);
        reshaped.Hash().ShouldNotBe(hash);
        tinted.Hash().ShouldNotBe(hash);
    }

    private static bool IsInDisc(int x, int y, float radius)
    {
        return Vector2.Distance(new Vector2(x, y), new Vector2(SIZE / 2f)) < radius;
    }

    private static IReadOnlyList<IReadOnlyList<Vector2>> Draw(
        Func<int, int, (byte, byte, byte, byte)> color,
        int detail = Inker.DEFAULT_DETAIL
    )
    {
        IEnumerable<byte> pixels = Enumerable
            .Range(0, SIZE * SIZE)
            .Select(at => color(at % SIZE, at / SIZE))
            .SelectMany(its => new[] { its.Item1, its.Item2, its.Item3, its.Item4 });
        return Inker.Draw(new Picture(SIZE, SIZE, pixels.ToArray()), detail);
    }
}
