using ConcertBuddy.ConsoleApp.TelegramBot.Callback;
using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using MusicSearcher;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Command.Abstract;

/// <summary>
/// A button that replaces the screen of its own message (#48). In a group, someone else's screen is not replaced: the
/// user who tapped gets their own copy (#14).
/// </summary>
public abstract class ScreenCallbackCommand : AbstractCommand<Message?, CallbackQuery>
{
    private readonly ScreenSender _sender;

    protected ScreenCallbackCommand(IMusicSearcherClient musicSearcherClient, ITelegramBotClient telegramBotClient, ScreenSender sender, CallbackQuery data, CallbackPayload payload)
        : base(musicSearcherClient, telegramBotClient, data)
    {
        _sender = sender;
        Payload = payload;
    }

    protected CallbackPayload Payload { get; }

    protected abstract int ArgumentCount { get; }

    /// <summary>
    /// Null when the arguments are not what this button had: the button is from an older bot.
    /// </summary>
    protected abstract Func<Task<ScreenResult>>? Prepare(string[] arguments);

    /// <summary>
    /// The screen to show while the real one is built, or null to keep the current one.
    /// </summary>
    protected virtual Screen? Waiting => null;

    /// <summary>
    /// A short toast while the screen is built, for slow screens; null for none.
    /// </summary>
    protected virtual string? AnswerText => null;

    /// <summary>
    /// "⏳ Loading…" when the screen takes more than a second (#94); off for a message whose content must stay, like a track
    /// with its player.
    /// </summary>
    protected virtual bool ShowsLoading => true;

    /// <summary>
    /// True when the button is on an ephemeral message, which only the user who tapped sees, and its screen is posted to
    /// the group instead (#14): an artist chosen from the private search list. Known before <see cref="Prepare"/>.
    /// </summary>
    protected bool PostsToGroup { get; private set; }

    /// <summary>
    /// Whether this button posts its screen to the group when it is on an ephemeral message.
    /// </summary>
    protected virtual bool PostsFromEphemeral => false;

    public override async Task<Message?> ExecuteAsync()
    {
        var tapped = Data.Message == null ? null : ScreenMessage.Of(Data.Message, Data.From.Id);
        PostsToGroup = PostsFromEphemeral && tapped?.IsEphemeral == true;

        var arguments = Payload.Split(ArgumentCount);
        var build = arguments == null ? null : Prepare(arguments);
        if (build == null || tapped == null)
        {
            await OutdatedCommand.AnswerAsync(TelegramBotClient, Data);
            Result = CommandResult.Outdated;
            AnsweredCallback = true;
            return null;
        }

        if (PostsToGroup)
        {
            await PostAsync(tapped, build);
            return Data.Message;
        }

        var message = await _sender.MessageOfTapAsync(Data);
        if (message == null)
        {
            await TelegramBotClient.AnswerCallbackQuery(Data.Id, CommonScreens.AskYourOwn, showAlert: true);
            Result = CommandResult.Refused;
            AnsweredCallback = true;
            return null;
        }

        // Before anything else: a newer tap on this message from now on keeps its screen over this one (#92).
        using var edit = _sender.BeginEdit(message);

        // At once: MusicBrainz may take several seconds, the button must not spin all that time.
        await TelegramBotClient.AnswerCallbackQuery(Data.Id, AnswerText);
        AnsweredCallback = true;

        ScreenResult result;
        if (Waiting != null)
        {
            await edit.EditAsync(Waiting);
            result = await build();
        }
        else
        {
            result = ShowsLoading ? await edit.BuildWithLoadingAsync(build) : await build();
        }
        Result = await edit.EditAsync(result.Screen) ? result.Result : CommandResult.Superseded;
        return Data.Message;
    }

    /// <summary>
    /// The screen goes to the group for everyone, owned by the user who tapped, and their private message goes away. A
    /// screen that did not load (busy, gone) stays in the private message with its Try again, and nothing is posted.
    /// </summary>
    private async Task PostAsync(ScreenMessage ephemeral, Func<Task<ScreenResult>> build)
    {
        using var edit = _sender.BeginEdit(ephemeral);
        await TelegramBotClient.AnswerCallbackQuery(Data.Id, AnswerText);
        AnsweredCallback = true;

        var result = await edit.BuildWithLoadingAsync(build);
        if (result.Result != CommandResult.Found || !edit.IsLatest)
        {
            Result = await edit.EditAsync(result.Screen) ? result.Result : CommandResult.Superseded;
            return;
        }

        await _sender.PostAsync(ephemeral.ChatId, result.Screen, Data.From);
        await _sender.TryDeleteAsync(ephemeral);
        Result = result.Result;
    }
}
