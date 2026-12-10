using ConcertBuddy.ConsoleApp.TelegramBot.Command.Abstract;
using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using MusicSearcher;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Command;

/// <summary>
/// An artist of the inline search was sent (#14): Telegram reports it (<c>chosen_inline_result</c>, on only with
/// <c>/setinlinefeedback</c> in BotFather), and the light card in that chat gets the short Wikipedia lead and the
/// article as the preview with the photo. When the artist does not load, the light card stays: still a correct message.
/// </summary>
public class InlineCardCommand : AbstractCommand<bool, ChosenInlineResult>
{
    private readonly ArtistScreens _screens;
    private readonly SharedArtistId _artist;

    public InlineCardCommand(IMusicSearcherClient musicSearcherClient, ITelegramBotClient telegramBotClient, ArtistScreens screens, ChosenInlineResult data, SharedArtistId artist)
        : base(musicSearcherClient, telegramBotClient, data)
    {
        _screens = screens;
        _artist = artist;
    }

    public override async Task<bool> ExecuteAsync()
    {
        // Telegram gives the id of the sent message only when it has buttons; the card always has Open in ConcertBuddy
        // once the bot knows its username.
        if (Data.InlineMessageId == null)
        {
            Result = CommandResult.NotFound;
            return false;
        }

        SharedArtistCard? card;
        try
        {
            card = await _screens.SharedFullCardAsync(_artist.Mbid);
        }
        catch (MusicServiceUnavailableException)
        {
            Result = CommandResult.Unavailable;
            return false;
        }

        if (card == null)
        {
            Result = CommandResult.NotFound;
            return false;
        }

        await TelegramBotClient.EditMessageText(Data.InlineMessageId, card.Html, ParseMode.Html, card.Keyboard, ScreenSender.Preview(card.PreviewUrl));
        return true;
    }
}
