using ConcertBuddy.ConsoleApp.TelegramBot.Helper;
using ConcertBuddy.ConsoleApp.TelegramBot.Command.Abstract;
using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using Microsoft.Extensions.Logging;
using MusicSearcher;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Command;

public class DeleteCommand : AbstractCommand<Message?, CallbackQuery>
{
    private const string CurrentCommand = CommandList.COMMAND_DELETE;

    private readonly ILogger<DeleteCommand> _logger;
    private readonly ScreenSender _sender;

    public DeleteCommand(IMusicSearcherClient musicSearcherClient, ITelegramBotClient telegramBotClient, ILogger<DeleteCommand> logger, ScreenSender sender, CallbackQuery data)
        : base(musicSearcherClient, telegramBotClient, data)
    {
        _logger = logger;
        _sender = sender;
    }

    public override async Task<Message?> ExecuteAsync()
    {
        _logger?.LogDebug("Handle [{CurrentCommand}] command: [{CallbackData}]", CurrentCommand, Data?.Data);

        if (Data == null)
        {
            _logger?.LogError("Command: [{CurrentCommand}]. Unexpected case. [Data] field is null.", CurrentCommand);
            return null;
        }
        // A press without a message: one sent through inline mode (it has inline_message_id instead), or another
        // callback_query_mode of setMySettings. There is nothing to delete here, so the button is outdated (#14, #48).
        if (Data.Message == null)
        {
            await OutdatedCommand.AnswerAsync(TelegramBotClient, Data);
            Result = CommandResult.Outdated;
            AnsweredCallback = true;
            return null;
        }

        // In a group (#14): the private list goes away for its receiver only; a screen for everyone only by the one who asked.
        var message = ScreenMessage.Of(Data.Message, Data.From.Id);
        if (message.IsEphemeral)
        {
            await _sender.TryDeleteAsync(message);
            return null;
        }

        if (!_sender.MayChange(Data))
        {
            await TelegramBotClient.AnswerCallbackQuery(Data.Id, CommonScreens.NotYours, showAlert: true);
            Result = CommandResult.Refused;
            AnsweredCallback = true;
            return null;
        }

        var splitMessage = Data!.GetSplitMessageText();

        if (splitMessage.Count() != 1)
        {
            var messageIds = Data!.GetParametersFromMessageText(CurrentCommand);

            foreach (var messageId in messageIds)
            {
                await TelegramBotClient.DeleteMessage(Data.Message!.Chat.Id, int.Parse(messageId));
            }
        }

        await TelegramBotClient.DeleteMessage(Data.Message!.Chat.Id, Data.Message.MessageId);

        return null;
    }
}
