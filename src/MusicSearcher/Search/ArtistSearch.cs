using Microsoft.Extensions.Logging;
using MusicSearcher.Model.Abstract;

namespace MusicSearcher.Search;

/// <summary>
/// What the search is for: only a new search may open the artist at once. A page turn or the way back from a card shows
/// the same list again, the turns included (their answers are cached for a day, so it asks nothing again). The inline
/// search runs on every typed letter, so it asks no service for listeners and tries no turns.
/// </summary>
public enum ArtistSearchMode
{
    NewSearch,
    Page,
    Inline,
}

/// <summary>
/// Which text found the artists: the typed one, or a turn tried when no artist was close to it (#94, #49).
/// </summary>
public enum ArtistSearchKind
{
    Typed,
    OtherLayout,
    Spelling,
    Similar,
}

/// <param name="Artists">The page, in the order of <see cref="ArtistRanking"/>.</param>
/// <param name="Text">The text the artists were found for: the typed one, or the other layout or spelling of it. Pages go by it.</param>
/// <param name="Kind">Which text found the artists.</param>
/// <param name="HasNextPage">MusicBrainz may have more artists after this page.</param>
/// <param name="Confident">The artist to open at once: only for a new search of the typed text.</param>
public sealed record ArtistSearchResult(IReadOnlyList<MusicArtistBase> Artists, string Text, ArtistSearchKind Kind, bool HasNextPage, MusicArtistBase? Confident);

/// <summary>
/// The artist search of the bot (#49) over <see cref="IMusicSearcherClient"/>. One request to MusicBrainz takes the first
/// <see cref="Window"/> artists, which <see cref="ArtistRanking"/> orders with the listeners of ListenBrainz; the pages
/// of the list are cut from them, and later pages come from MusicBrainz in its order. When no artist of a new search is
/// close to the text (not inline), it tries in turn: the other keyboard layout, the spelling suggestion of Wikipedia, names with one
/// typo per word. The first turn with a close artist wins; when none has one, the user sees what the text found.
/// </summary>
public sealed class ArtistSearch
{
    /// <summary>
    /// Five pages of the list: one request, and enough artists to find the one people mean among namesakes.
    /// </summary>
    public const int Window = 25;

    private readonly IMusicSearcherClient _music;
    private readonly ILogger<ArtistSearch>? _logger;

    public ArtistSearch(IMusicSearcherClient music, ILogger<ArtistSearch>? logger = null)
    {
        _music = music;
        _logger = logger;
    }

    /// <exception cref="MusicServiceUnavailableException">MusicBrainz did not answer the typed text, the other layout or the spelling, and Wikidata did not either.</exception>
    public async Task<ArtistSearchResult> SearchAsync(string text, int offset, int pageSize, ArtistSearchMode mode)
    {
        if (offset >= Window)
        {
            var later = (await _music.SearchArtistsByName(text, limit: pageSize, offset: offset)).ToList();
            return new ArtistSearchResult(later, text, ArtistSearchKind.Typed, later.Count == pageSize, Confident: null);
        }

        var artists = (await _music.SearchArtistsByName(text, limit: Window, offset: 0)).ToList();
        if (mode != ArtistSearchMode.Inline && offset == 0 && ArtistRanking.IsWeak(text, artists))
        {
            var turn = await OtherSpellingsAsync(text, pageSize);
            if (mode == ArtistSearchMode.NewSearch)
            {
                // Without the text: how often the turns help, for the thresholds.
                _logger?.LogInformation("Artist search: no artist close to the text, {Turn}", turn == null ? "no turn found one" : $"the turn {turn.Kind} found one");
            }
            if (turn != null)
            {
                return turn;
            }
        }

        return await PageAsync(text, artists, offset, pageSize, ArtistSearchKind.Typed, mode);
    }

    private async Task<ArtistSearchResult?> OtherSpellingsAsync(string text, int pageSize)
    {
        // A text typed on the wrong keyboard layout: "ьуефддшсф" is "metallica" (#94).
        var swapped = KeyboardLayout.Swap(text);
        if (swapped != text)
        {
            _logger?.LogDebug("Artist search [{Text}]: trying the other layout [{Swapped}]", text, swapped);
            var artists = (await _music.SearchArtistsByName(swapped, limit: Window, offset: 0)).ToList();
            if (!ArtistRanking.IsWeak(swapped, artists))
            {
                return await PageAsync(swapped, artists, 0, pageSize, ArtistSearchKind.OtherLayout, ArtistSearchMode.Page);
            }
        }

        // A typo: "metalika" is "metallica" for Wikipedia.
        var suggestion = await _music.SuggestSpelling(text);
        if (!string.IsNullOrWhiteSpace(suggestion) && ArtistRanking.Normalize(suggestion) != ArtistRanking.Normalize(text))
        {
            _logger?.LogDebug("Artist search [{Text}]: trying the spelling [{Suggestion}]", text, suggestion);
            var artists = (await _music.SearchArtistsByName(suggestion, limit: Window, offset: 0)).ToList();
            if (!ArtistRanking.IsWeak(suggestion, artists))
            {
                return await PageAsync(suggestion, artists, 0, pageSize, ArtistSearchKind.Spelling, ArtistSearchMode.Page);
            }
        }

        // Typos Wikipedia does not know, and Latin spellings of other scripts that are aliases: "Zemfirra" for Земфира.
        _logger?.LogDebug("Artist search [{Text}]: trying similar names", text);
        var similar = await _music.SearchArtistsBySimilarName(text, Window);
        if (!ArtistRanking.IsWeak(text, similar))
        {
            var result = await PageAsync(text, similar, 0, pageSize, ArtistSearchKind.Similar, ArtistSearchMode.Page);
            // One page: a page turn searches the typed text again.
            return result with { HasNextPage = false };
        }
        return null;
    }

    private async Task<ArtistSearchResult> PageAsync(string text, IReadOnlyList<MusicArtistBase> artists, int offset, int pageSize, ArtistSearchKind kind, ArtistSearchMode mode)
    {
        var mbids = artists.Select(artist => artist.MBID).OfType<string>().Where(mbid => mbid.Length > 0).ToList();
        var listeners = await _music.GetArtistListeners(mbids, cachedOnly: mode == ArtistSearchMode.Inline);
        var ordered = ArtistRanking.Order(text, artists, listeners);
        var page = ordered.Skip(offset).Take(pageSize).ToList();
        // A full window may go on at MusicBrainz.
        var hasNextPage = ordered.Count > offset + pageSize || (artists.Count == Window && offset + pageSize >= Window);
        var confident = mode == ArtistSearchMode.NewSearch && offset == 0 ? ArtistRanking.Confident(text, ordered, listeners) : null;
        return new ArtistSearchResult(page, text, kind, hasNextPage, confident);
    }
}
