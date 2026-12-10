using Telegram.Bot.Types.ReplyMarkups;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Screens;

/// <summary>
/// An artist sent to another chat through inline mode (#14): the title and description of the inline result, the HTML
/// of the card (plain HTML, not a rich message, so it can have the link preview), the page shown as the preview, and
/// the button that opens the artist in the bot (null while the bot does not know its username).
/// </summary>
public sealed record SharedArtistCard(string Title, string Description, string Html, string? PreviewUrl, InlineKeyboardMarkup? Keyboard);
