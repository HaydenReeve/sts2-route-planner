using System.Collections.Generic;
using System.Linq;

using Godot;

using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Layout;
using RoutePlanner.Routes;

namespace RoutePlanner.Display;

/// <summary>
///     Draws the lines between the rooms, under them, and lights the ones that fit.
/// </summary>
internal sealed class RouteLines
{
    private const float DIMMED_ROOM = 0.36f;

    private readonly WholeActView act;

    /// <summary>
    ///     A <see cref="Control"/> stops drawing once its own box leaves the screen, whatever it draws
    ///     outside that box. The map scrolls, so this is a <see cref="Node2D"/>.
    /// </summary>
    private readonly Node2D layer = new() { Name = "RoutePlannerLines" };

    private readonly Control paths;

    private IReadOnlySet<Step> drawn = new HashSet<Step>();
    private MapNodes? nodes;
    private Planner? planner;
    private RouteView? view;

    public RouteLines(NMapScreen screen, WholeActView act)
    {
        this.act = act;
        paths = screen.GetNode<Control>("TheMap/Paths");
        Control map = screen.GetNode<Control>("TheMap");
        map.AddChild(layer);
        map.MoveChild(layer, screen.GetNode("TheMap/Points").GetIndex());
        layer.Draw += () => Guard.Run(Draw);
    }

    /// <summary>
    ///     Draws a view of the map. The steps in <paramref name="drawn"/> already have a pen stroke, so
    ///     they get no line of their own.
    /// </summary>
    public void Show(MapNodes nodes, Planner planner, RouteView view, IReadOnlySet<Step> drawn)
    {
        (this.nodes, this.planner, this.view, this.drawn) = (nodes, planner, view, drawn);
        bool lit = view.Lit.Count > 0;
        paths.Modulate = new Color(Colors.White, lit ? 0.35f : 1f);

        foreach ((Spot spot, NMapPoint point) in nodes.Points)
        {
            bool dim = lit
                && point is NNormalMapPoint
                && !point.IsEnabled
                && !view.LitRooms.Contains(spot)
                && !nodes.Visited.Contains(spot);
            point.Modulate = new Color(Colors.White, dim ? DIMMED_ROOM : 1f);
        }

        Redraw();
    }

    public void Redraw()
    {
        layer.Scale = new Vector2(1, 1 / act.Squash);
        layer.QueueRedraw();
    }

    public void SetVisible(bool visible)
    {
        layer.Visible = visible;
    }

    /// <summary>
    ///     Lets go of the rooms before the game frees them.
    /// </summary>
    public void Forget()
    {
        nodes = null;
    }

    public void Remove()
    {
        layer.QueueFree();
        paths.Modulate = Colors.White;

        foreach (NMapPoint point in nodes?.Points.Values ?? [])
            point.Modulate = Colors.White;
    }

    private void Draw()
    {
        if (nodes is null || planner is null || view is null)
            return;

        ActModel colours = nodes.Act;
        HashSet<Step> walked = nodes.Visited.Zip(nodes.Visited.Skip(1), (from, to) => new Step(from, to)).ToHashSet();

        if (act.Shown)
        {
            Color plain = new(colours.MapUntraveledColor, view.Lit.Count > 0 ? 0.3f : 0.85f);

            foreach (Step step in nodes.Map.Steps.Where(step => !walked.Contains(step) && !view.Lit.Contains(step)))
                Line(step, plain, 5, 8);

            foreach (Step step in walked)
                Line(step, colours.MapTraveledColor, 8);
        }

        foreach (Step step in view.Lit.Except(drawn))
            Line(step, Style.Cream, 15);

        foreach (Step step in view.Lit.Except(drawn))
        {
            if (view.Locked.Contains(step))
                Line(step, Style.Danger, 8);
            else
                Line(step, Style.Ink, 7, 10);
        }

        // The pen's circle takes the place of the halo.
        foreach (Spot spot in view.LitRooms.Except(drawn.Select(step => step.To)))
            Halo(spot);

        foreach (Pin pin in planner.Picks.Pins.Where(pin => pin.From is null))
        {
            if (nodes.Points.TryGetValue(pin.Room, out NMapPoint? point))
                layer.DrawArc(act.CentreOf(point), act.WidthOf(point) * 0.82f, 0, Mathf.Tau, 40, Style.Pinned, 6, true);
        }
    }

    private void Line(Step step, Color color, float width, float dash = 0)
    {
        if (!nodes!.Points.TryGetValue(step.From, out NMapPoint? from)
            || !nodes.Points.TryGetValue(step.To, out NMapPoint? to))
            return;

        RoomLine line = RoomLine.Between(
            act.CentreOf(from).ToLayout(),
            act.CentreOf(to).ToLayout(),
            act.WidthOf(from) * 0.5f,
            act.WidthOf(to) * 0.5f
        );
        (Vector2 start, Vector2 end) = (line.Start.ToGodot(), line.End.ToGodot());

        if (dash > 0)
            layer.DrawDashedLine(start, end, color, width, dash, true, true);
        else
            layer.DrawLine(start, end, color, width, true);
    }

    private void Halo(Spot spot)
    {
        if (!nodes!.Points.TryGetValue(spot, out NMapPoint? point)
            || point is not NNormalMapPoint
            || nodes.Visited.Contains(spot))
            return;

        Texture2D? outline = point.GetNode<TextureRect>("%Outline").Texture;

        if (outline is null)
            return;

        // The game swells the rooms you can step to next.
        float width = act.WidthOf(point) * (point.IsEnabled ? 1.55f : 1.22f);
        bool warn = view!.WarnsOfElites && planner!.Map.KindOf(spot) == RoomKind.Elite;
        Color color = warn ? Style.EliteHalo : Style.Cream;
        layer.DrawSetTransform(act.CentreOf(point), point.GetNode<Control>("%IconContainer").Rotation);
        layer.DrawTextureRect(outline, new Rect2(-width / 2, -width / 2, width, width), false, color);
        layer.DrawSetTransform(Vector2.Zero);
    }
}
