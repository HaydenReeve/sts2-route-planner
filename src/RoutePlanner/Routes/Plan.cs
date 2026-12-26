using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace RoutePlanner.Routes;

/// <summary>
///     Open rooms that lines of the lit routes join to each other, row by row from the bottom.
/// </summary>
public sealed record Arm(IReadOnlyList<IReadOnlyList<Spot>> Rows)
{
    /// <summary>Puts rooms in rows.</summary>
    public static Arm Of(IEnumerable<Spot> rooms)
    {
        return new Arm(
            rooms
                .GroupBy(room => room.Row)
                .OrderBy(row => row.Key)
                .Select(IReadOnlyList<Spot> (row) => row.OrderBy(room => room.Col).ToList())
                .ToList()
        );
    }
}

/// <summary>
///     What the pen can draw of the routes that fit: the rooms they all share, and the open parts
///     between them.
/// </summary>
public sealed class Plan
{
    /// <summary>
    ///     With more rooms where the routes split, the drawing says too little about where to go.
    /// </summary>
    public const int MOST_SPLITS = 2;

    /// <summary>
    ///     The rooms on every route, the player's own first.
    /// </summary>
    public IReadOnlyList<Spot> Rooms { get; }

    /// <summary>
    ///     The open rooms after each shared room but the last. A shared room that leads straight to the
    ///     next has none.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<Arm>> Open { get; }

    private Plan(IReadOnlyList<Spot> rooms, IReadOnlyList<IReadOnlyList<Arm>> open)
    {
        (Rooms, Open) = (rooms, open);
    }

    /// <summary>
    ///     Reads the plan out of the routes that fit, or gives nothing when they split too often.
    /// </summary>
    internal static Plan? Of(IReadOnlyList<Route> routes, IReadOnlySet<Step> steps)
    {
        if (steps.GroupBy(step => step.From).Count(ways => ways.Count() > 1) > MOST_SPLITS)
            return null;

        ImmutableHashSet<Spot> shared = routes
            .Skip(1)
            .Aggregate(routes[0].Rooms.ToImmutableHashSet(), (rooms, route) => rooms.Intersect(route.Rooms));
        List<Spot> decided = routes[0].Rooms.Where(shared.Contains).ToList();

        if (routes.Any(route => route.Rooms[^1] != decided[^1]))
            return null;

        List<List<Spot>> arms = Join(steps.Where(step => !shared.Contains(step.From) && !shared.Contains(step.To)));
        IEnumerable<Spot> joined = arms.SelectMany(arm => arm);
        // A room between two shared ones is an arm of its own.
        arms.AddRange(
            steps
                .Select(step => step.To)
                .Distinct()
                .Where(room => !shared.Contains(room))
                .Except(joined)
                .Select(room => new List<Spot> { room })
                .ToList()
        );
        return new Plan(decided, decided.Zip(decided.Skip(1), Between).ToList());

        IReadOnlyList<Arm> Between(Spot from, Spot to)
        {
            return arms
                .Where(arm => arm[0].Row > from.Row && arm[0].Row < to.Row)
                .OrderBy(arm => arm.Min(room => room.Col))
                .Select(Arm.Of)
                .ToList();
        }
    }

    /// <summary>
    ///     Puts the rooms that these steps join into the same group.
    /// </summary>
    private static List<List<Spot>> Join(IEnumerable<Step> steps)
    {
        List<List<Spot>> groups = [];

        foreach (Step step in steps)
        {
            List<List<Spot>> met = groups.Where(group => group.Contains(step.From) || group.Contains(step.To)).ToList();
            _ = groups.RemoveAll(met.Contains);
            groups.Add(met.SelectMany(group => group).Append(step.From).Append(step.To).Distinct().ToList());
        }

        return groups;
    }
}
