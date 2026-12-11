using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Screens;

/// <summary>
/// Sends a screen as a new message or puts it into an existing one. In a group a screen may also be an ephemeral
/// message that only one user sees (#14): the answer to a command from the group menu, and the copy of someone else's
/// screen for the user who pressed its button.
/// </summary>
public sealed class ScreenSender
{
    private readonly ITelegramBotClient _botClient;
    private readonly ScreenVersions _versions;
    private readonly ScreenOwners _owners;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ScreenSender> _logger;

    public ScreenSender(ITelegramBotClient botClient, ScreenVersions versions, ScreenOwners owners, TimeProvider timeProvider, ILogger<ScreenSender> logger)
    {
        _botClient = botClient;
        _versions = versions;
        _owners = owners;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public static bool IsGroup(Chat chat) => chat.Type is ChatType.Group or ChatType.Supergroup;

    /// <summary>
    /// A tap on the message starts: from now on an older tap on it no longer changes its screen (#92).
    /// </summary>
    public ScreenEdit BeginEdit(ScreenMessage message)
    {
        return new ScreenEdit(this, _versions, _timeProvider, message);
    }

    public Task<Message> SendAsync(long chatId, Screen screen)
    {
        return SendAsync(chatId, screen, reply: null, ephemeral: null);
    }

    /// <summary>
    /// A screen for everyone in a group that <paramref name="owner"/> asked for: only they move it, anyone else who
    /// presses its buttons gets a copy (<see cref="MessageOfTapAsync"/>). Its screens say who asked: the command behind
    /// it was seen only by them.
    /// </summary>
    public async Task<ScreenMessage> PostAsync(long chatId, Screen screen, User owner)
    {
        var message = new ScreenMessage(chatId, (await SendAsync(chatId, CommonScreens.AskedBy(screen, owner))).MessageId);
        _owners.Set(message, owner);
        return message;
    }

    /// <summary>
    /// The answer to a command. In a group a command from the menu is ephemeral, and so is its answer: only the sender
    /// sees them. Telegram takes it only within 15 s of the command, so the first screen must be quick. A command typed
    /// by hand is seen by everyone, and so is its answer, owned by the sender.
    /// </summary>
    public async Task<ScreenMessage> ReplyAsync(Message command, Screen screen)
    {
        var chatId = command.Chat.Id;
        if (!IsGroup(command.Chat) || command.From == null)
        {
            return new ScreenMessage(chatId, (await SendAsync(chatId, screen)).MessageId);
        }

        if (command.EphemeralMessageId is int commandId)
        {
            try
            {
                var reply = new ReplyParameters { EphemeralMessageId = commandId };
                var sent = await SendAsync(chatId, screen, reply, new EphemeralMessageParameters { ReceiverUserId = command.From.Id });
                return ScreenMessage.Of(sent, command.From.Id);
            }
            catch (ApiRequestException exception)
            {
                // Too late (the 15 s passed) or refused: everyone sees the answer then, which still answers the command.
                _logger.LogWarning(exception, "Telegram refused the ephemeral answer to a command, posting it to the group");
            }
        }

        return await PostAsync(chatId, screen, command.From);
    }

    /// <summary>
    /// The message a tap changes: the tapped one, or, on someone else's screen in a group, a copy that only the user who
    /// tapped sees, in place of the original (Bot API 10.4). Null when Telegram refused the copy.
    /// </summary>
    public async Task<ScreenMessage?> MessageOfTapAsync(CallbackQuery query)
    {
        var message = ScreenMessage.Of(query.Message!, query.From.Id);
        if (MayChange(query))
        {
            return message;
        }

        try
        {
            var ephemeral = new EphemeralMessageParameters { CallbackQueryId = query.Id, ReplaceCallbackQueryMessage = true };
            var copy = await SendAsync(message.ChatId, CommonScreens.Loading, reply: null, ephemeral);
            return ScreenMessage.Of(copy, query.From.Id);
        }
        catch (ApiRequestException exception)
        {
            _logger.LogWarning(exception, "Telegram refused the copy of a screen for the user who tapped it");
            return null;
        }
    }

    /// <summary>
    /// True when the user who tapped may change the message itself: in a private chat, on their own ephemeral message, or
    /// on a group message they asked for.
    /// </summary>
    public bool MayChange(CallbackQuery query)
    {
        var message = ScreenMessage.Of(query.Message!, query.From.Id);
        return message.IsEphemeral || !IsGroup(query.Message!.Chat) || _owners.IsOwner(message, query.From.Id);
    }

    public async Task EditAsync(ScreenMessage message, Screen screen)
    {
        try
        {
            // A plain message can become a rich one and back: the artist card and its setlists share one message.
            if (message.ReceiverUserId is long receiver)
            {
                await (screen.IsRich
                    ? _botClient.EditEphemeralMessageText(message.ChatId, receiver, message.MessageId, null!, replyMarkup: screen.Keyboard, richMessage: Rich(screen))
                    : _botClient.EditEphemeralMessageText(message.ChatId, receiver, message.MessageId, screen.Html, ParseMode.Html, screen.Keyboard, Preview(screen)));
                return;
            }

            // Every screen of a message someone asked for in a group keeps saying who it was.
            if (_owners.Get(message) is { } owner)
            {
                screen = CommonScreens.AskedBy(screen, owner);
            }

            await (screen.IsRich
                ? _botClient.EditMessageText(message.ChatId, message.MessageId, null!, replyMarkup: screen.Keyboard, richMessage: Rich(screen))
                : _botClient.EditMessageText(message.ChatId, message.MessageId, screen.Html, ParseMode.Html, screen.Keyboard, Preview(screen)));
        }
        catch (ApiRequestException exception) when (exception.Message.Contains("message is not modified"))
        {
            // The same screen again, for example a second tap on "Try again": nothing to change.
        }
    }

    /// <summary>
    /// Takes an ephemeral message away; Telegram does not promise that the user's app gets it.
    /// </summary>
    public async Task TryDeleteAsync(ScreenMessage message)
    {
        try
        {
            if (message.ReceiverUserId is long receiver)
            {
                await _botClient.DeleteEphemeralMessage(message.ChatId, receiver, message.MessageId);
            }
            else
            {
                await _botClient.DeleteMessage(message.ChatId, message.MessageId);
            }
        }
        catch (ApiRequestException exception)
        {
            // Gone already: deleted by the user, expired, or older than 48 hours.
            _logger.LogDebug(exception, "Can't delete the message {MessageId}", message.MessageId);
        }
    }

    private Task<Message> SendAsync(long chatId, Screen screen, ReplyParameters? reply, EphemeralMessageParameters? ephemeral)
    {
        return screen.IsRich
            ? _botClient.SendRichMessage(chatId, Rich(screen), replyParameters: reply, replyMarkup: screen.Keyboard, ephemeralMessageParameters: ephemeral)
            : _botClient.SendMessage(chatId, screen.Html, ParseMode.Html, replyParameters: reply, replyMarkup: screen.Keyboard, linkPreviewOptions: Preview(screen), ephemeralMessageParameters: ephemeral);
    }

    private static InputRichMessage Rich(Screen screen)
    {
        return new InputRichMessage { Html = screen.Html, Media = screen.Media?.ToArray() };
    }

    private static LinkPreviewOptions Preview(Screen screen) => Preview(screen.PreviewUrl);

    /// <summary>
    /// The page above the text, large (the Wikipedia article with the photo), or no preview at all.
    /// </summary>
    internal static LinkPreviewOptions Preview(string? previewUrl)
    {
        return previewUrl == null
            ? new LinkPreviewOptions { IsDisabled = true }
            : new LinkPreviewOptions { Url = previewUrl, ShowAboveText = true, PreferLargeMedia = true };
    }
}
