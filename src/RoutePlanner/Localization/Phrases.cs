using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;

using MegaCrit.Sts2.Core.Localization;

namespace RoutePlanner.Localization;

/// <summary>
///     The mod's own text in one language. Each language is a JSON file in this folder, named after
///     the game's code for it. A phrase has <c>{0}</c> and <c>{1}</c> where figures or other phrases
///     go. A <c>|</c> parts the wording for one from the wording for any other number.
/// </summary>
public sealed record Phrases
{
    private const string FALLBACK = "eng";

    private static readonly ConcurrentDictionary<string, Phrases> read = new();

    /// <summary>
    ///     The text in the language that the game is in.
    /// </summary>
    public static Phrases Current => In(LocManager.Instance.Language);

    /// <summary>
    ///     The number of routes, before the player picks anything.
    /// </summary>
    public required string RoutesAhead { get; init; }

    /// <summary>
    ///     How many of all the routes fit the picks.
    /// </summary>
    public required string RoutesFit { get; init; }

    /// <summary>
    ///     How many of all the routes would fit what the player points at.
    /// </summary>
    public required string Preview { get; init; }

    /// <summary>Stands where the number of routes would.</summary>
    public required string TooManyRoutes { get; init; }

    /// <summary>
    ///     The button that fits the act on one screen.
    /// </summary>
    public required string WholeAct { get; init; }

    /// <summary>
    ///     The same button once it does, which brings the usual map back.
    /// </summary>
    public required string ScrollMap { get; init; }

    /// <summary>
    ///     The button that takes back the last pick.
    /// </summary>
    public required string Undo { get; init; }

    /// <summary>The button that takes back every pick.</summary>
    public required string Clear { get; init; }

    /// <summary>
    ///     The button that draws the plan with the map pen.
    /// </summary>
    public required string DrawRoute { get; init; }

    /// <summary>
    ///     The same button when other players see the drawing.
    /// </summary>
    public required string DrawForParty { get; init; }

    /// <summary>
    ///     The same button when it only erases an older drawing.
    /// </summary>
    public required string RubOutRoute { get; init; }

    /// <summary>
    ///     The switch for moving on without a click.
    /// </summary>
    public required string AutoMove { get; init; }

    /// <summary>
    ///     The countdown to the next room with a controller or the direction keys.
    /// </summary>
    public required string MovingOnByFocus { get; init; }

    /// <summary>
    ///     The countdown to the next room, for the mouse.
    /// </summary>
    public required string MovingOn { get; init; }

    /// <summary>
    ///     What a press does while the right stick's ring is on a room.
    /// </summary>
    public required string KeepRoom { get; init; }

    /// <summary>
    ///     The same for a room that the player already keeps.
    /// </summary>
    public required string LetRoomGo { get; init; }

    /// <summary>
    ///     Says that the player can fly to any next room.
    /// </summary>
    public required string CanFly { get; init; }

    /// <summary>Explains the red elites.</summary>
    public required string LockedElites { get; init; }

    /// <summary>
    ///     Says which picks the mod dropped, because no route has them now.
    /// </summary>
    public required string NoRouteHas { get; init; }

    /// <summary>Joins two of those picks.</summary>
    public required string Or { get; init; }

    /// <summary>A dropped pick of rest sites.</summary>
    public required string RestSites { get; init; }

    /// <summary>A dropped pick of elites.</summary>
    public required string Elites { get; init; }

    /// <summary>A dropped pick of shops.</summary>
    public required string Shops { get; init; }

    /// <summary>A dropped pick of unknown rooms.</summary>
    public required string Unknowns { get; init; }

    /// <summary>A dropped pick of enemies.</summary>
    public required string Enemies { get; init; }

    /// <summary>What to do first, for a controller.</summary>
    public required string StartWithStick { get; init; }

    /// <summary>
    ///     What to do first, for the direction keys.
    /// </summary>
    public required string StartWithFocus { get; init; }

    /// <summary>What to do first, for the mouse.</summary>
    public required string Start { get; init; }

    /// <summary>
    ///     Says how few splits must remain before the pen can draw a route.
    /// </summary>
    public required string FewerSplits { get; init; }

    /// <summary>
    ///     The sign over the last tag before the elites become unavoidable.
    /// </summary>
    public required string LastWayOff { get; init; }

    /// <summary>
    ///     The first line of the sign past that tag. The next phrase is its second line.
    /// </summary>
    public required string NoWayOff { get; init; }

    /// <summary>
    ///     The second line of that sign, with the number of elites.
    /// </summary>
    public required string ElitesAhead { get; init; }

    /// <summary>
    ///     The title of the sticker tray, and the hint on its button.
    /// </summary>
    public required string Stickers { get; init; }

    /// <summary>
    ///     The title while a press on a picture removes it.
    /// </summary>
    public required string PickToRemove { get; init; }

    /// <summary>The button that ends that.</summary>
    public required string Done { get; init; }

    /// <summary>The button that starts it.</summary>
    public required string Remove { get; init; }

    /// <summary>
    ///     The last tile of the tray, which is narrow.
    /// </summary>
    public required string PasteOrOpenFolder { get; init; }

    /// <summary>The button that erases the last sticker.</summary>
    public required string RubOutSticker { get; init; }

    /// <summary>
    ///     Asks the player to copy a picture first.
    /// </summary>
    public required string CopyFirst { get; init; }

    /// <summary>
    ///     Says that the sticker folder didn't open.
    /// </summary>
    public required string NoFolder { get; init; }

    /// <summary>
    ///     Says that a picture can't go to the recycle bin.
    /// </summary>
    public required string NoRecycleBin { get; init; }

    /// <summary>Says that the mod can't read a picture.</summary>
    public required string UnreadablePicture { get; init; }

    /// <summary>
    ///     How to place a sticker with a controller.
    /// </summary>
    public required string PlaceWithStick { get; init; }

    /// <summary>
    ///     The same for the keyboard, with a place for each key's name.
    /// </summary>
    public required string PlaceWithKeys { get; init; }

    /// <summary>
    ///     The same for the mouse, with a place for the name of the key that flips the sticker.
    /// </summary>
    public required string Place { get; init; }

    /// <summary>
    ///     What a controller's button does, after a picture of that button.
    /// </summary>
    public required string Flip { get; init; }

    /// <summary>
    ///     How long the pen takes to draw a sticker.
    /// </summary>
    public required string Seconds { get; init; }

    /// <summary>The least and the most rooms of a type.</summary>
    public required string Range { get; init; }

    /// <summary>
    ///     Returns the text in <paramref name="language"/>, which is the game's code for it, such as
    ///     <c>zhs</c>. It is in English when the mod has no file for the language.
    /// </summary>
    public static Phrases In(string language)
    {
        return read.GetOrAdd(
            language,
            static code =>
            {
                using Stream file = Open(code) ?? Open(FALLBACK)!;
                return JsonSerializer.Deserialize<Phrases>(file)!;
            }
        );
    }

    /// <summary>
    ///     Puts <paramref name="number"/> into the wording that goes with it.
    /// </summary>
    public static string Count(string phrase, int number)
    {
        string[] wordings = phrase.Split('|');
        return string.Format(number == 1 ? wordings[0] : wordings[^1], number);
    }

    private static Stream? Open(string language)
    {
        return typeof(Phrases).Assembly.GetManifestResourceStream($"Localization.{language}.json");
    }
}
