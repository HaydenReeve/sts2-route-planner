using System;
using System.Collections.Generic;

using Godot;

using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Layout;
using RoutePlanner.Localization;

using Place = System.Numerics.Vector2;

namespace RoutePlanner.Display;

/// <summary>
///     Lets a sticker follow the mouse until the player clicks, or the left stick until they press the
///     select button. It covers the map in the meantime, so that no press picks a room or draws. The
///     map still scrolls.
/// </summary>
internal sealed class StickerPlacer
{
    private const int FIRST_SIZE = 3;

    /// <summary>
    ///     How long a message stays when nothing follows the mouse.
    /// </summary>
    private const double SECONDS_PER_NOTICE = 3;

    /// <summary>
    ///     How far a controller moves the sticker in a second, which is the speed of the game's own pen.
    /// </summary>
    private const float SPEED = 700;

    /// <summary>
    ///     The longer side of the sticker, in the map's own units. A room's picture is about 70 wide.
    /// </summary>
    private static readonly int[] sizes = [80, 110, 140, 170, 210, 260, 320];

    private readonly WholeActView act;
    private readonly Control cover = new() { Name = "RoutePlannerStickerCover", Visible = false };
    private readonly NMapDrawings drawings;
    private readonly PanelContainer hint;
    private readonly Label hintText;

    /// <summary>
    ///     A <see cref="Node2D"/>, because it takes on the place and the size of the map.
    /// </summary>
    private readonly Node2D preview = new();

    private readonly NMapScreen screen;

    /// <summary>
    ///     The controller's button that puts the sticker down, as on the ring.
    /// </summary>
    private readonly TextureRect select = new()
    {
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        MouseFilter = Control.MouseFilterEnum.Ignore,
        Size = new Vector2(StickRing.BUTTON_SIZE, StickRing.BUTTON_SIZE),
    };

    private readonly Action<IReadOnlyList<IReadOnlyList<Place>>, Place> stamp;
    private readonly PanelContainer time;
    private readonly Label timeText;

    /// <summary>
    ///     The middle of the sticker, on the cover.
    /// </summary>
    private Vector2 middle;

    private double noticeLeft;
    private Color pen;

    /// <summary>
    ///     Where the mouse went down, while it is down. The game drags the map from there.
    /// </summary>
    private Vector2? pressedAt;

    private int size = FIRST_SIZE;
    private Sticker? sticker;

    /// <summary>
    ///     The strokes that follow the mouse. They keep the last size until the new one is ready.
    /// </summary>
    private IReadOnlyList<IReadOnlyList<Place>> strokes = [];

    public bool IsOn => sticker is not null;

    /// <summary>
    ///     Whether the controller's focus is on the sticker.
    /// </summary>
    public bool HasFocus => cover.HasFocus();

    /// <param name="screen">The map screen.</param>
    /// <param name="act">The view of the map.</param>
    /// <param name="stamp">
    ///     Takes the strokes and the place of their middle when the player puts the sticker down. It also
    ///     stops this.
    /// </param>
    public StickerPlacer(NMapScreen screen, WholeActView act, Action<IReadOnlyList<IReadOnlyList<Place>>, Place> stamp)
    {
        (this.screen, this.act, this.stamp) = (screen, act, stamp);
        drawings = screen.Drawings;
        (time, timeText) = Style.Note(18);
        (hint, hintText) = Style.Note(19);

        screen.AddChild(cover);
        // The sidebar and the pen buttons stay in reach.
        screen.MoveChild(cover, screen.GetNode("TheMap").GetIndex() + 1);
        cover.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        cover.MouseForcePassScrollEvents = false;
        cover.GuiInput += input => Guard.Run(() => OnInput(input));
        // The game's own hotkeys can move the focus elsewhere, and its pen stops then too.
        cover.FocusExited += () => Guard.Run(Stop);
        cover.FocusNeighborTop = cover.FocusNeighborBottom
            = cover.FocusNeighborLeft = cover.FocusNeighborRight = cover.GetPath();
        cover.AddChild(preview);
        cover.AddChild(time);
        cover.AddChild(select);
        preview.Draw += () => Guard.Run(() => Style.DrawPen(preview, strokes, new Color(pen, 0.55f), 1));

        screen.AddChild(hint);
        hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        (hint.OffsetTop, hint.GrowHorizontal) = (100, Control.GrowDirection.Both);
        hint.Visible = false;
    }

    public void Start(Sticker its, Color color)
    {
        (sticker, pen, strokes, size) = (its, color, [], FIRST_SIZE);
        cover.Visible = true;
        cover.FocusMode = PlannerScreen.StepsByFocus ? Control.FocusModeEnum.All : Control.FocusModeEnum.None;
        middle = cover.Size / 2;
        select.Texture = NControllerManager.Instance?.InputType == InputType.Controller
            ? NInputManager.Instance?.GetHotkeyIcon(MegaInput.select)
            : null;

        if (PlannerScreen.StepsByFocus)
            cover.GrabFocus();

        Say(
            NControllerManager.Instance?.InputType switch
            {
                InputType.Controller => Phrases.Current.PlaceWithStick,
                InputType.KeyboardOnlyMode => string.Format(
                    Phrases.Current.PlaceWithKeys,
                    KeyFor(MegaInput.select),
                    KeyFor(MegaInput.cancel)
                ),
                _ => Phrases.Current.Place,
            }
        );
        Tick(0);
    }

