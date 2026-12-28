using System;
using System.Collections.Generic;
using System.Linq;

using Godot;

using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Layout;
using RoutePlanner.Localization;
using RoutePlanner.Stickers;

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
    private const int HINT_TEXT = 19;

    /// <summary>
    ///     How long a message stays when nothing follows the mouse.
    /// </summary>
    private const double SECONDS_PER_NOTICE = 3;

    /// <summary>
    ///     How far a controller moves the sticker in a second, which is the speed of the game's own pen.
    /// </summary>
    private const float SPEED = 700;

    /// <summary>
    ///     How long the right stick has to stay on one side before the sticker turns again, and the time
    ///     between turns after that.
    /// </summary>
    private const double SECONDS_TO_REPEAT = 0.35;

    private const double SECONDS_PER_TURN = 0.1;

    /// <summary>
    ///     The game's actions for the discard pile and the draw pile turn and flip the sticker here. The
    ///     map has no use for them, and each already has a key, a controller button, and a place in the
    ///     game's settings.
    /// </summary>
    private static readonly StringName turnAction = MegaInput.viewDiscardPile;

    private static readonly StringName flipAction = MegaInput.viewDrawPile;

    /// <summary>
    ///     The game's deck and exhaust-pile tab actions lower and raise sticker detail here.
    /// </summary>
    private static readonly StringName lessDetailAction = MegaInput.viewDeckAndTabLeft;

    private static readonly StringName moreDetailAction = MegaInput.viewExhaustPileAndTabRight;

    /// <summary>
    ///     The longer side of the sticker, in the map's own units. A room's picture is about 70 wide.
    /// </summary>
    private static readonly int[] sizes = [80, 110, 140, 170, 210, 260, 320, 420, 520, 640];

    private readonly WholeActView act;
    private readonly Control cover = new() { Name = "RoutePlannerStickerCover", Visible = false };
    private readonly Label detailText = Style.Text("", HINT_TEXT, Style.Cream, new Rect2());
    private readonly NMapDrawings drawings;
    private readonly Action flip;

    /// <summary>
    ///     The controller's button that flips the sticker, inside the hint.
    /// </summary>
    private readonly TextureRect flipIcon = HotkeyIcon();

    private readonly Label flipText = Style.Text("", HINT_TEXT, Style.Cream, new Rect2());
    private readonly PanelContainer hint = Style.Sheet(8);
    private readonly Label hintText = Style.Text("", HINT_TEXT, Style.Cream, new Rect2());
    private readonly Action lessDetail;
    private readonly TextureRect lessDetailIcon = HotkeyIcon();
    private readonly Action moreDetail;
    private readonly TextureRect moreDetailIcon = HotkeyIcon();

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
    private readonly Action turn;

    private bool hasRendered;
    private int lastMessages;

    /// <summary>
    ///     The middle of the sticker, on the cover.
    /// </summary>
    private Vector2 middle;

    private double noticeLeft;
    private Color pen;

    /// <summary>
    ///     The strokes of the picture before the player turns or flips it. They keep the last size until
    ///     the new one is ready.
    /// </summary>
    private IReadOnlyList<IReadOnlyList<Place>> picture = [];

    private Pose pose;

    /// <summary>
    ///     Where the mouse went down, while it is down. The game drags the map from there.
    /// </summary>
    private Vector2? pressedAt;

    /// <summary>
    ///     How far the strokes reach from the middle in x and in y, either way.
    /// </summary>
    private Vector2 reach;

    private int size = FIRST_SIZE;
    private Sticker? sticker;

    /// <summary>The strokes that follow the mouse.</summary>
    private IReadOnlyList<IReadOnlyList<Place>> strokes = [];

    /// <summary>
    ///     The side that the right stick is on, and the seconds until it turns the sticker again.
    /// </summary>
    private int turnSide;

    private double turnWait;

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
        turn = () => Guard.Run(() => Turn(1));
        flip = () => Guard.Run(() => Lay(pose.Flip()));
        lessDetail = () => Guard.Run(() => ChangeDetail(-1));
        moreDetail = () => Guard.Run(() => ChangeDetail(1));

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

        HBoxContainer row = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddChild(hintText);
        row.AddChild(flipIcon);
        row.AddChild(flipText);
        row.AddChild(lessDetailIcon);
        row.AddChild(moreDetailIcon);
        row.AddChild(detailText);
        hint.AddChild(row);
        hint.MouseFilter = Control.MouseFilterEnum.Ignore;
        screen.AddChild(hint);
        hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
        (hint.OffsetTop, hint.GrowHorizontal) = (100, Control.GrowDirection.Both);
        hint.Visible = false;
    }

    public void Start(Sticker its, Color color)
    {
        (sticker, pen, picture, strokes) = (its, color, [], []);
        (size, hasRendered, lastMessages, pose, turnSide) = (FIRST_SIZE, false, 0, default(Pose), 0);
        cover.Visible = true;
        cover.FocusMode = PlannerScreen.StepsByFocus ? Control.FocusModeEnum.All : Control.FocusModeEnum.None;
        middle = cover.Size / 2;
        select.Texture = NControllerManager.Instance?.InputType == InputType.Controller
            ? NInputManager.Instance?.GetHotkeyIcon(MegaInput.select)
            : null;

        if (PlannerScreen.StepsByFocus)
            cover.GrabFocus();

        bool controller = NControllerManager.Instance?.InputType == InputType.Controller;
        Say(
            NControllerManager.Instance?.InputType switch
            {
                InputType.Controller => Phrases.Current.PlaceWithStick,
                InputType.KeyboardOnlyMode => string.Format(
                    Phrases.Current.PlaceWithKeys,
                    KeyFor(MegaInput.select),
                    KeyFor(turnAction),
                    KeyFor(flipAction),
                    KeyFor(lessDetailAction),
                    KeyFor(moreDetailAction),
                    KeyFor(MegaInput.cancel)
                ),
                _ => string.Format(Phrases.Current.Place, KeyFor(flipAction)),
            },
            controller ? NInputManager.Instance?.GetHotkeyIcon(flipAction) : null,
            controller ? NInputManager.Instance?.GetHotkeyIcon(lessDetailAction) : null,
            controller ? NInputManager.Instance?.GetHotkeyIcon(moreDetailAction) : null
        );
        NHotkeyManager.Instance?.PushHotkeyPressedBinding(turnAction, cover, turn);
        NHotkeyManager.Instance?.PushHotkeyPressedBinding(flipAction, cover, flip);
        NHotkeyManager.Instance?.PushHotkeyPressedBinding(lessDetailAction, cover, lessDetail);
        NHotkeyManager.Instance?.PushHotkeyPressedBinding(moreDetailAction, cover, moreDetail);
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

        _ = NHotkeyManager.Instance?.RemoveHotkeyPressedBinding(turnAction, cover, turn);
        _ = NHotkeyManager.Instance?.RemoveHotkeyPressedBinding(flipAction, cover, flip);
        _ = NHotkeyManager.Instance?.RemoveHotkeyPressedBinding(lessDetailAction, cover, lessDetail);
        _ = NHotkeyManager.Instance?.RemoveHotkeyPressedBinding(moreDetailAction, cover, moreDetail);
        (sticker, picture, strokes, pressedAt) = (null, [], [], null);
        (cover.Visible, hint.Visible, noticeLeft) = (false, false, 0);
    }

    /// <summary>
    ///     Shows a short message at the top of the map.
    /// </summary>
    /// <param name="text">The message.</param>
    /// <param name="flipButton">
    ///     The button that flips the sticker, placed after the message text.
    /// </param>
    /// <param name="lessDetailButton">
    ///     The button that lowers detail. Both detail buttons appear only when paired with
    ///     <paramref name="moreDetailButton"/>.
    /// </param>
    /// <param name="moreDetailButton">
    ///     The button that raises detail. Both detail buttons appear only when paired with
    ///     <paramref name="lessDetailButton"/>.
    /// </param>
    public void Say(
        string text,
        Texture2D? flipButton = null,
        Texture2D? lessDetailButton = null,
        Texture2D? moreDetailButton = null
    )
    {
        // The spaces set the buttons apart, like the other parts of the message.
        hintText.Text = flipButton is null ? text : text + "    ";
        int fontSize = Style.SizeFor(hintText.Text, HINT_TEXT, Math.Max(600, cover.Size.X - 240));
        hintText.AddThemeFontSizeOverride("font_size", fontSize);
        (hint.Visible, noticeLeft) = (true, SECONDS_PER_NOTICE);
        (flipIcon.Texture, flipText.Text) = (flipButton, Phrases.Current.Flip + "    ");
        flipIcon.Visible = flipText.Visible = flipButton is not null;
        (lessDetailIcon.Texture, moreDetailIcon.Texture) = (lessDetailButton, moreDetailButton);
        detailText.Text = Phrases.Current.Detail;
        lessDetailIcon.Visible = moreDetailIcon.Visible = detailText.Visible
            = lessDetailButton is not null && moreDetailButton is not null;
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
            && ((!hasRendered && ready.Count == 0) || !ReferenceEquals(ready, picture)))
            Take(ready);

        if (PlannerScreen.StepsByFocus)
            Walk((float)delta);
        else
            middle = cover.GetLocalMousePosition();

        Transform2D map = cover.GetGlobalTransform().AffineInverse() * drawings.GetGlobalTransform();
        preview.Transform = new Transform2D(map.X, map.Y, middle);
        time.Visible = select.Visible = strokes.Count > 0;
        Vector2 corner = new Vector2(map.X.Length(), map.Y.Length()) * reach;
        Vector2 minBadge = new(8, 84);
        Vector2 maxBadge = minBadge.Max(cover.Size - time.Size - new Vector2(8, 8));
        time.Position = (middle + new Vector2(corner.X, -corner.Y)).Clamp(minBadge, maxBadge);
        select.Position = (middle + corner) - (select.Size / 2);
    }

    public void Remove()
    {
        cover.QueueFree();
        hint.QueueFree();
    }

    private static TextureRect HotkeyIcon()
    {
        return new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.FitWidthProportional,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(28, 28),
        };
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

        int side = Math.Sign(Input.GetAxis(MegaInput.altLeft, MegaInput.altRight));
        bool isNew = side != turnSide;
        (turnSide, turnWait) = (side, isNew ? 0 : turnWait - delta);

        if (side == 0 || turnWait > 0)
            return;

        turnWait = isNew ? SECONDS_TO_REPEAT : SECONDS_PER_TURN;
        Turn(side);
    }

    private void Take(IReadOnlyList<IReadOnlyList<Place>> ready)
    {
        if (ready.Count == 0 && !hasRendered)
        {
            Stop();
            Say(Phrases.Current.UnreadablePicture);
            return;
        }

        hasRendered |= ready.Count > 0;
        picture = ready;
        lastMessages = PenMessages.Pack(new Stamp(ready, Place.Zero).Strokes).Count;
        ShowTime();
        Lay(pose);
    }

    private void ShowTime()
    {
        if (sticker is null)
            return;

        string seconds = string.Format(Phrases.Current.Seconds, $"{lastMessages * PenMessages.SECONDS:0.0}");
        timeText.Text = sticker.Detail == Inker.DEFAULT_DETAIL
            ? seconds
            : $"{seconds}  ·  {sticker.Detail + 1}/{Inker.DETAIL_LEVELS}";
    }

    private void ChangeDetail(int by)
    {
        if (sticker is null)
            return;

        sticker.Detail = Math.Clamp(sticker.Detail + by, 0, Inker.DETAIL_LEVELS - 1);
        ShowTime();
    }

    private void Turn(int by)
    {
        Lay(pose.Turn(by));
    }

    private void Lay(Pose its)
    {
        pose = its;
        strokes = pose.Lay(picture);
        reach = strokes
            .SelectMany(stroke => stroke)
            .Aggregate(Place.Zero, (far, place) => Place.Max(far, Place.Abs(place)))
            .ToGodot();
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
            case MouseButton.WheelUp when click.Pressed && click.IsCommandOrControlPressed():
                ChangeDetail(1);
                break;

            case MouseButton.WheelDown when click.Pressed && click.IsCommandOrControlPressed():
                ChangeDetail(-1);
                break;

            // On macOS, Shift makes the wheel scroll sideways.
            case MouseButton.WheelUp or MouseButton.WheelLeft when click is
            {
                Pressed: true, ShiftPressed: true,
            }:
                Turn(-1);
                break;

            case MouseButton.WheelDown or MouseButton.WheelRight when click is
            {
                Pressed: true, ShiftPressed: true,
            }:
                Turn(1);
                break;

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
