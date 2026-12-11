using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Handler;

/// <summary>
/// The command menu, the descriptions and guest mode of the bot, set from code on every start, so they never drift from
/// what the bot can do. BotFather is needed only for the name, the photo and inline mode.
/// </summary>
public sealed class BotProfile
{
    /// <summary>
    /// "What can this bot do?" in an empty chat, at most 512 characters.
    /// </summary>
    public const string Description = "🎸 ConcertBuddy shows what artists play live: setlists of their concerts from setlist.fm, "
        + "every song to listen to and its lyrics.\n\nSend an artist or band name to start.";

    /// <summary>
    /// The profile page and the share card, at most 120 characters.
    /// </summary>
    public const string ShortDescription = "Setlists of concerts, songs to listen to and lyrics. Send an artist name.";

    public static readonly IReadOnlyList<BotCommand> Commands = new[]
    {
        new BotCommand { Command = "search", Description = "Find an artist: /search Metallica" },
        new BotCommand { Command = "help", Description = "How to use the bot" },
        new BotCommand { Command = "about", Description = "Sources, code and support" },
    };

    /// <summary>
    /// The same commands in groups, ephemeral (#14): chosen from the menu, the command and the bot's answer are seen only by
    /// the one who sent it, so a search does not fill the chat. The chosen artist is posted for everyone.
    /// </summary>
    public static readonly IReadOnlyList<BotCommand> GroupCommands = Commands
        .Select(command => new BotCommand { Command = command.Command, Description = command.Description, IsEphemeral = true })
        .ToArray();

    private readonly ITelegramBotClient _botClient;
    private readonly ILogger<BotProfile> _logger;

    public BotProfile(ITelegramBotClient botClient, ILogger<BotProfile> logger)
    {
        _botClient = botClient;
        _logger = logger;
    }

    public async Task SetUpAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _botClient.SetMyCommands(Commands, cancellationToken: cancellationToken);
            // In groups the menu shows the same commands: there the bot sees only commands, so they matter even more.
            await _botClient.SetMyCommands(GroupCommands, new BotCommandScopeAllGroupChats(), cancellationToken: cancellationToken);
            await _botClient.SetMyDescription(Description, cancellationToken: cancellationToken);
            await _botClient.SetMyShortDescription(ShortDescription, cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The bot works without them, with the menu and texts of the last start.
            _logger.LogWarning(exception, "Can't set the command menu and descriptions of the bot");
        }

        try
        {
            // Guest mode (#14): the switch in the BotFather Mini App did not stay on (2026-12-11), so the bot turns it on
            // itself. The settings left out of the request stay as they are.
            await _botClient.SetMySettings(supportsGuestQueries: true, cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Can't turn on guest mode of the bot");
        }

        await LogModesAsync(cancellationToken);
    }

    /// <summary>
    /// Without inline mode Telegram sends no inline queries, without guest mode no guest messages (#14): one line tells
    /// what Telegram has after the start.
    /// </summary>
    private async Task LogModesAsync(CancellationToken cancellationToken)
    {
        try
        {
            var bot = await _botClient.GetMe(cancellationToken);
            _logger.LogInformation("Telegram modes: inline {Inline:l}, guest {Guest:l}", OnOff(bot.SupportsInlineQueries), OnOff(bot.SupportsGuestQueries));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Can't read the Telegram modes of the bot");
        }
    }

    private static string OnOff(bool on) => on ? "on" : "off";
}
