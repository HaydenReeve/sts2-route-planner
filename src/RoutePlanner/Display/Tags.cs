using System;
using System.Collections.Generic;
using System.Linq;

using Godot;

using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Layout;
using RoutePlanner.Routes;

using Vector2 = System.Numerics.Vector2;

namespace RoutePlanner.Display;

/// <summary>
///     The tags on turn-offs, and the red signs where a stretch has none left.
/// </summary>
internal sealed class Tags
{
    private const float WIDTH = 118f;
    private const float HEIGHT = 36f;
    private const float CAP_HEIGHT = 24f;

    /// <summary>Half the width of the parchment.</summary>
    private const float HALF_MAP = 610f;

    private readonly WholeActView act;

    /// <summary>
    ///     A <see cref="Node2D"/> for the same reason as the layer in <see cref="RouteLines"/>.
    /// </summary>
    private readonly Node2D layer = new() { Name = "RoutePlannerTags" };

    private readonly TextureRect marker;
    private readonly NMapScreen screen;
    private readonly Action<Step, Route> take;

    /// <summary>The tag under a held mouse button.</summary>
    private Button? held;

    private MapNodes? nodes;

    /// <summary>
    ///     A held tag that no longer stands for a turn-off.
    /// </summary>
    private Button? stale;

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
        layer.Scale = new Godot.Vector2(1, 1 / act.Squash);
        layer.QueueRedraw();

        foreach (Node old in layer.GetChildren())
        {
            // The map only hears the mouse button come up through the tag it went down on. Without that,
            // the map keeps following the mouse.
            if (old is Button tag && tag == held && Input.IsMouseButtonPressed(MouseButton.Left))
            {
                stale = tag;
                tag.Modulate = Colors.Transparent;
                continue;
            }

            layer.RemoveChild(old);
            old.QueueFree();
        }

        if (!act.Settled || view.Lit.Count == 0)
            return;

        TagPlacer placer = Avoid(nodes, view);

        foreach (Lock found in view.Locks)
            layer.AddChild(LockSign(found, Place(placer, found.Step, 150, 50)));

        HashSet<Spot> lastExits = view.Locks.Select(found => found.Step.From).ToHashSet();

        foreach ((Step step, Route route) in view
                     .Exits.OrderBy(exit => exit.Key.From.Row)
                     .ThenBy(exit => exit.Key.To.Col))
        {
            float cap = lastExits.Contains(step.From) ? CAP_HEIGHT : 0;
            Rect2 place = Place(placer, step, WIDTH, HEIGHT + cap);
            Button added = Tag(step, route, place.GrowSide(Side.Top, -cap), cap, view.WarnsOfElites);
            // A drag, the wheel, and every pen reach the map through a tag.
            added.MouseFilter = clickable ? Control.MouseFilterEnum.Pass : Control.MouseFilterEnum.Ignore;
            layer.AddChild(added);
        }
    }

    public void SetVisible(bool visible)
    {
        layer.Visible = visible;
    }

    public void Remove()
    {
        layer.QueueFree();
    }

    private Button Tag(Step step, Route route, Rect2 place, float cap, bool warn)
    {
        Button tag = Style.Button("", 18, place);
        Style.PaintTag(tag, cap > 0 ? Style.Danger : Style.Ink);
        float x = 5;

        foreach (RoomKind kind in new[] { RoomKind.RestSite, RoomKind.Elite })
        {
            Color color = Style.CountColor(kind, route[kind], warn);
            tag.AddChild(Style.Icon(kind, new Rect2(x, 2, 32, 32)));
            tag.AddChild(Style.Text($"{route[kind]}", 25, color, new Rect2(x + 34, 0, 18, HEIGHT)));
            x += 56;
        }

        if (cap > 0)
            tag.AddChild(Style.Sign(new Rect2(0, -cap, WIDTH, cap + 1), "Last way off"));

        Godot.Vector2 pressedAt = default;
        tag.ButtonDown += () => (held, pressedAt) = (tag, tag.GetGlobalMousePosition());
        tag.ButtonUp += () =>
        {
            held = null;

            if (stale != tag)
                return;

            stale = null;
            tag.QueueFree();
        };
        tag.Pressed += () =>
        {
            if (stale == tag || tag.GetGlobalMousePosition().DistanceTo(pressedAt) > PlannerScreen.DRAG_DISTANCE)
                return;

            // Taking the tag removes it, and the map must first see the mouse button come up.
            Callable.From(() => Guard.Run(() => take(step, route))).CallDeferred();
        };
        return tag;
    }

    private static Panel LockSign(Lock found, Rect2 place)
    {
        string elites = found.Elites == 1 ? "1 elite ahead" : $"{found.Elites} elites ahead";
        return Style.Sign(place, "No way off now:", elites);
    }

    /// <summary>Sets out what the tags keep clear of.</summary>
    private TagPlacer Avoid(MapNodes nodes, RouteView view)
    {
        TagPlacer placer = new((screen.Size.X / 2) - HALF_MAP, (screen.Size.X / 2) + HALF_MAP);

        foreach ((Spot spot, NMapPoint point) in nodes.Points)
        {
            bool lit = view.LitRooms.Contains(spot);
            // The pen draws round the rooms of the plan, and the game swells the rooms you can step to next.
            float share = lit
                && view.Plan is
                    { } plan ? plan.Rooms.Contains(spot) ? 1.25f : 1.7f :
                point.IsEnabled ? 1.1f :
                lit ? 0.9f : 0.75f;
            placer.AvoidRoom(Middle(spot), act.WidthOf(point) * share);
        }

        foreach (Step step in nodes.Map.Steps.Union(view.Lit))
        {
            if (nodes.Points.ContainsKey(step.From) && nodes.Points.ContainsKey(step.To))
                placer.AvoidLine(Middle(step.From), Middle(step.To), view.Lit.Contains(step));
        }

        return placer;
    }

    private Rect2 Place(TagPlacer placer, Step step, float width, float height)
    {
        Box box = placer.Place(Middle(step.From), Middle(step.To), width, height);
        return new Rect2(box.X, box.Y, box.Width, box.Height);
    }

    private Vector2 Middle(Spot spot)
    {
        return act.CentreOf(nodes!.Points[spot]).ToLayout();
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

        Godot.Vector2 size = marker.Size * 0.6f;
        Godot.Vector2 tip = act.CentreOf(here) + new Godot.Vector2(0, -act.WidthOf(here) * 0.4f);
        layer.DrawTextureRect(marker.Texture, new Rect2(tip - new Godot.Vector2(size.X / 2, size.Y), size), false);
    }
}
