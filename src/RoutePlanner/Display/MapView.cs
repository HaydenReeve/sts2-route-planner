using System;

using Godot;

using HarmonyLib;

using MegaCrit.Sts2.Core.Nodes.Screens.Map;

namespace RoutePlanner.Display;

/// <summary>
///     Where the rooms are on the game's own map, and how it scrolls.
/// </summary>
internal static class MapView
{
    private static readonly AccessTools.FieldRef<NMapScreen, Vector2> scrollTarget
        = AccessTools.FieldRefAccess<NMapScreen, Vector2>("_targetDragPos");

    private static readonly Func<NMapScreen, int, float> scrollOfRow
        = AccessTools.MethodDelegate<Func<NMapScreen, int, float>>(
            AccessTools.Method(typeof(NMapScreen), "GetRowScrollPos")
        );

    /// <summary>
    ///     Scrolls to a row of rooms, as the game does for the player's room.
    /// </summary>
    public static void ScrollTo(NMapScreen screen, int row)
    {
        scrollTarget(screen) = new Vector2(0, scrollOfRow(screen, row));
    }

    /// <summary>
    ///     Scrolls by this much. More than 0 leads to the later rooms.
    /// </summary>
    public static void ScrollBy(NMapScreen screen, float distance)
    {
        scrollTarget(screen) += new Vector2(0, distance);
    }

    /// <summary>The middle of a room.</summary>
    public static Vector2 CentreOf(NMapPoint point)
    {
        return point.Position + point.PivotOffset;
    }

    /// <summary>
    ///     How wide the game's picture of a room is. The start room swells and shrinks a little while it
    ///     is the next step, which doesn't count.
    /// </summary>
    public static float WidthOf(NMapPoint point)
    {
        return point switch
        {
            NNormalMapPoint => 96f,
            NBossMapPoint => 374f * point.Scale.X,
            _ => 208f,
        };
    }
}
