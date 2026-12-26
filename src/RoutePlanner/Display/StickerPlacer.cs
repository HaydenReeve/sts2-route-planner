using System;
using System.Collections.Generic;

using Godot;

using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Layout;

using Place = System.Numerics.Vector2;

namespace RoutePlanner.Display;

/// <summary>
///     Lets a sticker follow the mouse until the player clicks. It covers the map in the meantime, so
///     that no click picks a room, draws, or scrolls.
/// </summary>
internal sealed class StickerPlacer
{
    private const int FIRST_SIZE = 3;

    /// <summary>
    ///     How long a message stays when nothing follows the mouse.
    /// </summary>
    private const double SECONDS_PER_NOTICE = 3;

    /// <summary>
    ///     The longer side of the sticker, in the map's own units. A room's picture is about 70 wide.
    /// </summary>
    private static readonly int[] sizes = [80, 110, 140, 170, 210, 260, 320];

    private readonly Control cover = new() { Name = "RoutePlannerStickerCover", Visible = false };
    private readonly NMapDrawings drawings;
    private readonly PanelContainer hint;
    private readonly Label hintText;

    /// <summary>
    ///     A <see cref="Node2D"/>, because it takes on the place and the size of the map.
    /// </summary>
    private readonly Node2D preview = new();

    private readonly NMapScreen screen;
    private readonly Action<IReadOnlyList<IReadOnlyList<Place>>, Place> stamp;
    private readonly PanelContainer time;
    private readonly Label timeText;

    private double noticeLeft;
    private Color pen;
    private int size = FIRST_SIZE;
    private Sticker? sticker;

    /// <summary>
    ///     The strokes that follow the mouse. They keep the last size until the new one is ready.
    /// </summary>
    private IReadOnlyList<IReadOnlyList<Place>> strokes = [];

    public bool IsOn => sticker is not null;

    /// <param name="screen">The map screen.</param>
    /// <param name="stamp">
    ///     Takes the strokes and the place of their middle when the player clicks.
    /// </param>
    public StickerPlacer(NMapScreen screen, Action<IReadOnlyList<IReadOnlyList<Place>>, Place> stamp)
    {
        (this.screen, this.stamp) = (screen, stamp);
        drawings = screen.Drawings;
        (time, timeText) = Style.Note(18);
        (hint, hintText) = Style.Note(19);

        screen.AddChild(cover);
        // The sidebar and the pen buttons stay in reach.
        screen.MoveChild(cover, screen.GetNode("TheMap").GetIndex() + 1);
        cover.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        cover.MouseForcePassScrollEvents = false;
        cover.GuiInput += input => Guard.Run(() => OnInput(input));
        cover.AddChild(preview);
        cover.AddChild(time);
        preview.Draw += () => Guard.Run(() => Style.DrawPen(preview, strokes, new Color(pen, 0.55f), 1));

        screen.AddChild(hint);
        hint.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        (hint.OffsetTop, hint.GrowHorizontal) = (100, Control.GrowDirection.Both);
        hint.Visible = false;
    }

    public void Start(Sticker its, Color color)
    {
        (sticker, pen, strokes, size) = (its, color, [], FIRST_SIZE);
        cover.Visible = true;
        Say("Click: stamp    Wheel: size    Right-click: cancel");
        Tick(0);
    }

    public void Stop()
    {
        (sticker, strokes) = (null, []);
        (cover.Visible, hint.Visible, noticeLeft) = (false, false, 0);
    }

    /// <summary>
    ///     Shows a short message at the top of the map.
    /// </summary>
    public void Say(string text)
    {
        (hintText.Text, hint.Visible, noticeLeft) = (text, true, SECONDS_PER_NOTICE);
    }

    /// <summary>
    ///     Moves the sticker to the mouse. The game's own pen takes the mouse back.
    /// </summary>
    public void Tick(double delta)
    {
        if (sticker is null)
        {
            if (noticeLeft > 0 && (noticeLeft -= delta) <= 0)
                hint.Visible = false;

            return;
        }

        if (!screen.IsVisibleInTree() || drawings.GetLocalDrawingMode() != DrawingMode.None)
        {
            Stop();
            return;
        }

        if (sticker.At(sizes[size]) is
                { } ready
            && !ReferenceEquals(ready, strokes))
            Take(ready);

        Transform2D map = cover.GetGlobalTransform().AffineInverse() * drawings.GetGlobalTransform();
        Vector2 mouse = cover.GetLocalMousePosition();
        preview.Transform = new Transform2D(map.X, map.Y, mouse);
        time.Visible = strokes.Count > 0;
        time.Position = mouse + ((new Vector2(map.X.Length(), -map.Y.Length()) * sizes[size]) / 2);
    }

    public void Remove()
    {
        cover.QueueFree();
        hint.QueueFree();
    }

    private void Take(IReadOnlyList<IReadOnlyList<Place>> ready)
    {
        if (ready.Count == 0)
        {
            Stop();
            Say("The planner can’t read that picture.");
            return;
        }

        strokes = ready;
        int messages = PenMessages.Pack(new Stamp(ready, Place.Zero).Strokes).Count;
        timeText.Text = $"{messages * PenMessages.SECONDS:0.0} s";
        preview.QueueRedraw();
    }

    /// <summary>
    ///     Acts as the button comes up, so the map underneath never gets half a click.
    /// </summary>
    private void OnInput(InputEvent input)
    {
        if (input is not InputEventMouseButton click || sticker is null)
            return;

        switch (click.ButtonIndex)
        {
            case MouseButton.WheelUp when click.Pressed:
                size = Math.Min(size + 1, sizes.Length - 1);
                break;

            case MouseButton.WheelDown when click.Pressed:
                size = Math.Max(size - 1, 0);
                break;

            case MouseButton.Right when !click.Pressed:
                Stop();
                break;

            case MouseButton.Left when !click.Pressed && strokes.Count > 0:
                Vector2 middle = drawings.GetGlobalTransform().AffineInverse() * cover.GetGlobalMousePosition();
                stamp(strokes, middle.ToLayout());
                Stop();
                break;
        }
    }
}
