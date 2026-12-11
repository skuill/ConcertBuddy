using Telegram.Bot.Types;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Screens;

/// <summary>
/// The message that shows a screen: a message of the chat, or an ephemeral message in a group that only its receiver
/// sees (#14). An ephemeral message has its own id inside the chat and is edited with its receiver.
/// </summary>
public sealed record ScreenMessage(long ChatId, int MessageId, long? ReceiverUserId = null)
{
    public bool IsEphemeral => ReceiverUserId != null;

    /// <summary>
    /// The message a button was pressed on, or one the bot sent. <paramref name="userId"/> is the receiver of an ephemeral
    /// message when Telegram does not name it: the user who pressed the button, or the one the bot sent it to.
    /// </summary>
    public static ScreenMessage Of(Message message, long userId)
    {
        return message.EphemeralMessageId is int ephemeralId
            ? new ScreenMessage(message.Chat.Id, ephemeralId, message.ReceiverUser?.Id ?? userId)
            : new ScreenMessage(message.Chat.Id, message.MessageId);
    }
}
