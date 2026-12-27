using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using Godot;

using MegaCrit.Sts2.Core.Logging;

using RoutePlanner.Stickers;

using Vector2 = System.Numerics.Vector2;

namespace RoutePlanner.Display;

/// <summary>
///     One picture from the player's folder, as pen strokes in each size they ask for.
/// </summary>
internal sealed class Sticker(string path, DateTime changed)
{
    private static readonly IReadOnlyList<IReadOnlyList<Vector2>> nothing = [];

    /// <summary>
    ///     The tray's work so far. One picture at a time leaves the game its speed.
    /// </summary>
    private static Task before = Task.CompletedTask;

    /// <summary>
    ///     The pasted pictures on their way to the folder.
    /// </summary>
    private static Task saving = Task.CompletedTask;

    private readonly Dictionary<int, Task<IReadOnlyList<IReadOnlyList<Vector2>>>> sizes = [];

    public string Path => path;

    public DateTime Changed => changed;

    /// <summary>
    ///     The strokes at a size, measured from the middle, or nothing while they aren't ready. A picture
    ///     that can't be read has no strokes.
    /// </summary>
    /// <param name="size">
    ///     The longer side, in the map's own units.
    /// </param>
    /// <param name="isNext">
    ///     Whether the player waits for this one, so it goes ahead of the tray's pictures.
    /// </param>
    public IReadOnlyList<IReadOnlyList<Vector2>>? At(int size, bool isNext = false)
    {
        if (!sizes.TryGetValue(size, out Task<IReadOnlyList<IReadOnlyList<Vector2>>>? work))
        {
            work = (isNext ? saving : Task.WhenAll(before, saving)).ContinueWith(_ => Ink(size), TaskScheduler.Default);
            sizes[size] = work;

            if (!isNext)
                before = work;
        }

        return work.IsCompletedSuccessfully ? work.Result : null;
    }

    /// <summary>
    ///     Saves a picture on another thread. Every sticker that starts later waits for it.
    /// </summary>
    public static void Save(Image image, string path)
    {
        saving = saving.ContinueWith(_ => image.SavePng(path), TaskScheduler.Default);
    }

    private IReadOnlyList<IReadOnlyList<Vector2>> Ink(int size)
    {
        try
        {
            using Image image = new();
            Error error = image.Load(path);

            if (error == Error.Ok)
            {
                return Shrink(image, size) is
                    { } picture
                    ? Inker.Draw(picture)
                    : nothing;
            }

            Log.Warn($"[RoutePlanner] Can't read a sticker: {error}");
        }
        catch (Exception ex)
        {
            Log.Warn($"[RoutePlanner] Can't draw a sticker: {ex}");
        }

        return nothing;
    }

    /// <summary>
    ///     Cuts away the empty sides, then fits the longer one to the size. An empty picture has no
    ///     strokes.
    /// </summary>
    private static Picture? Shrink(Image image, int size)
    {
        if (image.IsCompressed())
            _ = image.Decompress();

        image.Convert(Image.Format.Rgba8);
        Rect2I used = image.GetUsedRect();

        if (!used.HasArea())
            return null;

        using Image cut = image.GetRegion(used);
        float scale = size / (float)Math.Max(used.Size.X, used.Size.Y);
        (int width, int height) = ((int)MathF.Ceiling(used.Size.X * scale), (int)MathF.Ceiling(used.Size.Y * scale));
        // Empty pixels have a colour too, which would darken the rim.
        cut.FixAlphaEdges();
        cut.Resize(width, height, Image.Interpolation.Lanczos);
        return new Picture(width, height, cut.GetData());
    }
}
