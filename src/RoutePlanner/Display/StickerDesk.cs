using System;
using System.Collections.Generic;
using System.IO;

using Godot;

using HarmonyLib;

using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

using RoutePlanner.Layout;
using RoutePlanner.Localization;

using Vector2 = System.Numerics.Vector2;

namespace RoutePlanner.Display;

/// <summary>
///     Puts the player's own pictures on the map as pen strokes: the tray, the sticker at the mouse,
///     and the pen that draws it.
/// </summary>
internal sealed class StickerDesk
{
    /// <summary>
    ///     Every action of the game's own back button. One press can send more than one of them.
    /// </summary>
    private static readonly StringName[] backs = [MegaInput.cancel, MegaInput.pauseAndBack, MegaInput.back];

    private static readonly AccessTools.FieldRef<NMapScreen, NMapDrawingInput?> penInHandOf
        = AccessTools.FieldRefAccess<NMapScreen, NMapDrawingInput?>("_drawingInput");

    private readonly Action goBack;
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
    ///     Whether the back button belongs to the stickers now.
    /// </summary>
    private bool holdsBack;

    /// <summary>
    ///     Whether a sticker went away since the last frame.
    /// </summary>
    private bool rubbedOut;

    private bool wentBack;

    /// <summary>
    ///     Whether the pen is on the map right now, within one call.
    /// </summary>
    public bool IsDrawing => pen.IsDown;

    /// <summary>
    ///     Whether the player or the pen has something to do before the next room.
    /// </summary>
    public bool IsBusy => IsOpen || pen.HasMore;

    private bool IsOpen => tray.IsOpen || placer.IsOn;

    public StickerDesk(NMapScreen screen)
    {
        this.screen = screen;
        goBack = () => wentBack = true;
        pen = new MapPen(screen.Drawings);
        placer = new StickerPlacer(screen, Put);
        tray = new StickerTray(screen, Toggle, Pick, Discard, () => _ = Paste(), RubOutLast);
    }

    /// <summary>
    ///     Reads the player's colour from the run.
    /// </summary>
    public void OnMapSet(MapNodes nodes)
    {
        color = nodes.PenColor;
    }

    /// <summary>
    ///     Closes everything when the player changes between the mouse and a controller, as the game puts
    ///     its own pen away.
    /// </summary>
    public void OnControlModeChanged()
    {
        Close();
        tray.SetFocusable(PlannerScreen.StepsByFocus);
    }

    /// <summary>
    ///     Loads the copied picture onto the cursor. Returns true when the map screen is visible and
    ///     active, including when it shows the copy-first hint or a folder error.
    /// </summary>
    public bool Paste()
    {
        if (!screen.IsVisibleInTree() || !ActiveScreenContext.Instance.IsCurrent(screen))
            return false;

        UseFolder(() =>
            {
                if (shelf.Paste() is
                    { } sticker)
                    Pick(sticker);
                else
                    placer.Say(Phrases.Current.CopyFirst);
            }
        );
        return true;
    }

    /// <summary>
    ///     Draws the strokes that are due, and says whether the map has a new sticker, or one less.
    /// </summary>
    /// <param name="delta">The seconds since the last frame.</param>
    /// <param name="mayDraw">
    ///     Whether the pen is free. The route goes first.
    /// </param>
    public bool Tick(double delta, bool mayDraw)
    {
        if (wentBack)
            Close();

        bool placed = placer.IsOn;
        placer.Tick(delta);

        // A picture that can't be read takes the focus away with it.
        if (placed && !placer.IsOn && screen.GetViewport().GuiGetFocusOwner() is null)
            screen.DefaultFocusedControl.TryGrabFocus();

        tray.Tick(placer.IsOn, stamps.Count > 0);
        HoldBack(IsOpen);
        bool changed = (mayDraw && pen.Tick(delta) && !pen.HasMore) || rubbedOut;
        rubbedOut = false;
        return changed;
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
    ///     Closes the tray and lets go of the sticker at the mouse. A controller's focus goes back to the
    ///     map.
    /// </summary>
    public void Close()
    {
        wentBack = false;
        bool focused = tray.HasFocus || placer.HasFocus;
        tray.Close();
        placer.Stop();

        if (focused)
            screen.DefaultFocusedControl.TryGrabFocus();
    }

    /// <summary>
    ///     Closes everything, and gives the back button to the game again.
    /// </summary>
    public void Leave()
    {
        Close();
        HoldBack(false);
    }

    public void Remove()
    {
        Leave();
        placer.Remove();
        tray.Remove();
    }

    /// <summary>
    ///     Puts the stickers in front of the game's back button while there is something to close. The
    ///     newest listener gets the press. The closing waits for the next frame, so the other actions of
    ///     the same press come here too.
    /// </summary>
    private void HoldBack(bool holds)
    {
        if (holds == holdsBack
            || NHotkeyManager.Instance is not
                { } hotkeys)
            return;

        holdsBack = holds;

        foreach (StringName action in backs)
        {
            if (holds)
                hotkeys.PushHotkeyPressedBinding(action, screen, goBack);
            else
                _ = hotkeys.RemoveHotkeyPressedBinding(action, screen, goBack);
        }
    }

    private void Toggle()
    {
        bool open = !IsOpen;
        Close();

        if (!open)
            return;

        PutPenAway();
        UseFolder(shelf.Refresh);
        tray.Open(shelf.Stickers, color);
    }

    /// <summary>
    ///     Does something with the player's folder. A folder that can't be used costs only the stickers.
    /// </summary>
    private void UseFolder(Action work)
    {
        try
        {
            work();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"[RoutePlanner] Can't use the sticker folder: {ex}");
            placer.Say(Phrases.Current.NoFolder);
        }
    }

    /// <summary>
    ///     Puts the game's own pen or eraser away, because it draws on every press.
    /// </summary>
    private void PutPenAway()
    {
        penInHandOf(screen)?.StopDrawing();
    }

    private void Pick(Sticker sticker)
    {
        PutPenAway();
        // The placer takes the focus before the tray lets go of it.
        placer.Start(sticker, color);
        tray.Close();
    }

    private bool Discard(Sticker sticker)
    {
        bool gone = false;
        UseFolder(() =>
            {
                shelf.Remove(sticker);
                gone = true;
            }
        );
        return gone;
    }

    private void Put(IReadOnlyList<IReadOnlyList<Vector2>> strokes, Vector2 middle)
    {
        Stamp stamp = new(strokes, middle);
        stamps.Push(stamp);
        pen.Change(_ => true, stamp.Strokes);
        Close();
    }

    private void RubOutLast()
    {
        if (screen.Drawings.IsLocalDrawing() || !stamps.TryPop(out Stamp? stamp))
            return;

        HashSet<PenStroke> undrawn = [.. stamp.Strokes];
        pen.Change(stroke => !undrawn.Contains(stroke), []);
        // The eraser can cut the player's other marks. Nothing may come between it and the pen that
        // brings them back.
        pen.DrawNow(stamp.RubOut(pen.OwnStrokes()));
        rubbedOut = true;
    }
}
