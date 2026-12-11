using ConcertBuddy.ConsoleApp.TelegramBot.Command.Abstract;
using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using MusicSearcher;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Command;

/// <summary>
/// The link of an artist sent through inline mode opened (#14): /start a_&lt;mbid&gt;. "Opening…" at once, then the
/// artist card in the same message, without the way back to a search.
/// </summary>
public class SharedArtistCommand : AbstractCommand<Message?, Message>
{
    private readonly ScreenSender _sender;
    private readonly ArtistScreens _screens;
    private readonly SharedArtistId _artist;

    public SharedArtistCommand(IMusicSearcherClient musicSearcherClient, ITelegramBotClient telegramBotClient, ScreenSender sender, ArtistScreens screens, Message data, SharedArtistId artist)
        : base(musicSearcherClient, telegramBotClient, data)
    {
        _sender = sender;
        _screens = screens;
        _artist = artist;
    }

    public override async Task<Message?> ExecuteAsync()
    {
        var message = await _sender.SendAsync(Data.Chat.Id, new Screen("🎸 Opening the artist…", InlineKeyboardMarkup.Empty()));
        var result = await _screens.CardAsync(_artist.Mbid, 0, string.Empty);
        Result = result.Result;
        await _sender.EditAsync(new ScreenMessage(Data.Chat.Id, message.MessageId), result.Screen);
        return message;
    }
}
