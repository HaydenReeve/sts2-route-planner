using System.Collections.Generic;
using System.Linq;

using Godot;

using HarmonyLib;

using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Runs;

using RoutePlanner.Routes;

namespace RoutePlanner.Display;

/// <summary>
///     Reads the act map from the run and the rooms from the map screen. It only ever reads.
/// </summary>
internal sealed class MapNodes
{
    private static readonly AccessTools.FieldRef<NMapScreen, RunState?> runOf
        = AccessTools.FieldRefAccess<NMapScreen, RunState?>("_runState");

    private static readonly AccessTools.FieldRef<NMapScreen, Dictionary<MapCoord, NMapPoint>> pointsOf
        = AccessTools.FieldRefAccess<NMapScreen, Dictionary<MapCoord, NMapPoint>>("_mapPointDictionary");

    private static readonly AccessTools.FieldRef<NMapScreen, Tween?> openingOf
        = AccessTools.FieldRefAccess<NMapScreen, Tween?>("_actAnimTween");

    private static readonly IComparer<Spot> byPlace
        = Comparer<Spot>.Create((one, other) => (one.Row, one.Col).CompareTo((other.Row, other.Col)));

    public IReadOnlyDictionary<Spot, NMapPoint> Points { get; }

    public IReadOnlyList<Spot> Visited { get; }

    public RoomMap Map { get; }

    /// <summary>Whether anyone else plays this run.</summary>
    public bool InParty { get; }

    /// <summary>The colour of the player's own map pen.</summary>
    public Color PenColor { get; }

    private MapNodes(RunState run, Dictionary<MapCoord, NMapPoint> points)
    {
        Points = points.ToDictionary(point => At(point.Key), point => point.Value);
        Visited = run.VisitedMapCoords.Select(At).ToList();
        InParty = run.Players.Count > 1;
        PenColor = LocalContext.GetMe(run)?.Character.MapDrawingColor ?? Style.Danger;

        Dictionary<Spot, Room> rooms = points
            .Values.Select(node => node.Point)
            .ToDictionary(
                point => At(point.coord),
                point => new Room(At(point.coord), Style.KindOf(point.PointType), Next(point.Children))
            );

        MapPoint here = run.CurrentMapPoint is
                { } current
            && rooms.ContainsKey(At(current.coord))
                ? current
                : run.Map.StartingMapPoint;
        bool free = Hook.ShouldAllowFreeTravel(run);
        List<Spot> reachable = free ? Next(MapTravel.GetTravelablePointsFrom(run, here)) : [];
        // The last row has no row after it, only the line to the boss.
        Map = new RoomMap(rooms, At(here.coord), reachable.Count > 0 ? reachable : null, reachable.Count > 0);

        List<Spot> Next(IEnumerable<MapPoint> next)
        {
            return next
                .Select(point => At(point.coord))
                .Where(spot => Points.ContainsKey(spot))
                .Order(byPlace)
                .ToList();
        }
    }

    /// <summary>
    ///     Returns nothing until the screen has a run and a map.
    /// </summary>
    public static MapNodes? Read(NMapScreen screen)
    {
        return runOf(screen) is
                { } run
            && pointsOf(screen) is
            {
                Count: > 1,
            } points
            && points.ContainsKey(run.Map.StartingMapPoint.coord)
                ? new MapNodes(run, points)
                : null;
    }

    /// <summary>
    ///     How many rooms the player has entered in this act, which is cheap to ask each frame.
    /// </summary>
    public static int VisitedCount(NMapScreen screen)
    {
        return runOf(screen)?.VisitedMapCoords.Count ?? 0;
    }

    /// <summary>
    ///     Whether the player can press what is on the map, and the map has finished its slide at the
    ///     start of an act.
    /// </summary>
    public static bool IsFree(NMapScreen screen)
    {
        return TakesClicks(screen) && openingOf(screen)?.IsRunning() != true;
    }

    /// <summary>
    ///     Whether the map is the top screen, the party stands still, and the pens are away. The slide at
    ///     the start of an act doesn't count, because the game accepts clicks during it.
    /// </summary>
    public static bool TakesClicks(NMapScreen screen)
    {
        return ActiveScreenContext.Instance.IsCurrent(screen)
            && !screen.IsTraveling
            && screen.Drawings.GetLocalDrawingMode() == DrawingMode.None;
    }

    /// <summary>
    ///     The room the player has voted to go to, if any.
    /// </summary>
    public static Spot? VoteOf(NMapScreen screen)
    {
        return runOf(screen) is
                { } run
            && LocalContext.GetMe(run) is
                { } me
            && RunManager.Instance.MapSelectionSynchronizer.GetVote(me) is
                { } vote
                ? At(vote.coord)
                : null;
    }

    public static Spot At(MapCoord coord)
    {
        return new Spot(coord.col, coord.row);
    }
}
