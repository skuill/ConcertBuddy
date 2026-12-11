using ConcertBuddy.ConsoleApp.Search;
using ConcertBuddy.ConsoleApp.TelegramBot.Callback;
using ConcertBuddy.ConsoleApp.TelegramBot.Command.Abstract;
using MusicSearcher;
using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicService;
using MusicSearcher.Search;
using System.Globalization;
using Telegram.Bot.Types.ReplyMarkups;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Screens;

/// <summary>
/// The artist search: "Searching…", the list of artists with pages, nothing found, service unavailable.
/// </summary>
public sealed class SearchScreens
{
    /// <summary>
    /// Longer texts are cut: no artist name is that long, and the text goes into the screen and the buttons.
    /// </summary>
    public const int MaxSearchTextLength = 100;

    public const int PageSize = SearchConstants.SEARCH_ARTISTS_LIMIT_DEFAULT;

    /// <summary>
    /// Artists that tour now, so their setlists are fresh (checked on setlist.fm in #46).
    /// </summary>
    public static readonly IReadOnlyList<string> Examples = new[] { "Metallica", "Linkin Park", "Foo Fighters", "Ed Sheeran" };

    /// <summary>
    /// Under a list that came from Wikidata (#100), so the missing country, type and years do not look like a bug.
    /// </summary>
    public const string WikidataNote = "MusicBrainz is busy, so this comes from Wikidata.";

    /// <summary>
    /// Under a card that came from Wikipedia (#100), for the same reason.
    /// </summary>
    public const string WikipediaNote = "MusicBrainz is busy, so this comes from Wikipedia.";

    private readonly ArtistSearch _search;
    private readonly CallbackCodec _codec;
    private readonly ArtistScreens _artistScreens;

    public SearchScreens(ArtistSearch search, CallbackCodec codec, ArtistScreens artistScreens)
    {
        _search = search;
        _codec = codec;
        _artistScreens = artistScreens;
    }

    public static string CleanText(string text)
    {
        return ScreenText.Shorten(text.Trim(), MaxSearchTextLength);
    }

    public static Screen Searching(string text)
    {
        return new Screen($"🔍 Searching for <b>{ScreenText.Html(text)}</b>…", InlineKeyboardMarkup.Empty());
    }

    /// <summary>
    /// A page of the search (<see cref="ArtistSearch"/>, #49). A new search (not a page turn or the way back from a card)
    /// opens the card at once when one artist is clearly the one (#94). When no artist is close to the text, the list
    /// of another spelling says what was searched instead, so the result is no surprise. In a group the card is never
    /// opened at once (<paramref name="opensCard"/> false): the user chooses from the list, and the chosen artist is
    /// posted for everyone (#14).
    /// </summary>
    public async Task<ScreenResult> SearchAsync(string text, int offset, bool newSearch = false, bool opensCard = true)
    {
        ArtistSearchResult found;
        try
        {
            found = await _search.SearchAsync(text, offset, PageSize, newSearch ? ArtistSearchMode.NewSearch : ArtistSearchMode.Page);
        }
        catch (MusicServiceUnavailableException exception)
        {
            return CommonScreens.Unavailable(exception.Service, _codec.Encode(CallbackActions.NewSearch, Number(offset), text));
        }

        if (found.Artists.Count > 0)
        {
            if (found.Confident != null && opensCard)
            {
                return await _artistScreens.CardAsync(found.Confident.MBID!, 0, text, confidentMatch: true);
            }

            var title = found.Kind switch
            {
                ArtistSearchKind.OtherLayout or ArtistSearchKind.Spelling => $"🤔 No artist named <b>{ScreenText.Html(text)}</b>. Did you mean <b>{ScreenText.Html(found.Text)}</b>?",
                ArtistSearchKind.Similar => $"🤔 No artist named <b>{ScreenText.Html(text)}</b>. Close names:",
                _ => null,
            };
            return new ScreenResult(List(found.Text, found.Artists, offset, found.HasNextPage, title), CommandResult.Found);
        }

        if (offset > 0)
        {
            return new ScreenResult(NoMorePages(text, offset), CommandResult.NotFound);
        }

        return new ScreenResult(NotFound(text), CommandResult.NotFound);
    }

    private Screen List(string text, IReadOnlyList<MusicArtistBase> artists, int offset, bool hasNextPage, string? title = null)
    {
        var rows = artists
            .Select(artist => new[]
            {
                InlineKeyboardButton.WithCallbackData(
                    $"{ScreenText.Flag(artist.Country)} {artist.Name} · {ScreenText.Describe(artist)}".TrimEnd(' ', '·'),
                    _codec.Encode(CallbackActions.Choose, artist.MBID ?? string.Empty, Number(offset), text)),
            })
            .ToList();
        rows.Add(Navigation(text, offset, hasNextPage));

        var page = offset == 0 ? string.Empty : $" (page {(offset / PageSize) + 1})";
        var html = title ?? $"Choose the artist for <b>{ScreenText.Html(text)}</b>{page}:";
        // MusicBrainz did not answer and the list came from Wikidata (#91, #100): without country, type and years.
        if (!artists[0].IsMusicArtistExist(MusicServiceType.MusicBrainz))
        {
            html += $"\n<i>{WikidataNote}</i>";
        }
        return new Screen(html, new InlineKeyboardMarkup(rows));
    }

    private Screen NotFound(string text)
    {
        var html = $"🤷 Nothing found for <b>{ScreenText.Html(text)}</b>.\n\n"
            + "• Check the spelling\n"
            + "• Send the name of the band, not of a song\n"
            + "• Try the original spelling (Кино, not Kino)\n\n"
            + "Or try one of these:";
        var examples = Examples
            .Select(name => InlineKeyboardButton.WithCallbackData(name, NewSearchData(name)))
            .Chunk(2)
            .Append(new[] { CommonScreens.DeleteButton() });
        return new Screen(html, new InlineKeyboardMarkup(examples));
    }

    private Screen NoMorePages(string text, int offset)
    {
        var html = $"No more artists for <b>{ScreenText.Html(text)}</b>.";
        return new Screen(html, new InlineKeyboardMarkup(new[] { Navigation(text, offset, hasNextPage: false) }));
    }

    private InlineKeyboardButton[] Navigation(string text, int offset, bool hasNextPage)
    {
        var buttons = new List<InlineKeyboardButton>();
        if (offset > 0)
        {
            buttons.Add(InlineKeyboardButton.WithCallbackData("⬅️", SearchData(_codec, text, Math.Max(0, offset - PageSize))));
        }

        buttons.Add(CommonScreens.DeleteButton());
        if (hasNextPage)
        {
            buttons.Add(InlineKeyboardButton.WithCallbackData("➡️", SearchData(_codec, text, offset + PageSize)));
        }

        return buttons.ToArray();
    }

    public static string SearchData(CallbackCodec codec, string text, int offset)
    {
        return codec.Encode(CallbackActions.Search, Number(offset), text);
    }

    private string NewSearchData(string text)
    {
        return _codec.Encode(CallbackActions.NewSearch, Number(0), text);
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
