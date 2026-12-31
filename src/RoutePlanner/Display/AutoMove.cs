using System;

using Godot;

using HarmonyLib;

using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

namespace RoutePlanner.Display;

/// <summary>
///     Clicks the next room for the player as soon as there is only one way to go.
/// </summary>
internal sealed class AutoMove(NMapScreen screen)
{
    /// <summary>
    ///     What the game runs when the player clicks a room. It makes the game's own last checks.
    /// </summary>
    private static readonly Action<NMapPoint> click
        = AccessTools.MethodDelegate<Action<NMapPoint>>(AccessTools.Method(typeof(NMapPoint), "OnRelease"));

    /// <summary>
    ///     Whether the game opened the map because the room is done, and nothing has been clicked since.
    ///     The player can also open it from the top bar, during a fight or with rewards left to take. The
    ///     game can take a moment to act on a click, and a second one could ping the room.
    /// </summary>
    private bool isDue;

    /// <summary>
    ///     Starts off, and stays as the player leaves it until the game closes.
    /// </summary>
    public static bool IsOn { get; set; }

    /// <param name="byGame">
    ///     Whether the game opens the map because the room is done.
    /// </param>
    public void OnOpening(bool byGame)
    {
        isDue = byGame;
    }

    /// <param name="next">The only room to go to.</param>
    public void Tick(NMapPoint next)
    {
        if (!isDue || !CanClick(next))
            return;

        isDue = false;
        click(next);
    }

    /// <summary>
    ///     Whether a click on this room would move the player, and nobody needs them elsewhere. A second
    ///     vote for a room would ping it, so a vote also ends this. With a controller, the game ignores a
    ///     press on a room that is off the screen.
    /// </summary>
    private bool CanClick(NMapPoint point)
    {
        return screen.IsTravelEnabled
            && MapNodes.IsFree(screen)
            && point.IsEnabled
            && (screen.IsNodeOnScreen(point) || !PlannerScreen.StepsByFocus)
            && Input.GetMouseButtonMask() == 0
            && !HasRewardsLeft()
            && !MapNodes.HasVoted(screen);
    }

    /// <summary>
    ///     Skipping the rewards opens the map as if the room were done, and keeps their screen behind it.
    /// </summary>
    private static bool HasRewardsLeft()
    {
        return NOverlayStack.Instance?.Peek() is not (null or NRewardsScreen
        {
            IsComplete: true,
        });
    }
}
