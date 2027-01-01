using System;
using System.Collections.Generic;
using System.Linq;

using Godot;

using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Layout;
using RoutePlanner.Routes;

namespace RoutePlanner.Display;

/// <summary>
///     Joins the planner to one map screen: what is clicked and hovered goes in, and the drawing comes
///     out.
/// </summary>
internal sealed class PlannerScreen
{
    /// <summary>
    ///     A click that moves further than this was a drag of the map. The game uses the same distance.
    /// </summary>
    public const float DRAG_DISTANCE = 20f;

    private readonly AutoMove autoMove;
    private readonly LegendPanel legend;
    private readonly RouteLines lines;
    private readonly RoutePen pen;
    private readonly StickRing ring;
    private readonly NMapScreen screen;
    private readonly NMapShareButton share;
    private readonly StickerDesk stickers;
    private readonly Tags tags;

    /// <summary>
    ///     Frames until the strokes are read again. The game removes cleared strokes a frame later.
    /// </summary>
    private int drawingsWait;

    private Ask? hoveredAsk;

    private MapNodes? nodes;
    private Spot? onlyNext;
    private Planner? planner;
    private Vector2 pressedAt;
    private bool steppedAside;

    /// <summary>
    ///     Whether the ring took the last press of the select button.
    /// </summary>
    private bool tookSelect;

    private int visited;

    /// <summary>
    ///     The player's vote when the mod last looked.
    /// </summary>
    private Spot? vote;

    public static bool StepsByFocus => NControllerManager.Instance?.IsUsingDirectionalNavigation == true;

    private bool IsDrawing => screen.Drawings.GetLocalDrawingMode() != DrawingMode.None;

    public PlannerScreen(NMapScreen screen)
    {
        this.screen = screen;
        share = screen.GetNode<NMapShareButton>("%ShareButton");
        legend = new LegendPanel(
            screen,
            ask => Change(() => planner!.Toggle(ask)),
            Hover,
            () => Change(() => planner!.Undo()),
            () => Change(() => planner!.Clear()),
            DrawRoute,
            () =>
            {
                AutoMove.IsOn = !AutoMove.IsOn;
                vote = null;
                Change(() => planner!.Settle());
            }
        );
        autoMove = new AutoMove(screen);
        pen = new RoutePen(screen);
        lines = new RouteLines(screen);
        tags = new Tags(screen, Take);
        stickers = new StickerDesk(screen);
        ring = new StickRing(screen);
    }

    /// <summary>
    ///     Forgets the old map before the game frees its rooms. A room under the mouse still says that the
    ///     mouse left it.
    /// </summary>
    public void BeforeMapSet(NMapScreen its)
    {
        if (its != screen)
            return;

        nodes = null;
        pen.Forget();
        stickers.Forget();
        stickers.Close();
        lines.Forget();
        ring.Forget();
    }

    /// <summary>
    ///     Starts over on a new map, with nothing picked.
    /// </summary>
    public void OnMapSet(NMapScreen its)
    {
        if (its != screen)
            return;

        (planner, hoveredAsk) = (null, null);
        Refresh();

        if (nodes is null)
            return;

        stickers.OnMapSet(nodes);

        foreach ((Spot spot, NMapPoint point) in nodes.Points)
        {
            if (point is NNormalMapPoint)
                point.GuiInput += input => Guard.Run(() => OnRoomInput(spot, point, input));
        }
    }

    /// <param name="its">The screen that opens.</param>
    /// <param name="byGame">
    ///     Whether the game opens it because the room is done.
    /// </param>
    public void BeforeOpen(NMapScreen its, bool byGame)
    {
        if (its == screen)
            autoMove.OnOpening(byGame);
    }

    /// <summary>
    ///     Reads the run again, because a relic can change where the player may step.
    /// </summary>
    public void OnOpened(NMapScreen its)
    {
        if (its == screen)
            Refresh();
    }

    /// <summary>
    ///     Puts the stickers away. The map then opens without them.
    /// </summary>
    public void BeforeClose(NMapScreen its)
    {
        if (its == screen)
            stickers.Leave();
    }

    /// <summary>
    ///     Reads the strokes again, because the plan may no longer be on the map in full.
    /// </summary>
    public void OnDrawingsChanged()
    {
        if (!pen.IsDown && !stickers.IsDrawing)
            drawingsWait = 2;
    }

    /// <summary>
    ///     Stops the route's drawing when the player clears their strokes.
    /// </summary>
    public void OnDrawingsCleared()
    {
        pen.Stop();
        stickers.Forget();
        drawingsWait = 2;
    }

