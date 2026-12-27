using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Godot;

namespace RoutePlanner.Display;

/// <summary>
///     The player's stickers: every picture in one folder beside the game's saves, newest first.
/// </summary>
internal sealed class StickerShelf
{
    private static readonly string folder = Path.Combine(OS.GetUserDataDir(), "route-planner", "stickers");
    private static readonly string[] endings = [".png", ".jpg", ".jpeg", ".webp", ".bmp"];

    public IReadOnlyList<Sticker> Stickers { get; private set; } = [];

    /// <summary>
    ///     Reads the folder again. A picture that hasn't changed keeps the strokes it has.
    /// </summary>
    public void Refresh()
    {
        _ = Directory.CreateDirectory(folder);
        Stickers = new DirectoryInfo(folder)
            .EnumerateFiles()
            .Where(file => endings.Contains(file.Extension.ToLowerInvariant()))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Select(file =>
                Stickers.FirstOrDefault(old => old.Path == file.FullName && old.Changed == file.LastWriteTimeUtc)
                ?? new Sticker(file.FullName, file.LastWriteTimeUtc)
            )
            .ToList();
    }

    /// <summary>
    ///     Keeps the copied picture in the folder and returns its sticker, or nothing when the player has
    ///     copied something else.
    /// </summary>
    public static Sticker? Paste()
    {
        if (!DisplayServer.ClipboardHasImage()
            || DisplayServer.ClipboardGetImage() is not
                { } image)
            return null;

        _ = Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, $"pasted-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png");
        _ = Sticker.Later(() => image.SavePng(path));
        return new Sticker(path, DateTime.MinValue);
    }

    /// <summary>
    ///     Moves a picture to the recycle bin, and says whether that worked.
    /// </summary>
    public static bool Remove(Sticker sticker)
    {
        return OS.MoveToTrash(sticker.Path) == Error.Ok;
    }

    /// <summary>
    ///     Shows the folder in the player's file manager.
    /// </summary>
    public static void OpenFolder()
    {
        _ = Directory.CreateDirectory(folder);
        _ = OS.ShellOpen(folder);
    }
}
