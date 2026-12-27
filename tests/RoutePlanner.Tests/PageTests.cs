using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

using RoutePlanner.Routes;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

/// <summary>
///     Plays recorded picks on real act maps, and expects the recorded answers. They come from a
///     prototype that counts routes with its own code. <c>page.json</c> contains three maps, and
///     <c>ROUTE_PLANNER_PAGE</c> names another recording to use in its place.
/// </summary>
public sealed class PageTests
{
    private static readonly string recording = Environment.GetEnvironmentVariable("ROUTE_PLANNER_PAGE")
        ?? Path.Combine(AppContext.BaseDirectory, "page.json");

    [Fact]
    public void AnswersEveryPickAsRecorded()
    {
        using JsonDocument page = OpenRecording();
        int checkedSteps = 0;

        foreach (JsonElement map in page.RootElement.EnumerateArray())
        {
            Planner planner = new(Read(map.GetProperty("nodes")));

            foreach (JsonElement step in map.GetProperty("steps").EnumerateArray())
            {
                Act(planner, step);

                if (!step.TryGetProperty("all", out JsonElement all))
                    continue;

                RouteView view = planner.Look();
                string at = $"map {checkedSteps} {step}";
                planner.Map.Routes.Count.ShouldBe(all.GetInt32(), at);
                view.Fitting.Count.ShouldBe(step.GetProperty("fit").GetInt32(), at);
                Join(planner.Picks.Asks.Select(ask => $"{ask.Kind}{ask.Count}")).ShouldBe(Text(step, "nums"), at);

                foreach (RoomKind kind in Enum.GetValues<RoomKind>())
                    string.Join(' ', view.Open(kind).Order()).ShouldBe(Text(step.GetProperty("free"), $"{kind}"), at);

                Join(view.Lit.Select(Name)).ShouldBe(Text(step, "lit"), at);
                Join(view.Exits.Select(exit => $"{Name(exit.Key)}={Tag(exit.Value)}"))
                    .ShouldBe(Text(step, "exits"), at);

                // The recording warns of elites even when the player asked for them, and the planner doesn't.
                Join(view.Locks.Select(found => $"{Name(found.Step)}>{found.Elites}"))
                    .ShouldBe(planner.Picks.CountOf(RoomKind.Elite) is null ? Text(step, "locks") : "", at);
                checkedSteps++;
            }
        }

        checkedSteps.ShouldBeGreaterThan(100);
    }

    internal static JsonDocument OpenRecording()
    {
        return JsonDocument.Parse(File.ReadAllText(recording));
    }

    internal static void Act(Planner planner, JsonElement step)
    {
        switch (step.GetProperty("act").GetString())
        {
            case "clear":
                planner.Clear();
                break;

            case "number":
                RoomKind kind = Enum.Parse<RoomKind>(Text(step, "kind"));
                planner.Toggle(new Ask(kind, step.GetProperty("count").GetInt32()));
                break;

            case "room":
                planner.Toggle(Place(Text(step, "room")));
                break;

            case "exit":
                string[] ends = Text(step, "step").Split('>');
                Step exit = new(Place(ends[0]), Place(ends[1]));
                planner.Take(exit, planner.Look().Exits[exit]);
                break;
        }
    }

    internal static RoomMap Read(JsonElement nodes)
    {
        Dictionary<Spot, Room> rooms = [];
        Spot start = default;

        foreach (JsonElement node in nodes.EnumerateArray())
        {
            Spot spot = new(node[0].GetInt32(), node[1].GetInt32());
            string type = node[2].GetString()!;
            List<Spot> next
                = node[3].EnumerateArray().Select(to => new Spot(to[0].GetInt32(), to[1].GetInt32())).ToList();

            // The recording ends a route at the first of two bosses.
            if (type == "Boss")
                next = [];

            rooms[spot] = new Room(spot, Enum.TryParse(type, out RoomKind kind) ? kind : null, next);

            if (type == "Ancient")
                start = spot;
        }

        return new RoomMap(rooms, start);
    }

    private static Spot Place(string text)
    {
        string[] parts = text.Split(',');
        return new Spot(int.Parse(parts[0]), int.Parse(parts[1]));
    }

    private static string Name(Step step)
    {
        return $"{step.From.Col},{step.From.Row}>{step.To.Col},{step.To.Row}";
    }

    private static string Tag(Route route)
    {
        return $"{route[RoomKind.RestSite]}/{route[RoomKind.Elite]}/{route[RoomKind.Shop]}";
    }

    private static string Text(JsonElement step, string name)
    {
        return step.GetProperty(name).GetString()!;
    }

    private static string Join(IEnumerable<string> parts)
    {
        return string.Join(' ', parts.Order(StringComparer.Ordinal));
    }
}
