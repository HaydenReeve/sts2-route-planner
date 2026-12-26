using System.Collections.Generic;

using Godot;

using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

using RoutePlanner.Layout;

using Vector2 = System.Numerics.Vector2;

namespace RoutePlanner.Display;

/// <summary>
///     Puts the player's own pictures on the map as pen strokes: the tray, the sticker at the mouse,
///     and the pen that draws it.
/// </summary>
internal sealed class StickerDesk
{
    private readonly MapPen pen;
    private readonly StickerPlacer placer;
    private readonly NMapScreen screen;
    private readonly StickerShelf shelf = new();

    /// <summary>
    ///     The stickers on this map, the last one on top.
    /// </summary>
    private readonly Stack<Stamp> stamps = [];

    private readonly StickerTray tray;

    private Color color = Style.Danger;

    /// <summary>
    ///     Whether the pen is on the map right now, within one call.
    /// </summary>
    public bool IsDrawing => pen.IsDown;

    /// <summary>
    ///     Whether the player or the pen has something to do before the next room.
    /// </summary>
    public bool IsBusy => tray.IsOpen || placer.IsOn || pen.HasMore;

    public StickerDesk(NMapScreen screen)
    {
        this.screen = screen;
        pen = new MapPen(screen.Drawings);
        placer = new StickerPlacer(screen, Put);
        tray = new StickerTray(screen, Toggle, Pick, StickerShelf.OpenFolder, RubOutLast);
    }

    /// <summary>
    ///     Reads the player's colour from the run.
    /// </summary>
    public void OnMapSet(MapNodes nodes)
    {
        color = nodes.PenColor;
    }

    /// <summary>
    ///     Takes a picture that the player copied, and lets it follow the mouse.
    /// </summary>
    public void Paste()
    {
        if (!screen.IsVisibleInTree() || !ActiveScreenContext.Instance.IsCurrent(screen))
            return;

        if (StickerShelf.Paste() is
            { } sticker)
            Pick(sticker);
        else
            placer.Say("Copy a picture first, then paste it here.");
    }

    /// <summary>
    ///     Draws the strokes that are due, and says whether a sticker has just been finished.
    /// </summary>
    /// <param name="delta">The seconds since the last frame.</param>
    /// <param name="mayDraw">
    ///     Whether the pen is free. The route goes first.
    /// </param>
    public bool Tick(double delta, bool mayDraw)
    {
        if (tray.IsOpen && !screen.IsVisibleInTree())
            tray.Close();

        placer.Tick(delta);
        tray.Tick(placer.IsOn, stamps.Count > 0);
        return mayDraw && pen.Tick(delta) && !pen.HasMore;
    }

    /// <summary>
    ///     Forgets the stickers, because the game clears the map.
    /// </summary>
    public void Forget()
    {
        pen.Take([]);
        stamps.Clear();
    }

    /// <summary>
    ///     Closes the tray and lets go of the sticker at the mouse.
    /// </summary>
    public void Close()
    {
        tray.Close();
        placer.Stop();
    }

    public void Remove()
    {
        placer.Remove();
        tray.Remove();
    }

    private void Toggle()
    {
        bool open = !tray.IsOpen && !placer.IsOn;
        Close();

        if (!open)
            return;

        shelf.Refresh();
        tray.Open(shelf.Stickers, color);
    }

    private void Pick(Sticker sticker)
    {
        tray.Close();
        placer.Start(sticker, color);
    }

    private void Put(IReadOnlyList<IReadOnlyList<Vector2>> strokes, Vector2 middle)
    {
        Stamp stamp = new(strokes, middle);
        stamps.Push(stamp);
        pen.Change(_ => true, stamp.Strokes);
    }

    private void RubOutLast()
    {
        if (!stamps.TryPop(out Stamp? stamp))
            return;

        HashSet<PenStroke> undrawn = [.. stamp.Strokes];
        pen.Change(stroke => !undrawn.Contains(stroke), stamp.RubOut(pen.OwnStrokes()));
    }
}
