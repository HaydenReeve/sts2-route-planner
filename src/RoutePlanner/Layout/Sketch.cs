using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using RoutePlanner.Routes;

namespace RoutePlanner.Layout;

/// <summary>
///     One stroke of the plan. A line between two shapes counts as drawn however it bends.
/// </summary>
/// <param name="Points">The places the pen goes through.</param>
/// <param name="From">Where a line starts, if this is one.</param>
/// <param name="To">Where a line ends, if this is one.</param>
public sealed record Mark(IReadOnlyList<Vector2> Points, IShape? From = null, IShape? To = null)
{
    /// <summary>
    ///     Whether this stroke on the map is this mark.
    /// </summary>
    public bool Is(Stroke stroke)
    {
        return From is not null && To is not null ? stroke.Joins(From, To) : stroke.Follows(Points);
    }
}

/// <summary>
///     The strokes from one shared room to the next, with the circle round the second.
/// </summary>
/// <param name="Step">
///     The rooms it starts and ends at. The map doesn't draw a line between them when that part is
///     open.
/// </param>
/// <param name="Marks">The strokes, in drawing order.</param>
public sealed record Piece(Step Step, IReadOnlyList<Mark> Marks)
{
    /// <summary>
    ///     The last row from which the player still has some of this ahead.
    /// </summary>
    public int Row => Step.To.Row - 1;
}

/// <summary>Turns a plan into pen strokes.</summary>
/// <param name="plan">What to draw.</param>
/// <param name="ringOf">The space round a room.</param>
/// <param name="rooms">Every room of the map.</param>
public sealed class Sketch(Plan plan, Func<Spot, Ring> ringOf, IReadOnlyCollection<Spot> rooms)
{
    /// <summary>
    ///     The strokes for each shared room after the first. A line runs from room to room, and a loop
    ///     replaces the rooms in an open part.
    /// </summary>
    public IReadOnlyList<Piece> Pieces()
    {
        return Enumerable.Range(1, plan.Rooms.Count - 1).Select(PieceTo).ToList();
    }

    private Piece PieceTo(int next)
    {
        Step step = new(plan.Rooms[next - 1], plan.Rooms[next]);
        int seed = (Seed(step.From) * 64) + Seed(step.To);
        (Ring from, Ring to) = (ringOf(step.From), ringOf(step.To));
        List<Mark> marks = [];

        foreach (Arm arm in Loops(plan.Open[next - 1]))
        {
            (Vector2 start, Vector2 end) = (Middle(arm.Rows[0]), Middle(arm.Rows[^1]));
            Loop loop = LoopRound(arm);
            seed++;
            // The next row bends the line, as it would without the loop.
            Vector2 second = Middle(arm.Rows[Math.Min(1, arm.Rows.Count - 1)]);
            Vector2 previous = Middle(arm.Rows[Math.Max(arm.Rows.Count - 2, 0)]);
            marks.AddRange(Line(Before(next - 1), from, loop with { Middle = start }, second, seed));
            marks.AddRange(Scribble.Round(loop, seed).Select(stroke => new Mark(stroke)));
            marks.AddRange(Line(previous, loop with { Middle = end }, to, After(next), seed));
        }

        if (marks.Count == 0)
            marks.AddRange(Line(Before(next - 1), from, to, After(next), seed));

        marks.AddRange(Scribble.Circle(to, Seed(step.To)).Select(stroke => new Mark(stroke)));
        return new Piece(step, marks);
    }

    /// <summary>
    ///     One loop goes round the whole open part. Where that would enclose a room outside every route
    ///     that fits, each arm has a loop of its own.
    /// </summary>
    private IReadOnlyList<Arm> Loops(IReadOnlyList<Arm> arms)
    {
        if (arms.Count < 2)
            return arms;

        Arm all = Arm.Of(arms.SelectMany(arm => arm.Rows).SelectMany(row => row));
        Loop loop = LoopRound(all);
        return Others(all).Any(loop.Holds) ? arms : [all];
    }

    private Loop LoopRound(Arm arm)
    {
        return Loop.Round(
            arm.Rows.Select(IReadOnlyList<Vector2> (row) => row.Select(Place).ToList()).ToList(),
            Others(arm)
        );
    }

    /// <summary>
    ///     The other rooms that a loop round this arm could reach.
    /// </summary>
    private List<Vector2> Others(Arm arm)
    {
        (int first, int last) = (arm.Rows[0][0].Row, arm.Rows[^1][0].Row);
        return rooms
            .Where(room => room.Row >= first - 1 && room.Row <= last + 1)
            .Except(arm.Rows.SelectMany(row => row))
            .Select(Place)
            .ToList();
    }

    /// <summary>
    ///     The place that the way to a shared room comes from.
    /// </summary>
    private Vector2 Before(int room)
    {
        return room == 0 ? Place(plan.Rooms[0]) :
            plan.Open[room - 1].Count == 0 ? Place(plan.Rooms[room - 1]) :
            Middle(plan.Open[room - 1].SelectMany(arm => arm.Rows[^1]));
    }

    /// <summary>
    ///     The place that the way from a shared room leads to.
    /// </summary>
    private Vector2 After(int room)
    {
        return room == plan.Rooms.Count - 1 ? Place(plan.Rooms[room]) :
            plan.Open[room].Count == 0 ? Place(plan.Rooms[room + 1]) :
            Middle(plan.Open[room].SelectMany(arm => arm.Rows[0]));
    }

    private Vector2 Place(Spot room)
    {
        return ringOf(room).Middle;
    }

    private Vector2 Middle(IEnumerable<Spot> row)
    {
        List<Vector2> places = row.Select(Place).ToList();
        return places.Aggregate(Vector2.Add) / places.Count;
    }

    private static IEnumerable<Mark> Line(Vector2 before, IShape from, IShape to, Vector2 after, int seed)
    {
        IReadOnlyList<Vector2> points = Scribble.Line(before, from, to, after, seed);
        return points.Count > 0 ? [new Mark(points, from, to)] : [];
    }

    /// <summary>
    ///     The same room always gives the same number. That keeps the shape of its circle.
    /// </summary>
    private static int Seed(Spot room)
    {
        return (room.Row * 8) + room.Col;
    }
}
