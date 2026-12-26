using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Text.Json;

using RoutePlanner.Layout;
using RoutePlanner.Routes;

using Shouldly;

using Xunit;
using Xunit.Abstractions;

namespace RoutePlanner.Tests;

/// <summary>
///     Replays the recorded picks on maps laid out the way the game does it, and measures what the
///     tags cover.
/// </summary>
public sealed class TagPlacerTests(ITestOutputHelper output)
{
    /// <summary>
    ///     The game's own numbers, from <c>NMapScreen.LayOutPoints</c>.
    /// </summary>
    private const float COLUMN = 150, TAG_WIDTH = 118, TAG_HEIGHT = 36;

    [Theory]
    [InlineData("the normal map", 1f, 96f, 1920f)]
    [InlineData("the whole act", 0.39f, 50f, 1920f)]
    [InlineData("the normal map at 16:10", 1f, 96f, 1728f)]
    [InlineData("the whole act at 16:10", 0.39f, 50f, 1728f)]
    [InlineData("the normal map at 4:3", 1f, 96f, 1680f)]
    public void KeepsTagsOffRoomsLitLinesAndTheLegend(string name, float squash, float room, float screen)
    {
        using JsonDocument page = PageTests.OpenRecording();
        // The legend's paper covers the map from here.
        float paper = (screen * 0.8f) + 25;
        int underLegend = 0, tags = 0, onRooms = 0, onLines = 0, onTags = 0, far = 0;
        TimeSpan slowest = TimeSpan.Zero;
        Random jitter = new(7);

        foreach (JsonElement map in page.RootElement.EnumerateArray())
        {
            Planner planner = new(PageTests.Read(map.GetProperty("nodes")));
            Dictionary<Spot, Vector2> places = LayOut(map, squash, screen / 2, jitter);

            foreach (JsonElement step in map.GetProperty("steps").EnumerateArray())
            {
                PageTests.Act(planner, step);
                Stopwatch watch = Stopwatch.StartNew();
                RouteView view = planner.Look();
                TagPlacer placer = TagPlacer.For(screen);

                foreach ((Spot spot, Vector2 place) in places)
                    placer.AvoidRoom(place, room * (view.LitRooms.Contains(spot) ? 0.9f : 0.75f));

                foreach (Step line in planner.Map.Steps)
                    placer.AvoidLine(places[line.From], places[line.To], view.Lit.Contains(line));

                List<Box> placed = [];

                foreach (Lock found in view.Locks)
                    placed.Add(placer.Place(places[found.Step.From], places[found.Step.To], 150, 50));

                int signs = placed.Count;
                List<Step> exits = view.Exits.Keys.ToList();
                placed.AddRange(
                    exits.Select(exit => placer.Place(places[exit.From], places[exit.To], TAG_WIDTH, TAG_HEIGHT))
                );
                slowest = watch.Elapsed > slowest ? watch.Elapsed : slowest;

                for (int i = 0; i < placed.Count; i++)
                {
                    Box tag = placed[i];
                    Step exit = i < signs ? view.Locks[i].Step : exits[i - signs];
                    tags++;
                    underLegend += tag.X + tag.Width > paper ? 1 : 0;
                    far += DistanceToLine(tag, places[exit.From], places[exit.To]) > 60 ? 1 : 0;
                    onRooms += places.Values.Any(place => tag.Shared(Box.Around(place, room * 0.65f, room * 0.65f)) > 0)
                        ? 1
                        : 0;
                    onLines += view.Lit.Any(line => Crosses(tag, places[line.From], places[line.To])) ? 1 : 0;
                    onTags += placed.Take(i).Any(other => tag.Shared(other) > 0) ? 1 : 0;
                }
            }
        }

        output.WriteLine(
            $"{name}: {tags} tags, {onRooms} on a room, {onLines} on a lit line, {onTags} on another tag, {far} over 60 px away, slowest {slowest.TotalMilliseconds:0.0} ms"
        );
        tags.ShouldBeGreaterThan(100);
        underLegend.ShouldBe(0);
        (onRooms / (double)tags).ShouldBeLessThan(0.01);
        (onLines / (double)tags).ShouldBeLessThan(0.02);
        onTags.ShouldBe(0);
        // Crowded turn-offs push a few tags away from their line.
        (far / (double)tags).ShouldBeLessThan(0.05);
    }

    private static Dictionary<Spot, Vector2> LayOut(JsonElement map, float squash, float middle, Random jitter)
    {
        int rows = map.GetProperty("rows").GetInt32();
        float row = ((2325f - (56 * rows)) / (rows - 1)) + 56;
        Dictionary<Spot, Vector2> places = [];

        foreach (JsonElement node in map.GetProperty("nodes").EnumerateArray())
        {
            Spot spot = new(node[0].GetInt32(), node[1].GetInt32());
            float shake = spot.Row > 1 ? 1 : 0;
            Vector2 place = node[2].GetString() switch
            {
                "Ancient" => new Vector2(middle + 24, 1364),
                "Boss" => new Vector2(middle - 13, -1287 - ((spot.Row - rows) * 300)),
                _ => new Vector2(
                    (middle - 472) + (spot.Col * COLUMN) + (shake * jitter.Next(-21, 22)),
                    (1252 - (spot.Row * row)) + (shake * jitter.Next(-25, 26))
                ),
            };
            places[spot] = place with { Y = place.Y * squash };
        }

        return places;
    }

    private static float DistanceToLine(Box tag, Vector2 from, Vector2 to)
    {
        return Enumerable
            .Range(0, 101)
            .Select(at => Vector2.Lerp(from, to, at / 100f))
            .Min(at => Vector2.Distance(
                    at,
                    new Vector2(Math.Clamp(at.X, tag.X, tag.X + tag.Width), Math.Clamp(at.Y, tag.Y, tag.Y + tag.Height))
                )
            );
    }

    private static bool Crosses(Box tag, Vector2 from, Vector2 to)
    {
        return Enumerable
            .Range(0, 101)
            .Select(at => Vector2.Lerp(from, to, at / 100f))
            .Any(at => at.X > tag.X && at.X < tag.X + tag.Width && at.Y > tag.Y && at.Y < tag.Y + tag.Height);
    }
}
