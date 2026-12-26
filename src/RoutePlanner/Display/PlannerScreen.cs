using System;

using Godot;

using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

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
    private const float DRAG_DISTANCE = 20f;

    private readonly WholeActView act;
    private readonly LegendPanel legend;
    private readonly RouteLines lines;
    private readonly NMapScreen screen;
    private readonly NMapShareButton share;
    private readonly Tags tags;

    private Ask? hoveredAsk;
    private Spot? hoveredRoom;
    private MapNodes? nodes;
    private Planner? planner;
    private Vector2 pressedAt;
    private bool steppedAside;
    private RouteView? view;
    private int visited;

    /// <summary>
    ///     What the player chose with the button. Otherwise the whole act shows while anything is picked.
    /// </summary>
    private bool? wholeActChosen;

    public bool ShowsWholeAct => act.Shown;

    private bool IsDrawing => screen.Drawings.GetLocalDrawingMode() != DrawingMode.None;

    private bool WantsWholeAct => wholeActChosen ?? planner?.Picks.Any ?? false;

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
            () =>
            {
                wholeActChosen = null;
                Change(() => planner!.Clear());
            },
            () =>
            {
                wholeActChosen = !WantsWholeAct;
                Show();
            }
        );
        lines = new RouteLines(screen, act);
        tags = new Tags(screen, act, Take);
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

        (planner, wholeActChosen, hoveredAsk, hoveredRoom) = (null, null, null, null);
        Refresh();

        if (nodes is null)
            return;

        act.Take(nodes.Points.Values);

        foreach ((Spot spot, NMapPoint point) in nodes.Points)
        {
            if (point is not NNormalMapPoint)
                continue;

            point.GuiInput += input => Guard.Run(() => OnRoomInput(spot, point, input));
            point.Focused += _ => Guard.Run(() => Hover(spot));
            point.Unfocused += _ => Guard.Run(() => Hover((Spot?)null));
        }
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

    public void Tick(double delta)
    {
        if (nodes is null)
            return;

        if (MapNodes.VisitedCount(screen) != visited)
            Refresh();

        if (steppedAside && !share.IsTakingScreenshot())
        {
            steppedAside = false;
            lines.SetVisible(true);
            tags.SetVisible(true);
            Show();
        }

        if (!act.Tick(delta, WantsWholeAct && !steppedAside && !MapNodes.IsOpening(screen)))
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
        act.Leave();
        lines.SetVisible(false);
        tags.SetVisible(false);

        // The dimmed rooms would show in the picture too.
        if (nodes is not null && planner is not null)
            lines.Show(nodes, planner, new Planner(planner.Map).Look());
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
        tags.Remove();
        legend.Remove();
    }

    private void Refresh()
    {
        visited = MapNodes.VisitedCount(screen);
        nodes = MapNodes.Read(screen);

        if (nodes is null)
            return;

        if (planner is null)
            planner = new Planner(nodes.Map);
        else
            planner.Move(nodes.Map);

        Show();
    }

    private void Change(Action change)
    {
        if (planner is null)
            return;

        change();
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

        lines.Show(nodes, planner, view);
        tags.Show(nodes, view, !preview);
        legend.Show(planner, view, preview, WantsWholeAct);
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
