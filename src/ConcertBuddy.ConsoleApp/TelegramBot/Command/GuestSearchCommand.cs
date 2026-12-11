using ConcertBuddy.ConsoleApp.Search;
using ConcertBuddy.ConsoleApp.TelegramBot.Command.Abstract;
using ConcertBuddy.ConsoleApp.TelegramBot.Handler;
using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using Microsoft.Extensions.Logging;
using MusicSearcher;
using MusicSearcher.Model.Abstract;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.InlineQueryResults;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Command;

/// <summary>
/// Guest mode (#14): "@bot metallica" in a chat the bot is not in, or a reply to its answer there. Telegram allows one
/// answer, so every guest message gets one: the card of the artist with exactly that name, else of the first found,
/// with "Other artists" (the inline search in the same chat) when the search found more. The light card goes at once and
/// gets the biography and the Wikipedia preview by an edit, as in the inline search.
/// </summary>
public class GuestSearchCommand : AbstractCommand<bool, Message>
{
    private readonly ArtistScreens _screens;
    private readonly BotIdentity _botIdentity;
    private readonly ILogger<GuestSearchCommand> _logger;

    public GuestSearchCommand(IMusicSearcherClient musicSearcherClient, ITelegramBotClient telegramBotClient, ArtistScreens screens, BotIdentity botIdentity, ILogger<GuestSearchCommand> logger, Message data)
        : base(musicSearcherClient, telegramBotClient, data)
    {
        _screens = screens;
        _botIdentity = botIdentity;
        _logger = logger;
    }

    public override async Task<bool> ExecuteAsync()
    {
        var text = GuestScreens.Name(Data.Text ?? Data.Caption ?? string.Empty);
        if (text.Count(char.IsLetterOrDigit) < InlineSearchCommand.MinLetters)
        {
            Result = CommandResult.NotFound;
            await AnswerAsync("hint", "How to ask", GuestScreens.Hint(_botIdentity.Username));
            return true;
        }

        List<MusicArtistBase> artists;
        try
        {
            artists = await SearchAsync(text);
            var swapped = KeyboardLayout.Swap(text);
            if (artists.Count == 0 && swapped != text)
            {
                // "ьуефддшсф" for "metallica": the card shows the name found, so the swap is no surprise.
                artists = await SearchAsync(swapped);
                text = artists.Count > 0 ? swapped : text;
            }
        }
        catch (MusicServiceUnavailableException exception)
        {
            Result = CommandResult.Unavailable;
            await AnswerAsync("busy", "Try again in a minute", CommonScreens.UnavailableText(exception.Service));
            return true;
        }

        if (artists.Count == 0)
        {
            Result = CommandResult.NotFound;
            await AnswerAsync("none", "Nothing found", GuestScreens.NothingFound(text));
            return true;
        }

        var artist = SearchScreens.ConfidentMatch(text, artists) ?? artists[0];
        var otherArtists = artists.Count > 1 ? text : null;
        var sent = await AnswerAsync(Card(artist, otherArtists));
        if (sent.InlineMessageId != null)
        {
            await FillInAsync(sent.InlineMessageId, artist.MBID!, otherArtists);
        }
        return true;
    }

    private async Task<List<MusicArtistBase>> SearchAsync(string text)
    {
        var artists = await MusicSearcherClient.SearchArtistsByName(text, limit: SearchScreens.PageSize);
        return artists.Where(artist => !string.IsNullOrEmpty(artist.MBID)).ToList();
    }

    private InlineQueryResultArticle Card(MusicArtistBase artist, string? otherArtists)
    {
        var card = _screens.SharedCard(artist, otherArtists);
        var content = new InputTextMessageContent(card.Html)
        {
            ParseMode = ParseMode.Html,
            LinkPreviewOptions = ScreenSender.Preview(card.PreviewUrl),
        };
        return new InlineQueryResultArticle(GuestScreens.CardPrefix + artist.MBID, card.Title, content)
        {
            Description = card.Description,
            ReplyMarkup = card.Keyboard,
        };
    }

    /// <summary>
    /// The second step: the short Wikipedia lead and the article as the preview with the photo. The light card is a
    /// correct answer already, so when the artist does not load or Telegram refuses the edit, it stays.
    /// </summary>
    private async Task FillInAsync(string inlineMessageId, string mbid, string? otherArtists)
    {
        SharedArtistCard? card;
        try
        {
            card = await _screens.SharedFullCardAsync(mbid, otherArtists);
        }
        catch (MusicServiceUnavailableException)
        {
            return;
        }

        if (card == null)
        {
            return;
        }

        try
        {
            await TelegramBotClient.EditMessageText(inlineMessageId, card.Html, ParseMode.Html, card.Keyboard, ScreenSender.Preview(card.PreviewUrl));
        }
        catch (ApiRequestException exception)
        {
            _logger.LogWarning(exception, "Telegram refused the edit of a guest answer, the light card stays");
        }
    }

    private Task AnswerAsync(string id, string title, string html)
    {
        var content = new InputTextMessageContent(html) { ParseMode = ParseMode.Html, LinkPreviewOptions = ScreenSender.Preview(null) };
        return AnswerAsync(new InlineQueryResultArticle(id, title, content));
    }

    private async Task<SentGuestMessage> AnswerAsync(InlineQueryResult result)
    {
        var sent = await TelegramBotClient.AnswerGuestQuery(Data.GuestQueryId!, result);
        AnsweredGuestQuery = true;
        return sent;
    }
}