    /// <summary>
    ///     Moves the ring for the right stick, and puts it away for the left stick or the D-pad. While it
    ///     shows, the select button keeps the room inside it or lets it go. The game must not hear that
    ///     press or its release, because the game could enter the room in focus.
    /// </summary>
    /// <returns>Whether the game must not hear this.</returns>
    public bool Takes(InputEvent input)
    {
        if (input is InputEventKey
            {
                Pressed: true, Echo: false, Keycode: Key.V,
            } key
            && key.IsCommandOrControlPressed()
            && nodes is not null)
            return stickers.Paste();

        if (input.IsActionPressed(MegaInput.select))
        {
            Spot? room = ring.CanShow ? ring.Room : null;
            tookSelect = room is not null;

            // This guard keeps an error from passing the press on to the game.
            if (room is
                { } kept)
                Guard.Run(() => Change(() => planner!.Toggle(kept)));

            return tookSelect;
        }

        // The button can come up after the ring has gone.
        if (input.IsActionReleased(MegaInput.select))
            return tookSelect;

        if (!ring.CanShow)
            return false;

        if (StickRing.PushOf(input) is
            { } push)
            MoveRing(push);
        else if (ring.Room is not null && NInputManager.directionalInputs.Any(step => input.IsActionPressed(step)))
            PutRingAway();

        return false;
    }

    /// <summary>
    ///     Hears the player change between the mouse, a controller, and the direction keys. The map
    ///     doesn't hear the press that does it.
    /// </summary>
    public void OnControlModeChanged()
    {
        stickers.OnControlModeChanged();
        // A preview skips the update of which buttons accept the focus.
        hoveredAsk = null;
        Show();
    }

    /// <summary>
    ///     Copies where left leads from the game's rows to the planner's buttons. The game sets it each
    ///     time the focus enters the legend.
    /// </summary>
    public void OnLegendEntered()
    {
        Show();
    }

    /// <summary>
    ///     Moves the focus from the planner's buttons back to the map. The game does the same for its own
    ///     rows.
    /// </summary>
    /// <returns>
    ///     Whether one of the buttons had the focus.
    /// </returns>
    public bool LeaveLegend()
    {
        if (!legend.HasFocusOnButton())
            return false;

        screen.DefaultFocusedControl.TryGrabFocus();
        return true;
    }

    public void Tick(double delta)
    {
        if (nodes is null)
            return;

        if (ring.Room is not null && !ring.CanShow)
            PutRingAway();

        if (pen.Tick(delta) && !pen.HasMore)
            Show();

        // The eraser can cut the route too, and the game doesn't remove a line before the next frame.
        if (stickers.Tick(delta, !pen.HasMore))
            drawingsWait = 2;

        if (drawingsWait > 0 && --drawingsWait == 0)
            Show();

        if (MapNodes.VisitedCount(screen) != visited)
            Refresh();

        if (steppedAside && !share.IsTakingScreenshot())
        {
            steppedAside = false;
            lines.SetVisible(true);
            tags.SetVisible(true);
            Show();
        }

        NoteVote();

        if (AutoMove.IsOn
            && !stickers.IsOpen
            && !steppedAside
            && onlyNext is
                { } next)
            autoMove.Tick(nodes.Points[next]);
    }

    /// <summary>
    ///     Shows the game's own map until it has taken its picture.
    /// </summary>
    public void StepAside()
    {
        steppedAside = true;
        stickers.Close();
        lines.SetVisible(false);
        tags.SetVisible(false);

        // The dimmed rooms would show in the picture too.
        if (nodes is not null)
            ShowPlainMap(nodes);
    }

    /// <summary>
    ///     Takes everything the planner added off the screen.
    /// </summary>
    public void Remove()
    {
        if (!GodotObject.IsInstanceValid(screen))
            return;

        // A sticker covers the map and blocks the back button. Take it away first.
        stickers.Remove();
        _ = LeaveLegend();
        lines.Remove();
        ring.Remove();
        tags.Remove();
        legend.Remove();
    }

    /// <summary>
    ///     Tells the planner about a new vote for a room that Auto wouldn't go to, because only the player
    ///     casts one. The game takes a vote back when they buy something at the shop, and Auto would then
    ///     vote for its own room. While the party travels, the old vote can outlast the move to the next
    ///     room, so it doesn't count.
    /// </summary>
    private void NoteVote()
    {
        Spot? before = vote;

        if (!screen.IsTraveling)
            vote = MapNodes.VoteOf(screen);

        if (vote is not null && vote != before && vote != onlyNext)
            Change(() => planner!.VotedByHand = vote);
    }

    private void Refresh()
    {
        int before = visited;
        visited = MapNodes.VisitedCount(screen);
        nodes = MapNodes.Read(screen);

        if (nodes is null)
            return;

        if (planner is null)
            planner = new Planner(nodes.Map);
        else
            planner.Move(nodes.Map, visited != before);

        if (visited != before)
            pen.OnMoved(nodes.Map.Here);

        onlyNext = planner.OnlyNext();
        // A new map replaces every number, and the hovered one with them.
        hoveredAsk = null;
        ring.Hide();
        Show();
    }

