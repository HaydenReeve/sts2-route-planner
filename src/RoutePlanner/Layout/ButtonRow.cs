using System.Collections.Generic;
using System.Linq;

namespace RoutePlanner.Layout;

/// <summary>
///     Shares the width of a row between its buttons.
/// </summary>
public static class ButtonRow
{
    /// <summary>
    ///     Returns the usual widths while every text fits in them. Otherwise each button gets what its
    ///     text needs, and an equal share of what is left.
    /// </summary>
    /// <param name="usual">The width of each button in English.</param>
    /// <param name="needed">The width that each text needs.</param>
    /// <param name="room">
    ///     The width of the whole row, without the gaps.
    /// </param>
    public static IReadOnlyList<float> Widths(IReadOnlyList<float> usual, IReadOnlyList<float> needed, float room)
    {
        if (needed.Zip(usual).All(pair => pair.First <= pair.Second))
            return usual;

        float spare = (room - needed.Sum()) / needed.Count;
        return needed.Select(width => width + spare).ToList();
    }
}
