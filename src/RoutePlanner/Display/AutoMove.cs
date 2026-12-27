using System;

using Godot;

using HarmonyLib;

using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

using RoutePlanner.Routes;

namespace RoutePlanner.Display;

/// <summary>
///     Clicks the next room for the player when there is only one way to go. It shows a countdown
///     round the room first. A press on the map stops it until the player changes their plan.
/// </summary>
internal sealed class AutoMove
{
    /// <summary>
    ///     What the game runs when the player clicks a room. It makes the game's own last checks.
    /// </summary>
    private static readonly Action<NMapPoint> click
        = AccessTools.MethodDelegate<Action<NMapPoint>>(AccessTools.Method(typeof(NMapPoint), "OnRelease"));

    private readonly WholeActView act;
    private readonly MoveClock clock = new();

    /// <summary>
    ///     A <see cref="Node2D"/> for the reason that <see cref="RouteLines"/> gives.
    /// </summary>
    private readonly Node2D layer = new() { Name = "RoutePlannerCountdown" };

    private readonly NMapScreen screen;

    /// <summary>
    ///     Whether the game opened the map because the room is done. The player can also open it from the
    ///     top bar, during a fight or with rewards left to take.
    /// </summary>
    private bool roomIsDone;

    private NMapPoint? target;

    /// <summary>
    ///     Starts off, and stays as the player leaves it until the game closes.
    /// </summary>
    public static bool IsOn { get; set; }

    public bool IsWaiting => clock.IsWaiting;

    public AutoMove(NMapScreen screen, WholeActView act)
    {
        (this.screen, this.act) = (screen, act);
        screen.GetNode<Control>("TheMap").AddChild(layer);
        layer.Draw += () => Guard.Run(Draw);
    }

    public void OnOpening(bool byGame)
    {
        roomIsDone = byGame;
    }

    /// <summary>
    ///     Counts down while the player could click this room, then clicks it. It says whether the
    ///     countdown started or ended.
    /// </summary>
    /// <param name="delta">The seconds since the last frame.</param>
    /// <param name="place">Where the player stands.</param>
    /// <param name="next">
    ///     The only room to go to, or nothing while there is a choice.
    /// </param>
    public bool Tick(double delta, object place, NMapPoint? next)
    {
        bool before = target is not null;
        bool due = clock.Tick(delta, place, IsOn && next is not null && CanClick(next));
        target = clock.IsWaiting ? next : null;

        if (before || target is not null)
        {
            layer.Scale = new Vector2(1, 1 / act.Squash);
            layer.QueueRedraw();
        }

        if (due)
            click(next!);

        return before != target is not null;
    }

    /// <summary>
    ///     A press that is still planning only starts the wait over. Any other press says that the player
    ///     is busy with something else, even while the route is still being drawn.
    /// </summary>
    public void OnPressed(object place, bool planning)
    {
        if (planning)
            clock.Restart();
        else if (IsOn && roomIsDone && screen.IsOpen)
            clock.Settle(place);
    }

    /// <summary>
    ///     Moves the player on from this room after all, because they are planning again.
    /// </summary>
    /// <param name="drawn">Whether the player had the plan drawn.</param>
    public void OnPlanned(bool drawn)
    {
        clock.Resume(drawn);
    }

    /// <summary>
    ///     Lets go of the room before the game frees it.
    /// </summary>
    public void Forget()
    {
        clock.Restart();
        target = null;
        layer.QueueRedraw();
    }

    public void Remove()
    {
        layer.QueueFree();
    }

    /// <summary>
    ///     Whether a click on this room would move the player, and nobody needs them elsewhere. A second
    ///     vote for a room would ping it, so a vote also ends this. With a controller, the game ignores a
    ///     press on a room that is off the screen.
    /// </summary>
    private bool CanClick(NMapPoint point)
    {
        return roomIsDone
            && screen.IsTravelEnabled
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

    private void Draw()
    {
        if (target is null)
            return;

        float radius = act.WidthOf(target) * (target is NNormalMapPoint ? 0.72f : 0.55f);
        const float TOP = -Mathf.Pi / 2;
        layer.DrawArc(act.CentreOf(target), radius, 0, Mathf.Tau, 60, Style.Cream, 13, true);
        layer.DrawArc(act.CentreOf(target), radius, TOP, TOP + (Mathf.Tau * clock.Share), 60, Style.Ink, 7, true);
    }
}
