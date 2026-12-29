using System;
using System.Collections.Generic;
using System.Linq;

using Godot;

using HarmonyLib;

using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Flavor;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Saves.MapDrawing;

using RoutePlanner.Layout;

namespace RoutePlanner.Display;

/// <summary>
///     Draws and rubs out strokes with the player's own map pen, so that the whole party sees them.
///     Only this sends drawings to other players.
/// </summary>
/// <param name="drawings">The game's own drawings.</param>
/// <param name="onStroke">
///     Hears of each new stroke as it goes on the map.
/// </param>
internal sealed class MapPen(NMapDrawings drawings, Action<PenStroke>? onStroke = null)
{
    private static readonly AccessTools.FieldRef<NMapDrawings, MapDrawingMessage?> waitingOf
        = AccessTools.FieldRefAccess<NMapDrawings, MapDrawingMessage?>("_queuedMessage");

    private readonly Dictionary<ulong, (int Count, int Points, Vector2 Last, IReadOnlyList<Stroke> Live)> remoteCache =
        [];

    private Queue<IReadOnlyList<PenStroke>> messages = [];
    private double wait;

    /// <summary>
    ///     Whether the pen is on the map right now, within one call.
    /// </summary>
    public bool IsDown { get; private set; }

    public bool HasMore => messages.Count > 0;

    /// <summary>
    ///     Takes these strokes in place of the ones that wait.
    /// </summary>
    public void Take(IEnumerable<PenStroke> strokes)
    {
        messages = new Queue<IReadOnlyList<PenStroke>>(PenMessages.Pack(strokes));
    }

    /// <summary>
    ///     Drops the waiting strokes that fail the check, and adds the others at the end.
    /// </summary>
    public void Change(Func<PenStroke, bool> stays, IEnumerable<PenStroke> more)
    {
        Take(messages.SelectMany(message => message).Where(stays).Concat(more).ToList());
    }

    /// <summary>
    ///     Draws the strokes that are due, and says whether there were any. It waits while the player
    ///     draws by hand.
    /// </summary>
    public bool Tick(double delta)
    {
        if (!HasMore || drawings.IsLocalDrawing())
            return false;

        // A slow frame sends two messages at most, so they never go out in a burst.
        wait = Math.Min(wait + delta, PenMessages.SECONDS * 2);
        bool drew = false;

        for (; wait >= PenMessages.SECONDS && HasMore; wait -= PenMessages.SECONDS)
        {
            IReadOnlyList<PenStroke> message = messages.Dequeue();

            foreach (PenStroke stroke in message)
                onStroke?.Invoke(stroke);

            Draw(message);
            drew = true;
        }

        return drew;
    }

    /// <summary>
    ///     Draws these strokes at once, ahead of the ones that wait. The pen's strokes among them only
    ///     repeat what was there, so they aren't new.
    /// </summary>
    public void DrawNow(IEnumerable<PenStroke> strokes)
    {
        foreach (IReadOnlyList<PenStroke> message in PenMessages.Pack(strokes))
            Draw(message);
    }

    /// <summary>The player's own strokes, oldest first.</summary>
    public List<Stroke> OwnStrokes()
    {
        return ReadStrokes(false).Own;
    }

    /// <summary>
    ///     Reads the player's own strokes and, when requested, other players' cached live drawing segments
    ///     from one snapshot of the map drawings.
    /// </summary>
    public (List<Stroke> Own, List<Stroke> Others) ReadStrokes(bool includeOthers)
    {
        SerializableMapDrawings all = drawings.GetSerializableMapDrawings();
        List<Stroke> own = [];
        List<Stroke> others = [];
        HashSet<ulong>? seen = includeOthers ? [] : null;

        foreach (SerializablePlayerMapDrawings player in all.drawings)
        {
            if (player.playerId == LocalContext.NetId)
            {
                own = ToStrokes(player.lines);
                continue;
            }

            if (!includeOthers)
                continue;

            _ = seen!.Add(player.playerId);
            int totalPoints = 0;
            Vector2 last = default;

            foreach (SerializableMapDrawingLine line in player.lines)
            {
                totalPoints += line.mapPoints.Count;

                if (line.mapPoints.Count > 0)
                    last = line.mapPoints[^1];
            }

            if (remoteCache.TryGetValue(
                    player.playerId,
                    out (int Count, int Points, Vector2 Last, IReadOnlyList<Stroke> Live) cached
                )
                && cached.Count == player.lines.Count
                && cached.Points == totalPoints
                && cached.Last == last)
            {
                others.AddRange(cached.Live);
                continue;
            }

            IReadOnlyList<Stroke> live = Stroke.Live(ToStrokes(player.lines));
            remoteCache[player.playerId] = (player.lines.Count, totalPoints, last, live);
            others.AddRange(live);
        }

        if (seen is not null && remoteCache.Count != seen.Count)
        {
            foreach (ulong stale in remoteCache.Keys.Where(id => !seen.Contains(id)).ToList())
                _ = remoteCache.Remove(stale);
        }

        return (own, others);
    }

    /// <summary>
    ///     Clears cached remote live strokes when the map changes.
    /// </summary>
    public void ClearCache()
    {
        remoteCache.Clear();
    }

    private List<Stroke> ToStrokes(IEnumerable<SerializableMapDrawingLine> lines)
    {
        return lines
            .Where(line => line.mapPoints.Count >= 2)
            .Select(line => new Stroke(line.isEraser, line.mapPoints.Select(Place).ToList()))
            .ToList();
    }

    /// <summary>
    ///     Draws whole strokes within one call, so the mouse can't add to them.
    /// </summary>
    private void Draw(IReadOnlyList<PenStroke> message)
    {
        IsDown = true;

        try
        {
            // The game splits a full message wherever it fills up. Spare ends fill the one that waits.
            // These strokes then start a message of their own.
            while ((waitingOf(drawings)?.Events.Count ?? 0) % PenMessages.EVENTS != 0)
                drawings.StopLineLocal();

            foreach (PenStroke stroke in message)
                Draw(stroke);
        }
        finally
        {
            IsDown = false;
        }
    }

    private void Draw(PenStroke stroke)
    {
        drawings.BeginLineLocal(stroke.Points[0].ToGodot(), stroke.Erases ? DrawingMode.Erasing : DrawingMode.Drawing);

        foreach (System.Numerics.Vector2 place in stroke.Points.Skip(1))
            drawings.UpdateCurrentLinePositionLocal(place.ToGodot());

        drawings.StopLineLocal();
    }

    /// <summary>
    ///     Undoes the game's own sum for a saved point. The game draws at half size.
    /// </summary>
    private System.Numerics.Vector2 Place(Vector2 saved)
    {
        Vector2 half = (saved * new Vector2(960, drawings.Size.Y)) + new Vector2(drawings.Size.X * 0.5f, 0);
        return (half * 2).ToLayout();
    }
}
