using System;
using System.Collections.Generic;
using System.Linq;

using Godot;

using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Routes;

namespace RoutePlanner.Display;

/// <summary>
///     The tags on turn-offs, and the red signs where a stretch has none left.
/// </summary>
internal sealed class Tags
{
    private const float WIDTH = 118f;
    private const float HEIGHT = 36f;

    /// <summary>Half the width of the parchment at 16:9.</summary>
    private const float HALF_MAP = 645f;

    private readonly WholeActView act;
    private readonly Control layer = new() { Name = "RoutePlannerTags", MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly TextureRect marker;
    private readonly NMapScreen screen;
    private readonly Action<Step, Route> take;

    private MapNodes? nodes;

    public Tags(NMapScreen screen, WholeActView act, Action<Step, Route> take)
    {
        (this.screen, this.act, this.take) = (screen, act, take);
        marker = screen.GetNode<TextureRect>("TheMap/MapMarker");
        screen.GetNode<Control>("TheMap").AddChild(layer);
        layer.Draw += () => Guard.Run(DrawMarker);
    }

    /// <summary>
    ///     Rebuilds every tag. They wait while the map is moving. A preview's tags let the mouse through,
    ///     because one could land on the room being hovered and end its own preview.
    /// </summary>
    public void Show(MapNodes nodes, RouteView view, bool clickable)
    {
        this.nodes = nodes;
        layer.Scale = new Vector2(1, 1 / act.Squash);
        layer.QueueRedraw();

        foreach (Node old in layer.GetChildren())
        {
            layer.RemoveChild(old);
            old.QueueFree();
        }

        if (!act.Settled)
            return;

        HashSet<Spot> lastExits = view.Locks.Select(found => found.Step.From).ToHashSet();
        List<(Rect2 Place, float Cost)> taken = Obstacles(nodes, view);

        foreach ((Step step, Route route) in view
                     .Exits.OrderBy(exit => exit.Key.From.Row)
                     .ThenBy(exit => exit.Key.To.Col))
        {
            Rect2 place = FindPlace(nodes, step, taken);
            taken.Add((place, 14));
            Button tag = Tag(step, route, place, lastExits.Contains(step.From));
            tag.MouseFilter = clickable ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
            layer.AddChild(tag);
        }

        foreach (Lock found in view.Locks)
            layer.AddChild(LockSign(nodes, found));
    }

    public void SetVisible(bool visible)
    {
        layer.Visible = visible;
    }

    public void Remove()
    {
        layer.QueueFree();
    }

    private Button Tag(Step step, Route route, Rect2 place, bool last)
    {
        Button tag = Style.Button("", 18, place);
        Style.PaintTag(tag, last ? Style.Danger : Style.Ink);
        float x = 5;

        foreach (RoomKind kind in new[] { RoomKind.RestSite, RoomKind.Elite })
        {
            Color color = Style.CountColor(kind, route[kind]);
            tag.AddChild(Style.Icon(kind, new Rect2(x, 2, 32, 32)));
            tag.AddChild(Style.Text($"{route[kind]}", 25, color, new Rect2(x + 34, 0, 18, HEIGHT)));
            x += 56;
        }

        if (last)
            tag.AddChild(Style.Sign(new Rect2(0, -24, WIDTH, 25), "Last way off"));

        tag.Pressed += () => Guard.Run(() => take(step, route));
        return tag;
    }

    private Panel LockSign(MapNodes nodes, Lock found)
    {
        Vector2 room = act.CentreOf(nodes.Points[found.Step.To]);
        bool right = room.X > screen.Size.X / 2;
        float straight = found.Step.From.Col == found.Step.To.Col ? 25 : 2;
        float x = right ? room.X + 38 : room.X - 38 - 150;
        x = Math.Clamp(x, (screen.Size.X / 2) - HALF_MAP - 10, ((screen.Size.X / 2) + HALF_MAP) - 140);
        string elites = found.Elites == 1 ? "1 elite ahead" : $"{found.Elites} elites ahead";
        return Style.Sign(new Rect2(x, room.Y - straight, 150, 50), "No way off now:", elites);
    }

    /// <summary>
    ///     What a tag should stay clear of, and how much each thing matters.
    /// </summary>
    private List<(Rect2 Place, float Cost)> Obstacles(MapNodes nodes, RouteView view)
    {
        List<(Rect2 Place, float Cost)> obstacles = nodes
            .Points.Select(point => (Around(act.CentreOf(point.Value), 50, 46),
                view.LitRooms.Contains(point.Key) || point.Value.IsEnabled ? 3f : 1f)
            )
            .ToList();

        foreach (Step step in view.Lit)
        {
            if (!nodes.Points.TryGetValue(step.From, out NMapPoint? from)
                || !nodes.Points.TryGetValue(step.To, out NMapPoint? to))
                continue;

            foreach (float along in new[] { 0.2f, 0.35f, 0.5f, 0.65f, 0.8f })
                obstacles.Add((Around(act.CentreOf(from).Lerp(act.CentreOf(to), along), 16, 16), 6));
        }

        return obstacles;
    }

    private Rect2 FindPlace(MapNodes nodes, Step step, List<(Rect2 Place, float Cost)> taken)
    {
        Vector2 from = act.CentreOf(nodes.Points[step.From]);
        Vector2 to = act.CentreOf(nodes.Points[step.To]);

        // The first step fans out wide, so its tags sit under the rooms it leads to.
        if (nodes.Points[step.From] is NAncientMapPoint)
            return Around(to + (Vector2.Down * 50), WIDTH, HEIGHT);

        Rect2 best = default;
        float lowest = float.MaxValue;

        foreach (float along in new[] { 0.5f, 0.35f, 0.65f, 0.2f, 0.8f })
        {
            foreach (int side in new[] { 1, -1, 0 })
            {
                Vector2 middle = from.Lerp(to, along) + new Vector2(side * ((WIDTH / 2) + 14), 0);
                Rect2 place = Around(middle, WIDTH, HEIGHT);
                float cost = taken.Sum(other => place.Intersection(other.Place).Area * other.Cost)
                    + (Math.Abs(along - 0.5f) * 60)
                    + (side == 0 ? 20 : 0)
                    + (Math.Abs(middle.X - (screen.Size.X / 2)) > HALF_MAP - (WIDTH / 2) ? 1e6f : 0);

                if (cost < lowest)
                    (lowest, best) = (cost, place);
            }
        }

        return best;
    }

    /// <summary>
    ///     The game's marker would look pressed flat, so this draws it at its own shape.
    /// </summary>
    private void DrawMarker()
    {
        if (!act.Shown || nodes is null || !marker.Visible || marker.Texture is null || nodes.Visited.Count == 0)
            return;

        if (!nodes.Points.TryGetValue(nodes.Visited[^1], out NMapPoint? here))
            return;

        Vector2 size = marker.Size * 0.6f;
        Vector2 tip = act.CentreOf(here) + new Vector2(0, -act.WidthOf(here) * 0.4f);
        layer.DrawTextureRect(marker.Texture, new Rect2(tip - new Vector2(size.X / 2, size.Y), size), false);
    }

    private static Rect2 Around(Vector2 middle, float width, float height)
    {
        return new Rect2(middle.X - (width / 2), middle.Y - (height / 2), width, height);
    }
}
