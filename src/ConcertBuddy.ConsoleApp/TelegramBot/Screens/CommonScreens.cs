using ConcertBuddy.ConsoleApp.TelegramBot.Command.Abstract;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Screens;

public static class CommonScreens
{
    public const string OutdatedButton = "This button is outdated. Send the artist name again.";

    /// <summary>
    /// A tap on someone else's screen in a group when Telegram refused the user's own copy (#14).
    /// </summary>
    public const string AskYourOwn = "Someone else asked for this. Ask your own: /search and an artist name.";

    /// <summary>
    /// ❌ on someone else's screen in a group (#14).
    /// </summary>
    public const string NotYours = "Only the one who asked can remove this.";

    /// <summary>
    /// A screen posted to a group: the command behind it was seen only by the one who sent it, so the screen says who
    /// asked (#14).
    /// </summary>
    public static Screen AskedBy(Screen screen, User user)
    {
        var line = $"<i>Asked by {ScreenText.Html(user.FirstName)}</i>";
        if (!screen.IsRich)
        {
            return screen with { Html = $"{screen.Html}\n\n{line}" };
        }

        // A rich message ends with its footer (the source of a setlist), so the line goes above it.
        var footer = screen.Html.LastIndexOf("<footer>", StringComparison.Ordinal);
        return screen with { Html = footer < 0 ? $"{screen.Html}<p>{line}</p>" : screen.Html.Insert(footer, $"<p>{line}</p>") };
    }

    /// <summary>
    /// A screen that takes more than a second (#94): no buttons, so a waiting user does not tap again and again.
    /// </summary>
    public static readonly Screen Loading = new("⏳ Loading…", InlineKeyboardMarkup.Empty());

    /// <summary>
    /// A service did not answer: it is not the user's query, so no tips, just "Try again" with the same button data.
    /// </summary>
    public static ScreenResult Unavailable(string service, string retryCallbackData)
    {
        var html = UnavailableText(service);
        var tryAgain = InlineKeyboardButton.WithCallbackData("🔄 Try again", retryCallbackData);
        tryAgain.Style = KeyboardButtonStyle.Primary;
        return new ScreenResult(new Screen(html, new InlineKeyboardMarkup(new[] { tryAgain, DeleteButton() })), CommandResult.Unavailable);
    }

    /// <summary>
    /// The text of <see cref="Unavailable"/>, also the guest answer when a service did not answer (#14): it has no buttons.
    /// </summary>
    public static string UnavailableText(string service)
    {
        return $"⚠️ {ScreenText.Html(service)} is busy or down right now. It is not your query: try again in a minute.";
    }

    /// <summary>
    /// Deletes the message (the old "/delete" command); the menu takes its place in a later step of #48.
    /// </summary>
    public static InlineKeyboardButton DeleteButton()
    {
        return InlineKeyboardButton.WithCallbackData("❌", CommandList.CALLBACK_DATA_FORMAT_DELETE);
    }
}
