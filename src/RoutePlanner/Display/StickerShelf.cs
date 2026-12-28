using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Godot;

using RoutePlanner.Stickers;

namespace RoutePlanner.Display;

/// <summary>
///     The player's stickers: every picture in one folder beside the game's saves, newest first.
/// </summary>
internal sealed class StickerShelf
{
    private static readonly string folder = Path.Combine(OS.GetUserDataDir(), "route-planner", "stickers");
    private static readonly string removed = Path.Combine(OS.GetUserDataDir(), "route-planner", "removed");
    private static readonly string[] endings = [".png", ".jpg", ".jpeg", ".webp", ".bmp"];

    private List<Sticker> stickers = [];

    public IReadOnlyList<Sticker> Stickers => stickers;

    /// <summary>
    ///     Reads the folder again. A picture that hasn't changed keeps the strokes it has.
    /// </summary>
    public void Refresh()
    {
        _ = Directory.CreateDirectory(folder);
        stickers = new DirectoryInfo(folder)
            .EnumerateFiles()
            .Where(file => endings.Contains(file.Extension.ToLowerInvariant()))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Select(file =>
                {
                    if (stickers.FirstOrDefault(old =>
                            old.Path == file.FullName
                            && (old.Changed == file.LastWriteTimeUtc || old.Changed == DateTime.MinValue)
                        ) is
                        { } kept)
                    {
                        kept.Changed = file.LastWriteTimeUtc;
                        return kept;
                    }

                    return new Sticker(file.FullName, file.LastWriteTimeUtc);
                }
            )
            .ToList();
    }

    /// <summary>
    ///     Saves the clipboard picture under its content hash, or reuses an existing paste with the same
    ///     hash, and returns its sticker. Returns null when the clipboard has no image.
    /// </summary>
    public Sticker? Paste()
    {
        if (!DisplayServer.ClipboardHasImage()
            || DisplayServer.ClipboardGetImage() is not
                { } image)
            return null;

        bool ownershipTransferred = false;

        try
        {
            if (image.IsCompressed())
                _ = image.Decompress();

            image.Convert(Image.Format.Rgba8);
            string hash = new Picture(image.GetWidth(), image.GetHeight(), image.GetData()).Hash();
            string path = Path.Combine(folder, $"pasted-{hash}.png");

            if (stickers.FirstOrDefault(sticker => sticker.Path == path) is
                { } loaded)
                return loaded;

            if (File.Exists(path))
            {
                Sticker existing = new(path, File.GetLastWriteTimeUtc(path));
                stickers.Insert(0, existing);
                return existing;
            }

            _ = Directory.CreateDirectory(folder);
            Sticker.Save(image, path);
            ownershipTransferred = true;
            Sticker created = new(path, DateTime.MinValue);
            stickers.Insert(0, created);
            return created;
        }
        finally
        {
            if (!ownershipTransferred)
                image.Dispose();
        }
    }

    /// <summary>
    ///     Moves a picture to a folder beside the stickers, where the player can get it back. Godot's
    ///     recycle bin call starts another program on Linux, and the Workshop's rules forbid that.
    /// </summary>
    public void Remove(Sticker sticker)
    {
        _ = Directory.CreateDirectory(removed);
        string name = $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Path.GetFileName(sticker.Path)}";
        File.Move(sticker.Path, Path.Combine(removed, name));
        _ = stickers.Remove(sticker);
    }
}
