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
///     Draws a route with the player's own map pen, so that the whole party sees it. This is the only
///     part of the planner that sends anything to other players.
/// </summary>
internal sealed class RoutePen(NMapScreen screen, WholeActView act)
{
    /// <summary>
    ///     What the game sends for one step: a start, a place, and an end.
    /// </summary>
    private const int EVENTS_PER_STEP = 3;

    private static readonly AccessTools.FieldRef<NMapDrawings, MapDrawingMessage?> waitingOf
        = AccessTools.FieldRefAccess<NMapDrawings, MapDrawingMessage?>("_queuedMessage");

    private readonly NMapDrawings drawings = screen.Drawings;

    public bool IsDrawing { get; private set; }

    /// <summary>
    ///     The steps that this player's strokes already show. It reads the map itself, so it also knows
    ///     about strokes from a saved run, the eraser, and the button that clears them all.
    /// </summary>
    public IReadOnlySet<Step> Drawn(MapNodes nodes, IEnumerable<Step> steps)
    {
        SerializablePlayerMapDrawings? own = drawings
            .GetSerializableMapDrawings()
            .drawings.FirstOrDefault(player => player.playerId == LocalContext.NetId);

        if (own is null)
            return new HashSet<Step>();

        List<Stroke> strokes = own
            .lines.Select(line => new Stroke(line.isEraser, line.mapPoints.Select(Place).ToList()))
            .ToList();
        return steps.Where(step => LineOf(nodes, step)?.IsIn(strokes) == true).ToHashSet();
    }

    /// <summary>
    ///     Draws the steps that aren't on the map yet. Each is a whole stroke within one frame, so the
    ///     mouse can't add to it, and a message lost on the way costs whole steps and never bends a line.
    /// </summary>
    public void Draw(MapNodes nodes, IReadOnlyCollection<Step> steps)
    {
        IReadOnlySet<Step> drawn = Drawn(nodes, steps);
        IsDrawing = true;

        try
        {
            // The game splits a full message wherever it fills up, and one message holds a whole number of
            // steps. Spare ends move the first step to a place where no step is split.
            while ((waitingOf(drawings)?.Events.Count ?? 0) % EVENTS_PER_STEP != 0)
                drawings.StopLineLocal();

            foreach (Step step in steps.Where(step => !drawn.Contains(step)))
            {
                if (LineOf(nodes, step) is not
                    { } line)
                    continue;

                drawings.BeginLineLocal(line.Start.ToGodot(), DrawingMode.Drawing);
                drawings.UpdateCurrentLinePositionLocal(line.End.ToGodot());
                drawings.StopLineLocal();
            }
        }
        finally
        {
            IsDrawing = false;
        }
    }

    private PenLine? LineOf(MapNodes nodes, Step step)
    {
        if (!nodes.Points.TryGetValue(step.From, out NMapPoint? from)
            || !nodes.Points.TryGetValue(step.To, out NMapPoint? to))
            return null;

        return PenLine.Between(
            (WholeActView.PlaceOf(from) - drawings.Position).ToLayout(),
            (WholeActView.PlaceOf(to) - drawings.Position).ToLayout(),
            act.FullWidthOf(from) * 0.5f,
            act.FullWidthOf(to) * 0.5f
        );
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
