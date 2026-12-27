using System.Collections.Generic;
using System.Linq;

using RoutePlanner.Layout;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

/// <summary>
///     The legend as a controller meets it: two rows with numbers, a row with only a name, and two
///     rows of buttons.
/// </summary>
public sealed class FocusOrderTests
{
    private const int REST = 0, ELITE = 1, TREASURE = 2, BUTTONS = 3, LAST = 4;

    private readonly List<List<Stop>> rows =
    [
        [Stop.Name, Open(16), Open(51), Open(86)], [Stop.Name, Open(16), Open(51), Open(86), Open(121)],
        [Stop.Name], [Open(56), Open(155), Open(234)], [Open(76), Open(215)],
    ];

    private FocusOrder Order => new(rows);

    [Fact]
    public void GoesThroughEveryNameAndBackToTheTop()
    {
        List<(int, int)> seen = [(REST, 0)];

        for (int i = 0; i < rows.Count; i++)
            seen.Add(Order.Down(seen[^1].Item1, seen[^1].Item2));

        seen.ShouldBe([(REST, 0), (ELITE, 0), (TREASURE, 0), (BUTTONS, 0), (LAST, 0), (REST, 3)]);
    }

    [Fact]
    public void GoesUpFromTheFirstRowToTheLastButtons()
    {
        Order.Up(REST, 0).ShouldBe((LAST, 0));
        Order.Up(REST, 3).ShouldBe((LAST, 0));
        Order.Up(LAST, 1).ShouldBe((BUTTONS, 2));
    }

    [Fact]
    public void KeepsToTheSameColumnBetweenNumbers()
    {
        Order.Down(REST, 2).ShouldBe((ELITE, 2));
        Order.Up(ELITE, 3).ShouldBe((REST, 3));
        Order.Up(ELITE, 4).ShouldBe((REST, 3));
    }

    [Fact]
    public void PassesOverWhatCannotBePressed()
    {
        Close(ELITE, 2);
        Close(ELITE, 3);
        Close(LAST, 0);

        Order.Down(REST, 2).ShouldBe((ELITE, 1));
        Order.Right(ELITE, 1).ShouldBe(4);
        Order.Left(ELITE, 4).ShouldBe(1);
        Order.Up(REST, 0).ShouldBe((LAST, 1));
    }

    /// <summary>
    ///     The last row has only the button that draws the route, which is closed until there is one.
    /// </summary>
    [Fact]
    public void PassesOverARowWithNothingToPress()
    {
        Close(LAST, 0);
        Close(LAST, 1);

        Order.Up(REST, 0).ShouldBe((BUTTONS, 0));
        Order.Down(BUTTONS, 2).ShouldBe((REST, 3));
        Order.Up(LAST, 0).ShouldBe((BUTTONS, 0));
        Order.Down(LAST, 0).ShouldBe((REST, 3));
    }

    [Fact]
    public void LeadsToTheMapOnlyFromTheStartOfARow()
    {
        Order.Left(REST, 1).ShouldBe(0);
        Order.Left(REST, 0).ShouldBeNull();
        Order.Left(BUTTONS, 0).ShouldBeNull();

        Close(BUTTONS, 0);
        Order.Left(BUTTONS, 1).ShouldBeNull();
    }

    [Fact]
    public void StaysAtTheEndOfARow()
    {
        Order.Right(REST, 3).ShouldBe(3);
        Order.Right(TREASURE, 0).ShouldBe(0);
    }

    /// <summary>
    ///     Undo closes under the focus once there is nothing left to undo.
    /// </summary>
    [Fact]
    public void LeadsAwayFromAStopThatJustClosed()
    {
        Close(BUTTONS, 1);

        Order.Left(BUTTONS, 1).ShouldBe(0);
        Order.Right(BUTTONS, 1).ShouldBe(2);
        Order.Down(BUTTONS, 1).ShouldBe((LAST, 1));
    }

    [Fact]
    public void ReachesEveryOpenStop()
    {
        Close(REST, 1);
        Close(ELITE, 4);
        HashSet<(int Row, int Stop)> seen = [(REST, 0)];
        Queue<(int Row, int Stop)> left = new(seen);

        while (left.TryDequeue(out (int Row, int Stop) at))
        {
            List<(int Row, int Stop)> next =
            [
                Order.Up(at.Row, at.Stop), Order.Down(at.Row, at.Stop), (at.Row, Order.Right(at.Row, at.Stop)),
            ];

            if (Order.Left(at.Row, at.Stop) is
                { } before)
                next.Add((at.Row, before));

            foreach ((int Row, int Stop) place in next.Where(seen.Add))
                left.Enqueue(place);
        }

        seen.Count.ShouldBe(rows.SelectMany(row => row).Count(stop => stop.IsOpen));
    }

    private static Stop Open(float x)
    {
        return new Stop(x, true);
    }

    private void Close(int row, int stop)
    {
        rows[row][stop] = rows[row][stop] with { IsOpen = false };
    }
}
