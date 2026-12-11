using System.Text.RegularExpressions;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Screens;

/// <summary>
/// Guest mode (#14): the bot is mentioned in a chat it is not in, and Telegram allows one answer, seen by everyone there.
/// The answers that are not an artist card have no buttons: callbacks on a guest answer are not known to work.
/// </summary>
public static partial class GuestScreens
{
    /// <summary>
    /// The id of the card result. Not the <see cref="ArtistScreens.SharePrefix"/> of the inline search, so a report of a
    /// chosen result, if Telegram sends one for a guest answer, does not fill the card in a second time.
    /// </summary>
    public const string CardPrefix = "g_";

    /// <summary>
    /// The text of a guest message without its mentions: "@ConcertBuddyBot metallica" asks for "metallica". Up to three
    /// guest bots may be mentioned in one message, so every mention goes.
    /// </summary>
    public static string Name(string text)
    {
        return SearchScreens.CleanText(Mention().Replace(text, " "));
    }

    /// <summary>
    /// A mention without a name. The username is known once the bot started (getMe comes before the first update).
    /// </summary>
    public static string Hint(string? botUsername)
    {
        if (botUsername == null)
        {
            return "🎸 Write an artist name after the mention of the bot.";
        }

        var bot = ScreenText.Html("@" + botUsername);
        return $"🎸 Write an artist name after {bot}, for example: <code>{bot} Metallica</code>";
    }

    public static string NothingFound(string text)
    {
        return $"🤷 Nothing found for <b>{ScreenText.Html(text)}</b>. Check the spelling, or send the name of the band, not of a song.";
    }

    /// <summary>
    /// "@name" at the start of a word: a Telegram username has letters, digits and underscores.
    /// </summary>
    [GeneratedRegex(@"(?<!\S)@\w+")]
    private static partial Regex Mention();
}
