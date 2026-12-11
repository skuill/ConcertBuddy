using ConcertBuddy.ConsoleApp.TelegramBot.Command.Abstract;
using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using MusicSearcher;
using MusicSearcher.Model.Abstract;
using MusicSearcher.Search;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.InlineQueryResults;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Command;

/// <summary>
/// Inline search by name (#14): <c>@bot metallica</c> in any chat lists the artists, and the chosen one is sent as
/// a light card (<see cref="ArtistScreens.SharedCard"/>) that <see cref="InlineCardCommand"/> fills in. The
/// "Send to a chat" query of a setlist (<c>s_&lt;id&gt;</c>) goes to <see cref="ShareCommand"/>.
/// </summary>
public class InlineSearchCommand : AbstractCommand<bool, InlineQuery>
{
    /// <summary>
    /// Telegram may send a query while the user types: a single letter finds nothing useful and costs a search.
    /// Two letters still find U2.
    /// </summary>
    public const int MinLetters = 2;

    /// <summary>
    /// How long Telegram may give the same answer to the same query from anyone: the artists of a name change rarely.
    /// </summary>
    public const int CacheSeconds = 300;

    private readonly ArtistScreens _screens;
    private readonly ArtistSearch _search;

    public InlineSearchCommand(IMusicSearcherClient musicSearcherClient, ITelegramBotClient telegramBotClient, ArtistScreens screens, ArtistSearch search, InlineQuery data)
        : base(musicSearcherClient, telegramBotClient, data)
    {
        _screens = screens;
        _search = search;
    }

    public override async Task<bool> ExecuteAsync()
    {
        var text = SearchScreens.CleanText(Data.Query);
        if (text.Count(char.IsLetterOrDigit) < MinLetters)
        {
            Result = CommandResult.NotFound;
            await TelegramBotClient.AnswerInlineQuery(Data.Id, Array.Empty<InlineQueryResult>(), cacheTime: CacheSeconds);
            return true;
        }

        List<MusicArtistBase> artists;
        try
        {
            // The order of the bot search (#49), with the listeners in the cache only: a query comes with every letter.
            artists = (await _search.SearchAsync(text, 0, SearchScreens.PageSize, ArtistSearchMode.Inline)).Artists.ToList();
        }
        catch (MusicServiceUnavailableException)
        {
            // No cache: the next letter may find MusicBrainz back.
            Result = CommandResult.Unavailable;
            await TelegramBotClient.AnswerInlineQuery(Data.Id, Array.Empty<InlineQueryResult>(), cacheTime: 0);
            return true;
        }

        var results = artists
            .Where(artist => !string.IsNullOrEmpty(artist.MBID))
            .Select(artist => (InlineQueryResult)Article(artist))
            .ToArray();
        Result = results.Length > 0 ? CommandResult.Found : CommandResult.NotFound;
        await TelegramBotClient.AnswerInlineQuery(Data.Id, results, cacheTime: CacheSeconds);
        return true;
    }

    private InlineQueryResultArticle Article(MusicArtistBase artist)
    {
        var card = _screens.SharedCard(artist);
        var content = new InputTextMessageContent(card.Html)
        {
            ParseMode = ParseMode.Html,
            LinkPreviewOptions = ScreenSender.Preview(card.PreviewUrl),
        };
        return new InlineQueryResultArticle(ArtistScreens.SharePrefix + artist.MBID, card.Title, content)
        {
            Description = card.Description,
            ReplyMarkup = card.Keyboard,
        };
    }
}
