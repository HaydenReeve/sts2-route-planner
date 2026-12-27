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
    ///     The work that every sticker waits for. One picture at a time leaves the game its speed.
    /// </summary>
    private static Task before = Task.CompletedTask;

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
    public IReadOnlyList<IReadOnlyList<Vector2>>? At(int size)
    {
        if (!sizes.TryGetValue(size, out Task<IReadOnlyList<IReadOnlyList<Vector2>>>? work))
            sizes[size] = work = Later(() => Ink(size));

        return work.IsCompletedSuccessfully ? work.Result : null;
    }

    /// <summary>
    ///     Does this work on another thread, after all the work that came before.
    /// </summary>
    public static Task<T> Later<T>(Func<T> work)
    {
        Task<T> task = before.ContinueWith(_ => work(), TaskScheduler.Default);
        before = task;
        return task;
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
    ///     Cuts away the empty sides, then fits the longer one to the size. An empty picture gives
    ///     nothing.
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
