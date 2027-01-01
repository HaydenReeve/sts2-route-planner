using System;

using HarmonyLib;

using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

namespace RoutePlanner.Display;

/// <summary>
///     Clicks the next room for the player when there is only one way to go.
/// </summary>
internal sealed class AutoMove(NMapScreen screen)
{
    /// <summary>
    ///     What the game runs when the player clicks a room. It makes the game's own last checks.
    /// </summary>
    private static readonly Action<NMapPoint> click
        = AccessTools.MethodDelegate<Action<NMapPoint>>(AccessTools.Method(typeof(NMapPoint), "OnRelease"));

    /// <summary>
    ///     Whether the game opened the map because the room is done, and the mod hasn't clicked since. The
    ///     player can also open the map from the top bar, during a fight or with rewards left to take, and
    ///     that doesn't count. The mod moves the player once for each opening.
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

    /// <summary>
    ///     Clicks the room on the first frame that the player could click it. If the player has scrolled
    ///     away to pick a later room, the map first scrolls back to this one. In a party, a second click
    ///     then pings the room for the others. The first click has set the vote by then, on a client too,
    ///     so the second one can't vote. The game drops the second click when the first one already moves
    ///     the party.
    /// </summary>
    /// <param name="next">The only room to go to.</param>
    public void Tick(NMapPoint next)
    {
        if (!isDue || !CanClick(next))
            return;

        if (!screen.IsNodeOnScreen(next))
        {
            if (MapNodes.IsFree(screen))
                MapView.ScrollTo(screen, next.Point.coord.row);

            return;
        }

        click(next);

        if (MapNodes.VoteOf(screen) is null)
            return;

        isDue = false;
        click(next);
    }

    /// <summary>
    ///     Whether the player could click this room now to move there, once it is on the screen. After a
    ///     vote the mod doesn't start another move, because a click would ping the same room or change the
    ///     vote to another.
    /// </summary>
    private bool CanClick(NMapPoint point)
    {
        return screen.IsTravelEnabled
            && MapNodes.TakesClicks(screen)
            && point.IsEnabled
            && !HasRewardsLeft()
            && MapNodes.VoteOf(screen) is null;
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
