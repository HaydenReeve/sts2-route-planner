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

namespace RoutePlanner.Display;

/// <summary>
///     Draws a plan with the player's own map pen, so that the whole party sees it. This is the only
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

    /// <summary>
    ///     What this pen has drawn on this map. The eraser only ever follows these.
    /// </summary>
    private readonly List<PenStroke> made = [];

    private readonly Queue<PenStroke> strokes = [];

    private IReadOnlySet<Spot> rooms = new HashSet<Spot>();
    private double wait;

    /// <summary>
    ///     Whether the pen is on the map right now, within one call.
    /// </summary>
    public bool IsDown { get; private set; }

    public bool HasMore => strokes.Count > 0;

    /// <summary>
    ///     What has to change on the map before it shows this plan, and nothing that this pen drew for an
    ///     older one. Without a plan, only the older ones have to go.
    /// </summary>
    public Redraw Missing(MapNodes nodes, Plan? plan)
    {
        IReadOnlyList<Piece> pieces = plan is null
            ? []
            : new Sketch(plan, room => RingOf(nodes, room), [.. nodes.Points.Keys]).Pieces();
        return Redraw.For(pieces, OwnStrokes(), made, nodes.Map.Here.Row);
    }

    /// <summary>
    ///     Starts to draw what isn't on the map yet.
    /// </summary>
    /// <param name="nodes">The rooms of the map.</param>
    /// <param name="plan">What the map should show.</param>
    /// <param name="onTheWay">
    ///     The rooms of every route that fits. The pen stops once the player is in any other.
    /// </param>
    public void Start(MapNodes nodes, Plan? plan, IReadOnlySet<Spot> onTheWay)
    {
        strokes.Clear();
        rooms = onTheWay;

        foreach (PenStroke stroke in Missing(nodes, plan).Strokes)
            strokes.Enqueue(stroke);
    }

    /// <summary>
    ///     Skips the strokes that are behind the player, or all of them once the player is on no route
    ///     that fits.
    /// </summary>
    public void OnMoved(Spot here)
    {
        List<PenStroke> ahead = strokes.Where(stroke => rooms.Contains(here) && stroke.Row >= here.Row).ToList();
        strokes.Clear();
        ahead.ForEach(strokes.Enqueue);
    }

    /// <summary>
    ///     Forgets what it drew, because the game is about to clear the map.
    /// </summary>
    public void Forget()
    {
        Stop();
        made.Clear();
    }

    /// <summary>Leaves the rest of the plan undrawn.</summary>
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
            Draw(strokes.Dequeue());
            drew = true;
        }

        return drew;
    }

    /// <summary>
    ///     Draws one whole stroke within one call, so the mouse can't add to it.
    /// </summary>
    private void Draw(PenStroke stroke)
    {
        IsDown = true;

        // A repair repeats the old stroke exactly, so it is already here.
        if (!stroke.Erases && !made.Any(old => old.Points.SequenceEqual(stroke.Points)))
            made.Add(stroke);

        try
        {
            // The game splits a full message wherever it fills up. Spare ends fill the one that waits, so
            // this stroke gets a message of its own.
            while ((waitingOf(drawings)?.Events.Count ?? 0) % EVENTS_PER_STROKE != 0)
                drawings.StopLineLocal();

            drawings.BeginLineLocal(
                stroke.Points[0].ToGodot(),
                stroke.Erases ? DrawingMode.Erasing : DrawingMode.Drawing
            );

            foreach (Vector2 place in stroke.Points.Skip(1))
                drawings.UpdateCurrentLinePositionLocal(place.ToGodot());

            drawings.StopLineLocal();
        }
        finally
        {
            IsDown = false;
        }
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
