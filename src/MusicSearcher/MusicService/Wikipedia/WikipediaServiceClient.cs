using Microsoft.Extensions.Caching.Memory;
using MusicSearcher.Caching;
using MusicSearcher.Model;
using MusicSearcher.Model.Abstract;
using MusicSearcher.Model.Wikipedia;
using MusicSearcher.MusicService.Abstract;

namespace MusicSearcher.MusicService.Wikipedia;

/// <summary>
/// Wikipedia and Wikidata in place of Last.fm (#100). By the MBID: the Wikidata item with that MusicBrainz artist ID,
/// its name and short description, and the lead of its Wikipedia article (<see cref="WikimediaApi.ArticleLanguages"/>).
/// By a name, when MusicBrainz is busy: the Wikidata items that have a MusicBrainz artist ID. For a search that finds no
/// close artist: the spelling suggestion of the Wikipedia search (#49).
/// </summary>
public sealed class WikipediaServiceClient : IMusicServiceClient, ISpellingSuggestionSource, IDisposable
{
    /// <summary>
    /// The whole wait for one artist or one search, retries included: the card waits for it after MusicBrainz.
    /// </summary>
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Articles change seldom: an artist is asked once a day, also when it has no item or no article.
    /// </summary>
    internal static readonly TimeSpan CacheLifetime = TimeSpan.FromDays(1);

    private const int CacheSize = 1024;

    private readonly IWikimediaApi _api;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _timeout;
    private readonly MemoryCache _cache;

    public WikipediaServiceClient(IWikimediaApi api, TimeProvider? timeProvider = null, TimeSpan? timeout = null)
    {
        _api = api;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _timeout = timeout ?? DefaultTimeout;
        _cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = CacheSize, Clock = new TimeProviderClock(_timeProvider) });
    }

    public MusicServiceType MusicServiceType => MusicServiceType.Wikipedia;

    public AvailableSearchType GetAvailableSearch() => AvailableSearchType.MBID;

    /// <inheritdoc />
    /// <remarks>Null when Wikidata has no item with this MBID.</remarks>
    public async Task<MusicArtistBase?> GetArtistByMBID(string mbid)
    {
        // An MBID is a GUID; anything else would also change the search query.
        if (!Guid.TryParse(mbid, out _))
        {
            return null;
        }

        if (_cache.TryGetValue(mbid, out WikipediaMusicArtist? cached))
        {
            return cached;
        }

        var artist = await WithinTimeoutAsync($"the artist [{mbid}]", async cancellationToken =>
        {
            var ids = await _api.SearchEntitiesAsync($"haswbstatement:{WikimediaApi.MusicBrainzArtistId}={mbid}", 1, 0, cancellationToken);
            var entity = (await _api.GetEntitiesAsync(ids, withMbid: false, cancellationToken)).FirstOrDefault();
            if (entity == null)
            {
                return null;
            }

            var language = WikimediaApi.ArticleLanguages.FirstOrDefault(entity.Articles.ContainsKey);
            var article = language == null ? null : await _api.GetArticleAsync(language, entity.Articles[language], cancellationToken);
            return new WikipediaMusicArtist(mbid, entity, article);
        });

        _cache.Set(mbid, artist, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = CacheLifetime });
        return artist;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Only the items with a MusicBrainz artist ID and a name: the card, the setlists and the buttons go by MBID. The
    /// search of Wikidata pages from 0 like MusicBrainz.
    /// </remarks>
    public async Task<IReadOnlyList<MusicArtistBase>> SearchArtistsByName(string name, int limit, int offset)
    {
        return await WithinTimeoutAsync("the artist search", async cancellationToken =>
        {
            var ids = await _api.SearchEntitiesAsync($"{name} haswbstatement:{WikimediaApi.MusicBrainzArtistId}", limit, offset, cancellationToken);
            var entities = await _api.GetEntitiesAsync(ids, withMbid: true, cancellationToken);
            return entities
                .Where(entity => !string.IsNullOrWhiteSpace(entity.Mbid) && !string.IsNullOrWhiteSpace(entity.Label))
                .Select(entity => new WikipediaMusicArtist(entity.Mbid!, entity, article: null))
                .ToList<MusicArtistBase>();
        });
    }

    /// <inheritdoc />
    /// <remarks>Null also when the suggestion is the text itself in another case.</remarks>
    public async Task<string?> SuggestSpelling(string text)
    {
        var key = "suggestion:" + text;
        if (_cache.TryGetValue(key, out string? cached))
        {
            return cached;
        }

        var suggestion = await WithinTimeoutAsync("the spelling suggestion", cancellationToken => _api.SuggestSpellingAsync(text, cancellationToken));
        if (string.Equals(suggestion, text, StringComparison.OrdinalIgnoreCase))
        {
            suggestion = null;
        }

        _cache.Set(key, suggestion, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = CacheLifetime });
        return suggestion;
    }

    public Task<MusicArtistBase> SearchArtistByName(string name)
    {
        throw new NotImplementedException();
    }

    public Task<MusicTrackBase?> SearchTrack(string artistName, string trackName)
    {
        throw new NotImplementedException();
    }

    public Task<List<MusicTrackBase>> SearchTopTracks(MusicArtistBase artist)
    {
        throw new NotImplementedException();
    }

    public void Dispose()
    {
        _cache.Dispose();
    }

    private async Task<T> WithinTimeoutAsync<T>(string what, Func<CancellationToken, Task<T>> call)
    {
        using var timeout = new CancellationTokenSource(_timeout, _timeProvider);
        try
        {
            return await call(timeout.Token);
        }
        catch (OperationCanceledException exception) when (timeout.IsCancellationRequested)
        {
            throw new TimeoutException($"Wikipedia did not answer {what} in {_timeout.TotalSeconds} s.", exception);
        }
    }
}
