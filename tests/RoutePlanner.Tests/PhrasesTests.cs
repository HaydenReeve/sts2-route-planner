using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

using RoutePlanner.Localization;

using Shouldly;

using Xunit;

namespace RoutePlanner.Tests;

public sealed class PhrasesTests
{
    /// <summary>
    ///     These can be the same as in English: a unit, two numbers with a dash, and a word that many
    ///     languages share.
    /// </summary>
    private static readonly string[] shared = [nameof(Phrases.Seconds), nameof(Phrases.Range), nameof(Phrases.Auto)];

    /// <summary>
    ///     The languages a player can choose in the game, as of v0.115.0. The game also has Arabic, and
    ///     hides it.
    /// </summary>
    public static TheoryData<string> Languages { get; } =
    [
        "deu", "eng", "esp", "fra", "ind", "ita", "jpn", "kor", "pol", "ptb", "rus", "spa", "tha", "tur", "zhs",
        "zht",
    ];

    /// <summary>
    ///     A phrase has a place for the same figures in every language, and in each of its wordings.
    /// </summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryLanguageHasEveryPhrase(string language)
    {
        IReadOnlyDictionary<string, string> english = PhrasesIn("eng");

        foreach ((string name, string phrase) in PhrasesIn(language))
        {
            foreach (string wording in phrase.Split('|'))
            {
                wording.ShouldNotBeNullOrWhiteSpace(name);
                wording.Trim().ShouldBe(wording, name);
                PlacesIn(wording).ShouldBe(PlacesIn(english[name].Split('|')[0]), name);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void OnlyEnglishIsInEnglish(string language)
    {
        IReadOnlyDictionary<string, string> english = PhrasesIn("eng");

        PhrasesIn(language)
            .Where(p => !shared.Contains(p.Key))
            .Count(p => english[p.Key] == p.Value)
            .ShouldBe(language == "eng" ? english.Count - shared.Length : 0);
    }

    /// <summary>
    ///     Such as Arabic, or one that the game adds later.
    /// </summary>
    [Fact]
    public void ALanguageWithoutAFileIsInEnglish()
    {
        Phrases.In("ara").ShouldBe(Phrases.In("eng"));
    }

    [Theory]
    [InlineData(0, "0 routes ahead")]
    [InlineData(1, "1 route ahead")]
    [InlineData(47, "47 routes ahead")]
    public void EnglishHasAWordingForOne(int routes, string text)
    {
        Phrases.Count(Phrases.In("eng").RoutesAhead, routes).ShouldBe(text);
    }

    [Theory]
    [InlineData(1, "Trasy przed tobą: 1")]
    [InlineData(47, "Trasy przed tobą: 47")]
    public void AnotherLanguageCanUseOneWordingForAll(int routes, string text)
    {
        Phrases.Count(Phrases.In("pol").RoutesAhead, routes).ShouldBe(text);
    }

    private static IEnumerable<string> PlacesIn(string wording)
    {
        return Regex.Matches(wording, "{[^}]*}|[{}]").Select(place => place.Value).Order();
    }

    private static IReadOnlyDictionary<string, string> PhrasesIn(string language)
    {
        Phrases phrases = Phrases.In(language);
        return typeof(Phrases)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .ToDictionary(p => p.Name, p => (string)p.GetValue(phrases)!);
    }
}
