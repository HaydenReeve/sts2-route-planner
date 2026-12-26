using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using HarmonyLib;

using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Flavor;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Saves.MapDrawing;

using RoutePlanner.Layout;
using RoutePlanner.Routes;

using Points = System.Collections.Generic.IReadOnlyList<System.Numerics.Vector2>;

namespace RoutePlanner.Display;

/// <summary>
///     Draws a route with the player's own map pen, so that the whole party sees it. This is the only
///     part of the planner that sends anything to other players.
/// </summary>
internal sealed class RoutePen(NMapScreen screen, WholeActView act)
{
    /// <summary>
    ///     The time between two strokes, which is about as often as the game sends a hand-drawn line.
    /// </summary>
    private const double SECONDS_PER_STROKE = 0.045;

    /// <summary>
    ///     The game sends a start, each further place, and an end.
    /// </summary>
    private const int EVENTS_PER_STROKE = Scribble.POINTS + 1;

    private static readonly AccessTools.FieldRef<NMapDrawings, MapDrawingMessage?> waitingOf
        = AccessTools.FieldRefAccess<NMapDrawings, MapDrawingMessage?>("_queuedMessage");

    private readonly NMapDrawings drawings = screen.Drawings;
    private readonly Queue<(Step Step, Points Points)> strokes = [];

    private IReadOnlyList<Spot> rooms = [];
    private double wait;

    /// <summary>
    ///     Whether the pen is on the map right now, within one call.
    /// </summary>
    public bool IsDown { get; private set; }

    public bool HasMore => strokes.Count > 0;

    /// <summary>
    ///     The steps that this player's strokes already show, each with the circle round its second room.
    ///     It reads the map itself, so it also knows about strokes from a saved run, the eraser, and the
    ///     button that clears them all.
    /// </summary>
    public IReadOnlySet<Step> Drawn(MapNodes nodes, Route route)
    {
        return Missing(nodes, route).Where(step => step.Strokes.Count == 0).Select(step => step.Step).ToHashSet();
    }

    /// <summary>
    ///     Starts to draw what isn't on the map yet, in the order the player walks it.
    /// </summary>
    public void Start(MapNodes nodes, Route route)
    {
        strokes.Clear();
        rooms = route.Rooms;

        foreach ((Step step, List<Points> missing) in Missing(nodes, route))
        {
            foreach (Points stroke in missing)
                strokes.Enqueue((step, stroke));
        }
    }

    /// <summary>
    ///     Skips the part of the route that is behind the player, or all of it once they leave the route.
    /// </summary>
    public void OnMoved(Spot here)
    {
        if (!rooms.Contains(here))
            Stop();

        while (strokes.TryPeek(out (Step Step, Points Points) next) && next.Step.From.Row < here.Row)
            strokes.Dequeue();
    }

    /// <summary>Leaves the rest of the route undrawn.</summary>
    public void Stop()
    {
        strokes.Clear();
    }

    /// <summary>
    ///     Draws the strokes that are due, and says whether there were any. It waits while the player
    ///     draws by hand.
    /// </summary>
    public bool Tick(double delta)
    {
        if (!HasMore || drawings.IsLocalDrawing())
            return false;

        // A slow frame draws two strokes at most, so the messages never go out in a burst.
        wait = Math.Min(wait + delta, SECONDS_PER_STROKE * 2);
        bool drew = false;

        for (; wait >= SECONDS_PER_STROKE && HasMore; wait -= SECONDS_PER_STROKE)
        {
            Draw(strokes.Dequeue().Points);
            drew = true;
        }

        return drew;
    }

    /// <summary>
    ///     Draws one whole stroke within one call, so the mouse can't add to it.
    /// </summary>
    private void Draw(Points stroke)
    {
        IsDown = true;

        try
        {
            // The game splits a full message wherever it fills up. Spare ends fill the one that waits, so
            // this stroke gets a message of its own.
            while ((waitingOf(drawings)?.Events.Count ?? 0) % EVENTS_PER_STROKE != 0)
                drawings.StopLineLocal();

            drawings.BeginLineLocal(stroke[0].ToGodot(), DrawingMode.Drawing);

            foreach (Vector2 place in stroke.Skip(1))
                drawings.UpdateCurrentLinePositionLocal(place.ToGodot());

            drawings.StopLineLocal();
        }
        finally
        {
            IsDown = false;
        }
    }

    /// <summary>
    ///     The strokes that each step of a route still needs: its line, then the circle round its second
    ///     room.
    /// </summary>
    private List<(Step Step, List<Points> Strokes)> Missing(MapNodes nodes, Route route)
    {
        List<Stroke> found = OwnStrokes();
        List<Ring> rings = route.Rooms.Select(room => RingOf(nodes, room)).ToList();
        List<(Step, List<Points>)> missing = [];

        for (int i = 1; i < rings.Count; i++)
        {
            Step step = new(route.Rooms[i - 1], route.Rooms[i]);
            (Ring from, Ring to) = (rings[i - 1], rings[i]);
            Points line = Scribble.Line(
                rings[Math.Max(i - 2, 0)].Middle,
                from,
                to,
                rings[Math.Min(i + 1, rings.Count - 1)].Middle,
                (Seed(step.From) * 64) + Seed(step.To)
            );
            List<Points> needed = Scribble
                .Circle(to, Seed(step.To))
                .Where(circle => !Stroke.Holds(found, stroke => stroke.Follows(circle)))
                .ToList();

            if (line.Count > 0 && !Stroke.Holds(found, stroke => stroke.Joins(from, to)))
                needed.Insert(0, line);

            missing.Add((step, needed));
        }

        return missing;
    }

    private Ring RingOf(MapNodes nodes, Spot room)
    {
        NMapPoint point = nodes.Points[room];
        Vector2 middle = (WholeActView.PlaceOf(point) - drawings.Position).ToLayout();
        float width = act.FullWidthOf(point);
        return point switch
        {
            NNormalMapPoint => new Ring(middle, width * 0.53f, width * 0.48f),
            NBossMapPoint => new Ring(middle, width * 0.51f, width * 0.42f),
            _ => new Ring(middle, width * 0.5f, width * 0.5f),
        };
    }

    /// <summary>
    ///     A room keeps its number on every map, so its circle always looks the same.
    /// </summary>
    private static int Seed(Spot room)
    {
        return (room.Row * 8) + room.Col;
    }

    private List<Stroke> OwnStrokes()
    {
        SerializablePlayerMapDrawings? own = drawings
            .GetSerializableMapDrawings()
            .drawings.FirstOrDefault(player => player.playerId == LocalContext.NetId);
        return own?.lines.Select(line => new Stroke(line.isEraser, line.mapPoints.Select(Place).ToList())).ToList()
            ?? [];
    }

    /// <summary>
    ///     Undoes the game's own sum for a saved point. The game draws at half size.
    /// </summary>
    private Vector2 Place(Godot.Vector2 saved)
    {
        Godot.Vector2 half = (saved * new Godot.Vector2(960, drawings.Size.Y))
            + new Godot.Vector2(drawings.Size.X * 0.5f, 0);
        return (half * 2).ToLayout();
    }
}
