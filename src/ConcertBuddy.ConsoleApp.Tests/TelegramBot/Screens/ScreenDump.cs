using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using Telegram.Bot.Types.ReplyMarkups;

namespace ConcertBuddy.ConsoleApp.Tests.TelegramBot.Screens;

/// <summary>
/// A screen as readable text, so a test compares the whole screen at once: the text, every button with its data,
/// style and state, the preview.
/// </summary>
internal static class ScreenDump
{
    public static string Of(Screen screen)
    {
        var rows = screen.Keyboard.InlineKeyboard.Select(row => string.Join(" | ", row.Select(Button)));
        return string.Join("\n", new[] { screen.Html, "---" }.Concat(rows).Append($"preview: {screen.PreviewUrl ?? "none"}"));
    }

    /// <summary>
    /// An artist card of inline mode (#14): the title and description of the result, the card, its link buttons with
    /// their addresses, the preview.
    /// </summary>
    public static string Of(SharedArtistCard card)
    {
        var rows = (card.Keyboard?.InlineKeyboard ?? Enumerable.Empty<IEnumerable<InlineKeyboardButton>>())
            .Select(row => string.Join(" | ", row.Select(button => $"{button.Text} → {button.Url}")));
        return string.Join("\n", new[] { $"title: {card.Title}", $"description: {card.Description}", card.Html, "---" }
            .Concat(rows)
            .Append($"preview: {card.PreviewUrl ?? "none"}"));
    }

    private static string Button(InlineKeyboardButton button)
    {
        var text = button.CallbackData == null ? button.Text : $"{button.Text} → {button.CallbackData}";
        if (button.Style != null)
        {
            text += $" [{button.Style}]";
        }
        if (button.Disabled != null)
        {
            text += " [disabled]";
        }
        return text;
    }
}
