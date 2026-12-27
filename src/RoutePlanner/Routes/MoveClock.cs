using System;

namespace RoutePlanner.Routes;

/// <summary>
///     Counts down to a move the player doesn't have to click. It moves or stops once in each place.
///     The place then stays with the player until their plan changes.
/// </summary>
public sealed class MoveClock
{
    /// <summary>
    ///     The wait when the plan is ready: the player arrived with it, or has had it drawn.
    /// </summary>
    private const double READY = 0.5;

    /// <summary>
    ///     The wait after the player changes something, because another change often follows.
    /// </summary>
    private const double PLANNING = 2;

    /// <summary>
    ///     A slow frame counts as this much at most, so the player always sees the countdown.
    /// </summary>
    private const double LONGEST_FRAME = 0.1;

    private object? last;
    private double seconds = READY;
    private object? settled;
    private double waited;

    public bool IsWaiting => waited > 0;

    /// <summary>
    ///     How much of the wait is over, from 0 to 1.
    /// </summary>
    public float Share => (float)(waited / seconds);

    /// <summary>
    ///     Says when it is time to move. The wait starts over whenever the player couldn't move.
    /// </summary>
    /// <param name="delta">The seconds since the last frame.</param>
    /// <param name="place">Where the player stands.</param>
    /// <param name="ready">
    ///     Whether a click would move the player now.
    /// </param>
    public bool Tick(double delta, object place, bool ready)
    {
        if (!place.Equals(last))
            (last, seconds) = (place, READY);

        if (!ready || place.Equals(settled))
        {
            waited = 0;
            return false;
        }

        waited += Math.Min(delta, LONGEST_FRAME);

        if (waited < seconds)
            return false;

        Settle(place);
        return true;
    }

    /// <summary>
    ///     Starts the wait over, and gives the player time for more.
    /// </summary>
    public void Restart()
    {
        (waited, seconds) = (0, PLANNING);
    }

    /// <summary>
    ///     Takes a place back from the player, because their plan has changed since they stopped the wait.
    /// </summary>
    /// <param name="drawn">
    ///     Whether the player had the plan drawn, which makes it ready.
    /// </param>
    public void Resume(bool drawn)
    {
        (settled, waited, seconds) = (null, 0, drawn ? READY : PLANNING);
    }

    /// <summary>
    ///     Leaves this place to the player, also when the wait is still to come.
    /// </summary>
    public void Settle(object place)
    {
        (settled, waited) = (place, 0);
    }
}