    private void Change(Action change)
    {
        if (nodes is null || planner is null)
            return;

        Picks before = planner.Picks;
        change();

        if (planner.Picks != before)
            pen.Stop();

        onlyNext = planner.OnlyNext();
        hoveredAsk = null;
        Show();
    }

    /// <summary>
    ///     Takes a tag's turn-off. A pen stroke that starts on a tag also presses it, and stays a stroke.
    /// </summary>
    private void Take(Step step, Route route)
    {
        if (!IsDrawing)
            Change(() => planner!.Take(step, route));
    }

    /// <summary>
    ///     Draws the plan with the player's pen, and rubs out what it drew for an older one.
    /// </summary>
    private void DrawRoute()
    {
        if (nodes is null || planner is null || pen.HasMore || screen.Drawings.IsLocalDrawing())
            return;

        RouteView picked = planner.Look();
        pen.Start(nodes, picked.Plan, picked.LitRooms);
        Show();
    }

    private void Hover(Ask? ask)
    {
        if (hoveredAsk == ask)
            return;

        hoveredAsk = ask;
        Show();
    }

    /// <summary>
    ///     Moves the ring to the next room in one direction. Down from the lowest later room puts the ring
    ///     away, and focuses the room below if the player can enter it.
    /// </summary>
    private void MoveRing(Push push)
    {
        if (nodes is null || planner is null || (ring.Room is null && ring.IsRoomPressed))
            return;

        Spot from = ring.Room
            ?? (ring.Focused is
                { } focused
                ? MapNodes.At(focused.Point.coord)
                : planner.Map.Here);

        if (planner.Map.Beside(from, push, planner.Look().LitRooms) is not
                { } room
            || !nodes.Points.TryGetValue(room, out NMapPoint? point))
            return;

        if (point is NNormalMapPoint && !point.IsEnabled && planner.Map.IsAhead(room))
        {
            ring.Show(point);
            MapView.ScrollTo(screen, room.Row);
            Show();
        }
        else if (ring.Room is not null && push == Push.Down)
        {
            if (point.IsEnabled)
                point.TryGrabFocus();

            MapView.ScrollTo(screen, room.Row);
            PutRingAway();
        }
    }

    private void PutRingAway()
    {
        ring.Hide();
        Show();
    }

    private void Show()
    {
        // The rooms also report the mouse leaving while the game takes the whole screen down.
        if (nodes is null || planner is null || steppedAside || !screen.IsInsideTree())
            return;

        RouteView view;
        bool preview = true;

        if (hoveredAsk is
                { } ask
            && planner.Picks.CountOf(ask.Kind) != ask.Count)
            view = planner.LookAt(ask);
        else if (ring.Room is
                     { } room
                 && !planner.Picks.Pins.Contains(new Pin(room)))
            view = planner.LookAt(room);
        else
            (view, preview) = (planner.Look(), false);

        Redraw missing = pen.Missing(nodes, view.Plan, preview);
        bool isDrawn = missing.Rubout.Count + missing.Missing.Count == 0;
        bool isPlanned = !preview && pen.ShowsPlan;

        if (isPlanned)
            ShowPlainMap(nodes);
        else
        {
            lines.Show(nodes, planner, view, missing.Drawn);
            tags.Show(nodes, view, !preview);
        }

        legend.Show(
            planner,
            view,
            isPlanned ? view.Lit : missing.Drawn,
            new MapMode(
                preview,
                !preview && !pen.HasMore && (!isDrawn || (view.Plan is not null && !isPlanned)),
                nodes.InParty,
                StepsByFocus,
                NControllerManager.Instance?.InputType == InputType.Controller,
                ring.Room
            )
        );
    }

    /// <summary>
    ///     Takes every planning mark off the map, and leaves the drawings.
    /// </summary>
    private void ShowPlainMap(MapNodes its)
    {
        Planner nothingPicked = new(its.Map);
        lines.Show(its, nothingPicked, nothingPicked.Look(), new HashSet<Step>());
        tags.Show(its, nothingPicked.Look(), false);
    }

    /// <summary>
    ///     Keeps a room the player clicks. The game acts only on rooms they can step to now, and it still
    ///     gets those clicks, so this can never vote, travel, or ping.
    /// </summary>
    private void OnRoomInput(Spot spot, NMapPoint point, InputEvent input)
    {
        if (input is not InputEventMouseButton
            {
                ButtonIndex: MouseButton.Left,
            } click)
            return;

        if (click.Pressed)
        {
            pressedAt = click.GlobalPosition;
            return;
        }

        if (point.IsEnabled
            || screen.IsTraveling
            || IsDrawing
            || click.GlobalPosition.DistanceTo(pressedAt) > DRAG_DISTANCE)
            return;

        Change(() => planner!.Toggle(spot));
    }
}
