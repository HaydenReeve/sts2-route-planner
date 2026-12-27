using System.Collections.Generic;

namespace RoutePlanner.Layout;

/// <summary>
///     Shares strokes out over the messages that the game sends to the other players. A stroke that
///     fits in one message never splits. A lost message can leave a gap, but it never joins two
///     strokes.
/// </summary>
public static class PenMessages
{
    /// <summary>
    ///     The most that fits in one message. A stroke takes a start, each further place, and an end.
    /// </summary>
    public const int EVENTS = Scribble.POINTS + 1;

    /// <summary>
    ///     The time between two messages, which is about as often as the game sends a hand-drawn line.
    /// </summary>
    public const double SECONDS = 0.045;

    /// <summary>
    ///     Puts the strokes in messages, in the order they come.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<PenStroke>> Pack(IEnumerable<PenStroke> strokes)
    {
        List<List<PenStroke>> messages = [];
        int room = 0;

        foreach (PenStroke stroke in strokes)
        {
            int events = stroke.Points.Count + 1;

            if (messages.Count == 0 || events > room)
            {
                messages.Add([]);
                room = EVENTS;
            }

            messages[^1].Add(stroke);
            room -= events;
        }

        return messages;
    }
}
