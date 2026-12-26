using System;

namespace RoutePlanner.Routes;

/// <summary>
///     Counts down to a move the player doesn't have to click. It moves or stops once in each place,
///     and then leaves that place to the player.
/// </summary>
public sealed class MoveClock
{
    private const double SECONDS = 2;

    /// <summary>
    ///     A slow frame counts as this much at most, so the player always sees the countdown.
    /// </summary>
    private const double LONGEST_FRAME = 0.1;

    private object? settled;
    private double waited;

    public bool IsWaiting => waited > 0;

    /// <summary>
    ///     How much of the wait is over, from 0 to 1.
    /// </summary>
    public float Share => (float)(waited / SECONDS);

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
        if (!ready || place.Equals(settled))
        {
            waited = 0;
            return false;
        }

        waited += Math.Min(delta, LONGEST_FRAME);

        if (waited < SECONDS)
            return false;

        Settle(place);
        return true;
    }

    /// <summary>Starts the wait over.</summary>
    public void Restart()
    {
        waited = 0;
    }

    /// <summary>
    ///     Stays in this place, when the wait is on.
    /// </summary>
    public void Stop(object place)
    {
        if (IsWaiting)
            Settle(place);
    }

    private void Settle(object place)
    {
        (settled, waited) = (place, 0);
    }
}
