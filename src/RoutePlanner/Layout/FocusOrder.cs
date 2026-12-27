using System;
using System.Collections.Generic;
using System.Linq;

namespace RoutePlanner.Layout;

/// <summary>
///     Something in the legend that a controller can stand on.
/// </summary>
/// <param name="X">How far to the right its middle is.</param>
/// <param name="IsOpen">Whether pressing it would do anything.</param>
public readonly record struct Stop(float X, bool IsOpen)
{
    /// <summary>
    ///     The name at the start of a row. It is far to the left, so going up or down from a name reaches
    ///     a button only in a row without a name.
    /// </summary>
    public static Stop Name => new(-10_000, true);
}

/// <summary>
///     Where each direction leads in the legend. It passes over the stops that aren't open, and over a
///     row where none is.
/// </summary>
public sealed class FocusOrder(IReadOnlyList<IReadOnlyList<Stop>> rows)
{
    /// <summary>
    ///     The nearest stop in the row above. The top row leads to the bottom one.
    /// </summary>
    public (int Row, int Stop) Up(int row, int stop)
    {
        return Nearest(row, stop, -1);
    }

    /// <summary>
    ///     The nearest stop in the row below. The bottom row leads to the top one.
    /// </summary>
    public (int Row, int Stop) Down(int row, int stop)
    {
        return Nearest(row, stop, 1);
    }

    /// <summary>
    ///     The stop before this one, or nothing at the start of the row, where the map begins.
    /// </summary>
    public int? Left(int row, int stop)
    {
        return Along(row, stop, -1);
    }

    /// <summary>
    ///     The stop after this one, or this one at the end of the row.
    /// </summary>
    public int Right(int row, int stop)
    {
        return Along(row, stop, 1) ?? stop;
    }

    private (int Row, int Stop) Nearest(int row, int stop, int way)
    {
        int to = Enumerable
            .Range(1, rows.Count)
            .Select(away => (row + rows.Count + (way * away)) % rows.Count)
            .First(at => rows[at].Any(its => its.IsOpen));
        IEnumerable<int> open = Enumerable.Range(0, rows[to].Count).Where(at => rows[to][at].IsOpen);
        return (to, open.MinBy(at => Math.Abs(rows[to][at].X - rows[row][stop].X)));
    }

    private int? Along(int row, int stop, int way)
    {
        for (int at = stop + way; at >= 0 && at < rows[row].Count; at += way)
        {
            if (rows[row][at].IsOpen)
                return at;
        }

        return null;
    }
}
