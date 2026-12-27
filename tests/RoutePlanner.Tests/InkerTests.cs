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
            .Where(stroke => stroke.Count == 2)
            .Select(stroke => (stroke[0] + stroke[1]) / 2)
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
        strokes.SelectMany(stroke => stroke).ShouldAllBe(place => place.Length() < 44);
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

    private static bool IsInDisc(int x, int y, float radius)
    {
        return Vector2.Distance(new Vector2(x, y), new Vector2(SIZE / 2f)) < radius;
    }

    private static IReadOnlyList<IReadOnlyList<Vector2>> Draw(Func<int, int, (byte, byte, byte, byte)> color)
    {
        IEnumerable<byte> pixels = Enumerable
            .Range(0, SIZE * SIZE)
            .Select(at => color(at % SIZE, at / SIZE))
            .SelectMany(its => new[] { its.Item1, its.Item2, its.Item3, its.Item4 });
        return Inker.Draw(new Picture(SIZE, SIZE, pixels.ToArray()));
    }
}
