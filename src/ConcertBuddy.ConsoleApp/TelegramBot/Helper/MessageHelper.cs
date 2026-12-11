using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Helper;

public static class MessageHelper
{
    /// <summary>
    /// A bug or a refused request ended the command; also the guest answer then (#14).
    /// </summary>
    public const string UnexpectedErrorText = "Something goes wrong 😕! Please try another option or try again later..";

    public static async Task<Message> SendUnexpectedErrorAsync(ITelegramBotClient botClient, long chatId, string message = "")
    {
        string replyText = $"{UnexpectedErrorText} {message}";

        InlineKeyboardMarkup inlineKeyboard = InlineKeyboardMarkup.Empty().WithDeleteButton();

        return await botClient.SendMessage(
            chatId: chatId,
            text: replyText,
            replyMarkup: inlineKeyboard);
    }
}
