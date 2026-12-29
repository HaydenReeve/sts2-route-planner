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
/// <param name="inParty">Whether the run is multiplayer.</param>
/// <param name="own">
///     The local player's live and erased strokes, oldest first.
/// </param>
/// <param name="others">Other players' live drawing segments.</param>
public sealed class Sketch
(
    Plan plan,
    Func<Spot, Ring> ringOf,
    IReadOnlyCollection<Spot> rooms,
    bool inParty = false,
    IReadOnlyList<Stroke>? own = null,
    IReadOnlyList<Stroke>? others = null
)
{
    private const float ROOM_CLEARANCE = 45f;
    private const float CIRCLE_CLEAR_SCORE = 0.08f;
    private const float LOOP_CLEAR_SCORE = 0.12f;
    private const float LOOP_TIER_SCORE = 0.22f;
    private const float LINE_CLEAR_SCORE = 0.14f;
    private const float LINE_TIER_SCORE = 0.18f;

    private static readonly (int Variant, float Offset)[][] loopTiers = [[(1, 10f), (2, -10f)], [(3, -18f), (4, 18f)]];

    private static readonly (int Variant, float Offset)[][] lineTiers =
    [
        [(1, 9f), (2, -9f)], [(3, 18f), (4, -18f)], [(5, 27f), (6, -27f)],
    ];

    private readonly IReadOnlyList<Stroke> local = own ?? [];
    private readonly IReadOnlyList<Stroke> remote = others ?? [];

    /// <summary>
    ///     The strokes for each shared room after the first. A line runs from room to room, and a loop
    ///     replaces the rooms in an open part.
    /// </summary>
    public IReadOnlyList<Piece> Pieces()
    {
        (Dictionary<Spot, Ring> chosenRings, Dictionary<Spot, IReadOnlyList<IReadOnlyList<Vector2>>> chosenCircles)
            = ResolveRooms();
        return Enumerable
            .Range(1, plan.Rooms.Count - 1)
            .Select(next => PieceTo(next, chosenRings, chosenCircles))
            .ToList();
    }

    private ( Dictionary<Spot, Ring> Rings, Dictionary<Spot, IReadOnlyList<IReadOnlyList<Vector2>>> Circles )
        ResolveRooms()
    {
        Dictionary<Spot, Ring> rings = [];
        Dictionary<Spot, IReadOnlyList<IReadOnlyList<Vector2>>> circles = [];

        for (int i = 0; i < plan.Rooms.Count; i++)
        {
            Spot room = plan.Rooms[i];
            int seed = Seed(room);
            Ring baseRing = ringOf(room);
            bool allowDodge = i > 0;

            if (!inParty || (local.Count == 0 && remote.Count == 0))
            {
                rings[room] = baseRing;
                circles[room] = Scribble.Circle(baseRing, seed, inParty);
                continue;
            }

            List<(Ring Ring, IReadOnlyList<IReadOnlyList<Vector2>> Strokes)> candidates = Enumerable
                .Range(0, 7)
                .Select(variant =>
                    {
                        Ring varied = Scribble.Vary(baseRing, seed, variant);
                        return (varied, Scribble.Circle(varied, seed, true, variant));
                    }
                )
                .ToList();

            (Ring Ring, IReadOnlyList<IReadOnlyList<Vector2>> Strokes) chosen = candidates[0];
            int latched = LatchedIndex(candidates.Select(candidate => candidate.Strokes).ToList());

            if (latched >= 0)
                chosen = candidates[latched];
            else if (allowDodge && remote.Count > 0 && Stroke.Overlap(chosen.Strokes, remote) > CIRCLE_CLEAR_SCORE)
                chosen = candidates.Skip(1).MinBy(candidate => Stroke.Overlap(candidate.Strokes, remote));

            rings[room] = chosen.Ring;
            circles[room] = chosen.Strokes;
        }

        return (rings, circles);
    }

    private Piece PieceTo(
        int next,
        IReadOnlyDictionary<Spot, Ring> chosenRings,
        IReadOnlyDictionary<Spot, IReadOnlyList<IReadOnlyList<Vector2>>> chosenCircles
    )
    {
        Step step = new(plan.Rooms[next - 1], plan.Rooms[next]);
        int seed = (Seed(step.From) * 64) + Seed(step.To);
        (Ring from, Ring to) = (chosenRings[step.From], chosenRings[step.To]);
        Vector2 before = Before(next - 1, chosenRings);
        Vector2 after = After(next, chosenRings);
        List<Mark> marks = [];

        foreach (Arm arm in Loops(plan.Open[next - 1]))
        {
            seed++;
            marks.AddRange(PickLoop(arm, before, from, to, after, seed));
        }

        if (marks.Count == 0)
            marks.AddRange(Line(before, from, to, after, seed));

        marks.AddRange(chosenCircles[step.To].Select(stroke => new Mark(stroke)));
        return new Piece(step, marks);
    }

    private IEnumerable<Mark> PickLoop(Arm arm, Vector2 before, Ring from, Ring to, Vector2 after, int seed)
    {
        (Vector2 start, Vector2 end) = (Middle(arm.Rows[0]), Middle(arm.Rows[^1]));
        // The next row bends the line, as it would without the loop.
        Vector2 second = Middle(arm.Rows[Math.Min(1, arm.Rows.Count - 1)]);
        Vector2 previous = Middle(arm.Rows[Math.Max(arm.Rows.Count - 2, 0)]);
        List<Vector2> inside = arm.Rows.SelectMany(row => row).Select(Place).ToList();
        List<Vector2> outside = Others(arm);
        List<Vector2> allRooms = [.. inside, .. outside];
        Loop baseLoop = LoopRound(arm);
        bool tryOffsets = inParty && (local.Count > 0 || remote.Count > 0);
        LoopChoice baseChoice = BuildLoop(baseLoop, seed)!;
        List<LoopChoice> choices = [baseChoice];
        List<LoopChoice[]> tiers = [];

        if (tryOffsets)
        {
            foreach ((int Variant, float Offset)[] tier in loopTiers)
            {
                List<LoopChoice> valid = [];

                foreach ((int variant, float offset) in tier)
                {
                    if (BuildLoop(baseLoop.Offset(offset, inside, outside), seed + (variant * 71), true) is
                        { } choice)
                    {
                        choices.Add(choice);
                        valid.Add(choice);
                    }
                }

                if (valid.Count > 0)
                    tiers.Add([.. valid]);
            }
        }

        int latched = LatchedIndex(choices.Select(choice => choice.Strokes).ToList());
        LoopChoice chosen = latched >= 0 ? choices[latched] :
            inParty && remote.Count > 0 ? PickByTier(
                baseChoice,
                tiers,
                choice => Stroke.Overlap(choice.Strokes, remote),
                LOOP_CLEAR_SCORE,
                LOOP_TIER_SCORE
            ) : baseChoice;

        List<Mark> marks = [];

        if (chosen.Enter.Count > 0)
            marks.Add(new Mark(chosen.Enter, from, chosen.EnterShape));

        marks.AddRange(chosen.Strokes.Select(stroke => new Mark(stroke)));

        if (chosen.Exit.Count > 0)
            marks.Add(new Mark(chosen.Exit, chosen.ExitShape, to));

        return marks;

        LoopChoice? BuildLoop(Loop loop, int candidateSeed, bool validate = false)
        {
            IReadOnlyList<IReadOnlyList<Vector2>> strokes = Scribble.Round(loop, candidateSeed);

            if (validate)
            {
                if (inside.Any(room => !loop.Holds(room)) || outside.Any(loop.Holds))
                    return null;

                if (strokes
                    .SelectMany(stroke => stroke)
                    .Any(place => allRooms.Any(room => Vector2.Distance(place, room) < ROOM_CLEARANCE)))
                    return null;
            }

            IShape enterShape = loop with { Middle = start };
            IShape exitShape = loop with { Middle = end };
            IReadOnlyList<Vector2> enter = PickLine(before, from, enterShape, second, candidateSeed);
            IReadOnlyList<Vector2> exit = PickLine(previous, exitShape, to, after, candidateSeed);
            return validate && (enter.Count == 0 || exit.Count == 0)
                ? null
                : new LoopChoice(enterShape, exitShape, strokes, enter, exit);
        }
    }

    private int LatchedIndex(IReadOnlyList<IReadOnlyList<IReadOnlyList<Vector2>>> candidates)
    {
        if (local.Count == 0)
            return -1;

        int best = -1;
        int most = 0;

        for (int i = 0; i < candidates.Count; i++)
        {
            int hits = candidates[i].Count(stroke => Stroke.Holds(local, onMap => onMap.Follows(stroke)));

            if (hits > most)
            {
                most = hits;
                best = i;
            }
        }

        return best;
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
    private Vector2 Before(int room, IReadOnlyDictionary<Spot, Ring> chosenRings)
    {
        return room == 0 ? chosenRings[plan.Rooms[0]].Middle :
            plan.Open[room - 1].Count == 0 ? chosenRings[plan.Rooms[room - 1]].Middle :
            Middle(plan.Open[room - 1].SelectMany(arm => arm.Rows[^1]));
    }

    /// <summary>
    ///     The place that the way from a shared room leads to.
    /// </summary>
    private Vector2 After(int room, IReadOnlyDictionary<Spot, Ring> chosenRings)
    {
        return room == plan.Rooms.Count - 1 ? chosenRings[plan.Rooms[room]].Middle :
            plan.Open[room].Count == 0 ? chosenRings[plan.Rooms[room + 1]].Middle :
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

    private IEnumerable<Mark> Line(Vector2 before, IShape from, IShape to, Vector2 after, int seed)
    {
        IReadOnlyList<Vector2> points = PickLine(before, from, to, after, seed);
        return points.Count > 0 ? [new Mark(points, from, to)] : [];
    }

    private IReadOnlyList<Vector2> PickLine(Vector2 before, IShape from, IShape to, Vector2 after, int seed)
    {
        IReadOnlyList<Vector2> baseLine = Scribble.Line(before, from, to, after, seed);

        if (!inParty || remote.Count == 0 || baseLine.Count == 0)
            return baseLine;

        if (local.Count > 0 && Stroke.Holds(local, stroke => stroke.Joins(from, to)))
            return baseLine;

        IEnumerable<IReadOnlyList<Vector2>[]> tiers = lineTiers
            .Select(tier => tier
                .Select(lane => Scribble.Line(before, from, to, after, seed, lane.Offset, lane.Variant))
                .Where(line => line.Count > 0)
                .ToArray()
            )
            .Where(tier => tier.Length > 0);
        return PickByTier(baseLine, tiers, LineOverlap, LINE_CLEAR_SCORE, LINE_TIER_SCORE);
    }

    private static T PickByTier<T>(
        T baseChoice,
        IEnumerable<T[]> tiers,
        Func<T, float> scoreOf,
        float clearScore,
        float tierScore
    )
    {
        float overallScore = scoreOf(baseChoice);

        if (overallScore <= clearScore)
            return baseChoice;

        T overall = baseChoice;

        foreach (T[] tier in tiers)
        {
            T tierBest = tier[0];
            float tierBestScore = scoreOf(tierBest);

            foreach (T candidate in tier.Skip(1))
            {
                float score = scoreOf(candidate);

                if (score < tierBestScore)
                {
                    tierBestScore = score;
                    tierBest = candidate;
                }
            }

            if (tierBestScore <= tierScore)
                return tierBest;

            if (tierBestScore < overallScore)
            {
                overallScore = tierBestScore;
                overall = tierBest;
            }
        }

        return overall;
    }

    private float LineOverlap(IReadOnlyList<Vector2> line)
    {
        // Exclude endpoints so uncontested edges diverging from a shared room stay centred.
        IReadOnlyList<Vector2> inner = line.Count > 2 ? line.Skip(1).SkipLast(1).ToList() : line;
        return Stroke.Overlap([inner], remote);
    }

    /// <summary>
    ///     The same room always gives the same number. That keeps the shape of its circle.
    /// </summary>
    private static int Seed(Spot room)
    {
        return (room.Row * 8) + room.Col;
    }

    private sealed record LoopChoice
    (
        IShape EnterShape,
        IShape ExitShape,
        IReadOnlyList<IReadOnlyList<Vector2>> Strokes,
        IReadOnlyList<Vector2> Enter,
        IReadOnlyList<Vector2> Exit
    );
}