    public void Stop()
    {
        if (sticker is null)
            return;

        // The game would go on dragging the map without this.
        if (pressedAt is not null)
        {
            using InputEventMouseButton release = new();
            release.ButtonIndex = MouseButton.Left;
            screen._GuiInput(release);
        }

        (sticker, strokes, pressedAt) = (null, [], null);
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
    ///     Moves the sticker to the mouse, or as the controller says. The game's own pen takes the mouse
    ///     back.
    /// </summary>
    public void Tick(double delta)
    {
        if (sticker is null)
        {
            if (noticeLeft > 0 && (noticeLeft -= delta) <= 0)
                hint.Visible = false;

            return;
        }

        if (drawings.GetLocalDrawingMode() != DrawingMode.None)
        {
            Stop();
            return;
        }

        if (sticker.At(sizes[size], true) is
                { } ready
            && !ReferenceEquals(ready, strokes))
            Take(ready);

        if (PlannerScreen.StepsByFocus)
            Walk((float)delta);
        else
            middle = cover.GetLocalMousePosition();

        Transform2D map = cover.GetGlobalTransform().AffineInverse() * drawings.GetGlobalTransform();
        preview.Transform = new Transform2D(map.X, map.Y, middle);
        time.Visible = select.Visible = strokes.Count > 0;
        Vector2 corner = (new Vector2(map.X.Length(), map.Y.Length()) * sizes[size]) / 2;
        time.Position = middle + new Vector2(corner.X, -corner.Y);
        select.Position = (middle + corner) - (select.Size / 2);
    }

    public void Remove()
    {
        cover.QueueFree();
        hint.QueueFree();
    }

    private static Key KeyFor(StringName action)
    {
        return NInputManager.Instance?.GetCurrentHotkey(action) ?? Key.None;
    }

    /// <summary>
    ///     Moves the sticker with the left stick, the D-pad, or the direction keys, as the game moves its
    ///     own pen. Past the top or the bottom of the screen, the map scrolls.
    /// </summary>
    private void Walk(float delta)
    {
        Vector2 way = NControllerManager.Instance!.GetLeftAnalogStickDirection();

        if (way.LengthSquared() < 0.01f)
        {
            way = NControllerManager.Instance.InputType == InputType.KeyboardOnlyMode
                ? Input.GetVector(MegaInput.left, MegaInput.right, MegaInput.up, MegaInput.down)
                : Input.GetVector(Controller.dPadLeft, Controller.dPadRight, Controller.dPadUp, Controller.dPadDown);
        }

        Vector2 wanted = middle + (way * SPEED * delta);
        middle = wanted.Clamp(Vector2.Zero, cover.Size);
        act.ScrollBy(middle.Y - wanted.Y);
    }

    private void Take(IReadOnlyList<IReadOnlyList<Place>> ready)
    {
        if (ready.Count == 0)
        {
            Stop();
            Say(Phrases.Current.UnreadablePicture);
            return;
        }

        strokes = ready;
        int messages = PenMessages.Pack(new Stamp(ready, Place.Zero).Strokes).Count;
        timeText.Text = string.Format(Phrases.Current.Seconds, $"{messages * PenMessages.SECONDS:0.0}");
        preview.QueueRedraw();
    }

    private void Resize(int by)
    {
        size = Math.Clamp(size + by, 0, sizes.Length - 1);
    }

    /// <summary>
    ///     Gives the game each press and move of the left mouse button. A drag then scrolls its map.
    /// </summary>
    private void OnInput(InputEvent input)
    {
        if (sticker is null)
            return;

        switch (input)
        {
            case InputEventPanGesture:
            case InputEventMouseMotion when pressedAt is not null:
                screen._GuiInput(input);
                break;

            case InputEventMouseButton click:
                OnClick(click);
                break;

            default:
                OnButton(input);
                break;
        }
    }

    /// <summary>
    ///     Acts as the button comes up, so the map underneath never gets half a click.
    /// </summary>
    private void OnClick(InputEventMouseButton click)
    {
        switch (click.ButtonIndex)
        {
            case MouseButton.WheelUp when click.Pressed:
                Resize(1);
                break;

            case MouseButton.WheelDown when click.Pressed:
                Resize(-1);
                break;

            case MouseButton.Right when !click.Pressed:
                Stop();
                break;

            case MouseButton.Left when click.Pressed:
                pressedAt = click.GlobalPosition;
                screen._GuiInput(click);
                break;

            case MouseButton.Left when pressedAt is
                { } from:
                pressedAt = null;
                screen._GuiInput(click);

                if (click.GlobalPosition.DistanceTo(from) <= PlannerScreen.DRAG_DISTANCE)
                    PutDown();

                break;
        }
    }

    private void OnButton(InputEvent input)
    {
        if (input.IsActionPressed(MegaInput.select))
            PutDown();
        else if (input.IsActionPressed(MegaInput.altUp))
            Resize(1);
        else if (input.IsActionPressed(MegaInput.altDown))
            Resize(-1);
    }

    private void PutDown()
    {
        if (strokes.Count == 0)
            return;

        Vector2 place = cover.GetGlobalTransform() * middle;
        stamp(strokes, (drawings.GetGlobalTransform().AffineInverse() * place).ToLayout());
    }
}
