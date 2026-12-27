// Harmony calls these by reflection.
// ReSharper disable UnusedMember.Global
// ReSharper disable InconsistentNaming

using System;
using System.Collections.Generic;
using System.Reflection;

using Godot;

using HarmonyLib;

using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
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
///     A closed map has no frames of its own, so the planner tidies up before the game closes it.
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
///     Shows the planner every press while the map is open, before the game acts on it. The game turns
///     its hotkeys and the controller into actions, so other keys don't count. The select button's
///     press and release stop here when the planner's ring uses them.
/// </summary>
[HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen._Input))]
internal static class MapInputPatch
{
    public static bool Prefix(NMapScreen __instance, InputEvent inputEvent)
    {
        if (inputEvent is InputEventPanGesture or InputEventMouseButton
            {
                Pressed: true,
            } or InputEventAction
            {
                Pressed: true,
            })
            Guard.Run(() => Guard.Planner?.OnPressed(inputEvent));

        if (inputEvent is InputEventKey
            {
                Pressed: true, Echo: false, Keycode: Key.V,
            } key
            && key.IsCommandOrControlPressed())
            Guard.Run(() => Guard.Planner?.OnPaste());

        bool taken = false;
        Guard.Run(() => taken = Guard.Planner?.Takes(inputEvent) == true);

        if (taken)
            __instance.GetViewport().SetInputAsHandled();

        return !taken;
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

/// <summary>
///     The game moves the map to its scroll position each frame, so it waits while the whole act
///     shows.
/// </summary>
[HarmonyPatch(typeof(NMapScreen), "UpdateScrollPosition")]
internal static class MapScrollPatch
{
    public static bool Prefix()
    {
        if (Guard.Planner is not
            {
                ShowsWholeAct: true,
            })
            return true;

        // The game does this here too, so other players' cursors stay on the map.
        NGame.Instance?.RemoteCursorContainer.ForceUpdateAllCursors();
        return false;
    }
}

/// <summary>
///     Every pen starts and moves its line through these two, and the game then sends the same place
///     to the other players. In the whole-act view that place is wrong until it is corrected here.
/// </summary>
[HarmonyPatch]
internal static class PenPatch
{
    public static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(NMapDrawings), nameof(NMapDrawings.BeginLineLocal));
        yield return AccessTools.Method(typeof(NMapDrawings), nameof(NMapDrawings.UpdateCurrentLinePositionLocal));
    }

    public static void Prefix(NMapDrawings __instance, ref Vector2 position)
    {
        if (Guard.Planner is
            {
                ShowsWholeAct: true, HoldsPen: false,
            })
            position = WholeActView.CorrectPlace(__instance.GetGlobalTransform(), position);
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
///     The game sends the player's cursor to the others as a place on the map, which needs the same
///     correction.
/// </summary>
[HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen.GetNetPositionFromScreenPosition))]
internal static class CursorPatch
{
    public static void Prefix(ref Vector2 screenPosition)
    {
        if (Guard.Planner is
            {
                ShowsWholeAct: true,
            } planner)
            screenPosition = WholeActView.PrepareForGame(planner.Parchment, screenPosition);
    }
}

/// <summary>
///     The start room sets its own size each frame while it is the next step, after the map screen's
///     turn.
/// </summary>
[HarmonyPatch(typeof(NAncientMapPoint), nameof(NAncientMapPoint._Process))]
internal static class StartRoomPatch
{
    public static void Postfix(NAncientMapPoint __instance)
    {
        Guard.Run(() => Guard.Planner?.OnStartRoomSized(__instance));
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
