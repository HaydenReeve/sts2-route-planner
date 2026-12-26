using System;
using System.Collections.Generic;

using Godot;

using MegaCrit.Sts2.Core.Nodes.CommonUi;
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

    private readonly WholeActView act;
    private readonly AutoMove autoMove;
    private readonly LegendPanel legend;
    private readonly RouteLines lines;
    private readonly RoutePen pen;
    private readonly NMapScreen screen;
    private readonly NMapShareButton share;
    private readonly StickerDesk stickers;
    private readonly Tags tags;

    /// <summary>
    ///     Frames until the strokes are read again. The game removes cleared strokes a frame later.
    /// </summary>
    private int drawingsWait;

    private Ask? hoveredAsk;
    private Spot? hoveredRoom;

    private MapNodes? nodes;
    private Spot? onlyNext;
    private Planner? planner;
    private Vector2 pressedAt;
    private bool steppedAside;
    private RouteView? view;
    private int visited;

    /// <summary>
    ///     Only the player's own press of the button changes this.
    /// </summary>
    private bool wantsWholeAct;

    public bool ShowsWholeAct => act.Shown;

    public Transform2D Parchment => act.Parchment;

    /// <summary>
    ///     Whether the planner holds the pen, and already gives the right places.
    /// </summary>
    public bool HoldsPen => pen.IsDown || stickers.IsDrawing;

    private bool IsDrawing => screen.Drawings.GetLocalDrawingMode() != DrawingMode.None;

    public PlannerScreen(NMapScreen screen)
    {
        this.screen = screen;
        share = screen.GetNode<NMapShareButton>("%ShareButton");
        act = new WholeActView(screen);
        legend = new LegendPanel(
            screen,
            ask => Change(() => planner!.Toggle(ask)),
            Hover,
            () => Change(() => planner!.Undo()),
            () => Change(() => planner!.Clear()),
            () =>
            {
                wantsWholeAct = !wantsWholeAct;
                Show();
            },
            DrawRoute,
            () =>
            {
                AutoMove.IsOn = !AutoMove.IsOn;
                Show();
            }
        );
        pen = new RoutePen(screen, act);
        lines = new RouteLines(screen, act);
        tags = new Tags(screen, act, Take);
        autoMove = new AutoMove(screen, act);
        stickers = new StickerDesk(screen);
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
        autoMove.Forget();
        act.Forget();
        lines.Forget();
    }

    /// <summary>
    ///     Starts over on a new map, with nothing picked.
    /// </summary>
    public void OnMapSet(NMapScreen its)
    {
        if (its != screen)
            return;

        (planner, wantsWholeAct, hoveredAsk, hoveredRoom) = (null, false, null, null);
        Refresh();

        if (nodes is null)
            return;

        act.Take(nodes.Points.Values);
        stickers.OnMapSet(nodes);

        foreach ((Spot spot, NMapPoint point) in nodes.Points)
        {
            if (point is not NNormalMapPoint)
                continue;

            point.GuiInput += input => Guard.Run(() => OnRoomInput(spot, point, input));
            point.Focused += _ => Guard.Run(() => Hover(spot));
            point.Unfocused += _ => Guard.Run(() => Hover((Spot?)null));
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
        if (its != screen)
            return;

        act.HoldScroll();
        Refresh();
    }

    /// <summary>
    ///     Shrinks the start room again after it sets its own size.
    /// </summary>
    public void OnStartRoomSized(NAncientMapPoint point)
    {
        if (act.Shown)
            act.Resize(point);
    }

    /// <summary>
    ///     Brings the planner's own line back where a pen stroke is gone.
    /// </summary>
    public void OnDrawingsChanged()
    {
        if (!HoldsPen)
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
    ///     Hears every press while the map is open. Before there is one way to go, a press on the map is
    ///     how the player picks it.
    /// </summary>
    /// <param name="leftClick">
    ///     Whether it is a click that can press a button in the sidebar.
    /// </param>
    public void OnPressed(bool leftClick)
    {
        if (nodes is not null && onlyNext is not null)
            autoMove.OnPressed(Place(nodes), leftClick && legend.HasMouse());
    }

    /// <summary>
    ///     Takes a picture that the player copied.
    /// </summary>
    public void OnPaste()
    {
        if (nodes is not null)
            stickers.Paste();
    }

    public void Tick(double delta)
    {
        if (nodes is null)
            return;

        if (pen.Tick(delta))
            ShowDrawing();

        // The eraser can cut the route too, and the game removes nothing before the next frame.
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

        // The route's drawing ends before the player leaves for the next room.
        NMapPoint? next = onlyNext is
                { } spot
            && !pen.HasMore
            && !stickers.IsBusy
            && !steppedAside
                ? nodes.Points.GetValueOrDefault(spot)
                : null;

        if (autoMove.Tick(delta, Place(nodes), next))
            Show();

        if (!act.Tick(delta, wantsWholeAct && !steppedAside && !MapNodes.IsOpening(screen)))
            return;

        lines.Redraw();
        tags.Show(nodes, view!, true);
    }

    /// <summary>
    ///     Shows the game's own map until it has taken its picture.
    /// </summary>
    public void StepAside()
    {
        steppedAside = true;
        stickers.Close();
        act.Leave();
        lines.SetVisible(false);
        tags.SetVisible(false);

        // The dimmed rooms would show in the picture too.
        if (nodes is not null && planner is not null)
            lines.Show(nodes, planner, new Planner(planner.Map).Look(), new HashSet<Step>());
    }

    /// <summary>
    ///     Takes everything the planner added off the screen.
    /// </summary>
    public void Remove()
    {
        if (!GodotObject.IsInstanceValid(screen))
            return;

        act.Leave();
        lines.Remove();
        autoMove.Remove();
        tags.Remove();
        legend.Remove();
        stickers.Remove();
    }

    /// <summary>
    ///     Tells one stop on the way from another. Each act counts its rooms from the start.
    /// </summary>
    private object Place(MapNodes its)
    {
        return (its.Act, visited);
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
            planner.Move(nodes.Map);

        if (visited != before)
            pen.OnMoved(nodes.Map.Here);

        onlyNext = planner.OnlyNext;
        Show();
    }

    private void Change(Action change)
    {
        if (planner is null)
            return;

        Picks before = planner.Picks;
        change();

        if (planner.Picks != before)
            pen.Stop();

        onlyNext = planner.OnlyNext;
        (hoveredAsk, hoveredRoom) = (null, null);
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

    private void Hover(Spot? room)
    {
        // A controller always has a room in focus, and a hover on the scrolling map would light it on every drag.
        if (room is
                { } spot
            && (!act.Shown
                || IsDrawing
                || planner?.Map.IsAhead(spot) != true
                || NControllerManager.Instance?.IsUsingDirectionalNavigation == true))
            room = null;

        if (hoveredRoom == room)
            return;

        hoveredRoom = room;
        Show();
    }

    private void Show()
    {
        // The rooms also report the mouse leaving while the game takes the whole screen down.
        if (nodes is null || planner is null || steppedAside || !screen.IsInsideTree())
            return;

        bool preview = true;

        if (hoveredAsk is
                { } ask
            && planner.Picks.CountOf(ask.Kind) != ask.Count)
            view = planner.LookAt(ask);
        else if (hoveredRoom is
                     { } room
                 && !planner.Picks.Pins.Contains(new Pin(room)))
            view = planner.LookAt(room);
        else
            (view, preview) = (planner.Look(), false);

        Redraw missing = pen.Missing(nodes, view.Plan);
        lines.Show(nodes, planner, view, missing.Drawn);
        tags.Show(nodes, view, !preview);
        legend.Show(
            planner,
            view,
            missing.Drawn,
            new MapMode(
                preview,
                wantsWholeAct,
                !preview && !pen.HasMore && missing.Strokes.Count > 0,
                autoMove.IsWaiting,
                nodes.InParty
            )
        );
    }

    /// <summary>
    ///     Takes the planner's own line away where the pen has just been. The last stroke also brings the
    ///     sidebar and the tags up to date.
    /// </summary>
    private void ShowDrawing()
    {
        if (!pen.HasMore)
            Show();
        else if (nodes is not null && planner is not null && view?.Plan is not null && !steppedAside)
            lines.Show(nodes, planner, view, pen.Missing(nodes, view.Plan).Drawn);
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
