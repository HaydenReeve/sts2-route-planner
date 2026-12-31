// Harmony calls these by reflection.
// ReSharper disable UnusedMember.Global
// ReSharper disable InconsistentNaming

using System;

using Godot;

using HarmonyLib;

using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Reaction;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Display;

namespace RoutePlanner;

/// <summary>
///     Runs the mod's code so that no exception reaches the game. The first one takes the planner off
///     the map for the rest of the session.
/// </summary>
internal static class Guard
{
    private static bool stopped;

    public static PlannerScreen? Planner { get; set; }

    public static void Run(Action work)
    {
        if (stopped)
            return;

        try
        {
            work();
        }
        catch (Exception ex)
        {
            stopped = true;
            Log.Warn($"[RoutePlanner] Switched off: {ex}");

            try
            {
                Planner?.Remove();
            }
            catch (Exception again)
            {
                Log.Warn($"[RoutePlanner] Couldn't put the map back: {again}");
            }

            Planner = null;
        }
    }
}

[HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen._Ready))]
internal static class MapReadyPatch
{
    public static void Postfix(NMapScreen __instance)
    {
        Guard.Run(() =>
            {
                PlannerScreen planner = new(__instance);
                Guard.Planner = planner;
                // The game frees the map screen with the run, and still changes modes in its menus.
                __instance.TreeExiting += () =>
                {
                    if (Guard.Planner == planner)
                        Guard.Planner = null;
                };
            }
        );
    }
}

[HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen.SetMap))]
internal static class SetMapPatch
{
    public static void Prefix(NMapScreen __instance)
    {
        Guard.Run(() => Guard.Planner?.BeforeMapSet(__instance));
    }

    public static void Postfix(NMapScreen __instance)
    {
        Guard.Run(() => Guard.Planner?.OnMapSet(__instance));
    }
}

[HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen.Open))]
internal static class MapOpenPatch
{
    public static void Prefix(NMapScreen __instance, bool isOpenedFromTopBar)
    {
        if (!__instance.IsOpen)
            Guard.Run(() => Guard.Planner?.BeforeOpen(__instance, !isOpenedFromTopBar));
    }

    public static void Postfix(NMapScreen __instance)
    {
        Guard.Run(() => Guard.Planner?.OnOpened(__instance));
    }
}

/// <summary>
///     The planner tidies up before the game closes the map, because a closed map has no frames.
/// </summary>
[HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen.Close))]
internal static class MapClosePatch
{
    public static void Prefix(NMapScreen __instance)
    {
        if (__instance.IsOpen)
            Guard.Run(() => Guard.Planner?.BeforeClose(__instance));
    }
}

[HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen._Process))]
internal static class MapProcessPatch
{
    public static void Postfix(double delta)
    {
        Guard.Run(() => Guard.Planner?.Tick(delta));
    }
}

/// <summary>
///     Shows the planner what the player presses while the map is open, before the game acts on it.
///     The select button's press and release stop here when the planner's ring uses them.
/// </summary>
[HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen._Input))]
internal static class MapInputPatch
{
    public static bool Prefix(NMapScreen __instance, InputEvent inputEvent)
    {
        bool taken = false;
        Guard.Run(() => taken = Guard.Planner?.Takes(inputEvent) == true);

        if (taken)
            __instance.GetViewport().SetInputAsHandled();

        return !taken;
    }
}

/// <summary>
///     Blocks pressed Command or Ctrl key events from reaching the emote wheel while closed.
/// </summary>
[HarmonyPatch(typeof(NReactionWheel), nameof(NReactionWheel._Input))]
internal static class ReactionWheelPatch
{
    public static bool Prefix(NReactionWheel __instance, InputEvent inputEvent)
    {
        return __instance.Visible
            || inputEvent is not InputEventKey
            {
                Pressed: true,
            } key
            || !key.IsCommandOrControlPressed();
    }
}

/// <summary>
///     Tells the planner when the player changes between the mouse, a controller, and the direction
///     keys.
/// </summary>
[HarmonyPatch(typeof(NControllerManager), "ControlModeChanged")]
internal static class ControlModePatch
{
    public static void Postfix()
    {
        Guard.Run(() => Guard.Planner?.OnControlModeChanged());
    }
}

/// <summary>
///     The game's legend button moves the focus between the map and the legend. The game knows only
///     its own rows. The planner leaves its own buttons first.
/// </summary>
[HarmonyPatch(typeof(NMapScreen), "OnLegendHotkeyPressed")]
internal static class LegendHotkeyPatch
{
    public static bool Prefix()
    {
        bool left = false;
        Guard.Run(() => left = Guard.Planner?.LeaveLegend() == true);
        return !left;
    }

    public static void Postfix()
    {
        Guard.Run(() => Guard.Planner?.OnLegendEntered());
    }
}

/// <summary>Tells the planner when a stroke ends.</summary>
[HarmonyPatch(typeof(NMapDrawings), nameof(NMapDrawings.StopLineLocal))]
internal static class StrokePatch
{
    public static void Postfix()
    {
        Guard.Run(() => Guard.Planner?.OnDrawingsChanged());
    }
}

/// <summary>
///     Tells the planner when the player clears their strokes.
/// </summary>
[HarmonyPatch(typeof(NMapDrawings), nameof(NMapDrawings.ClearDrawnLinesLocal))]
internal static class ClearPatch
{
    public static void Postfix()
    {
        Guard.Run(() => Guard.Planner?.OnDrawingsCleared());
    }
}

/// <summary>
///     The game photographs the map at its full height, so the planner steps aside first.
/// </summary>
[HarmonyPatch(typeof(NMapShareButton), "OnRelease")]
internal static class SharePatch
{
    public static void Prefix()
    {
        Guard.Run(() => Guard.Planner?.StepAside());
    }
}
