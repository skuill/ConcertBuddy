using Microsoft.Extensions.Caching.Memory;
using MusicSearcher.Caching;
using MusicSearcher.Model;
using MusicSearcher.Model.Abstract;
using MusicSearcher.Model.ListenBrainz;
using MusicSearcher.MusicService.Abstract;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MusicSearcher.MusicService.ListenBrainz;

/// <summary>
/// The top tracks of an artist by its MBID from the open listening data of ListenBrainz (#100), in place of Last.fm, and
/// the listeners of artists, which order artists with the same name in the search (#49). The top tracks need the token of
/// a ListenBrainz account, free with a MusicBrainz account; it is sent with every call.
/// </summary>
public sealed class ListenBrainzServiceClient : IMusicServiceClient, IArtistListenersSource, IDisposable
{
    public const string ApiAddress = "https://api.listenbrainz.org/1/popularity/top-recordings-for-artist/";

    public const string ArtistPopularityAddress = "https://api.listenbrainz.org/1/popularity/artist";

    /// <summary>
    /// Listeners of an artist ListenBrainz does not know: kept in the cache too, so it is not asked again that day.
    /// </summary>
    private const long UnknownListeners = -1;

    private const int ListenersCacheSize = 10_000;

    internal const int TopTracksLimit = 10;

    /// <summary>
    /// The popularity changes slowly, and the answer is big (Metallica: 2,232 recordings, 200 KB gzip): an artist is
    /// asked once a day.
    /// </summary>
    internal static readonly TimeSpan CacheLifetime = TimeSpan.FromDays(1);

    private const int CacheSize = 1024;

    private readonly HttpClient _httpClient;
    private readonly string _token;
    private readonly MemoryCache _cache;
    private readonly MemoryCache _listeners;

    public ListenBrainzServiceClient(HttpClient httpClient, string token, TimeProvider? timeProvider = null)
    {
        _httpClient = httpClient;
        _token = token;
        var clock = new TimeProviderClock(timeProvider ?? TimeProvider.System);
        _cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = CacheSize, Clock = clock });
        _listeners = new MemoryCache(new MemoryCacheOptions { SizeLimit = ListenersCacheSize, Clock = clock });
    }

    public MusicServiceType MusicServiceType => MusicServiceType.ListenBrainz;

    public AvailableSearchType GetAvailableSearch() => AvailableSearchType.None;

    /// <summary>
    /// The ten most listened recordings, most first, each name once: an empty list when ListenBrainz does not know the
    /// artist or the artist has no MBID.
    /// </summary>
    public async Task<List<MusicTrackBase>> SearchTopTracks(MusicArtistBase artist)
    {
        // An MBID is a GUID; anything else would change the request path.
        if (!Guid.TryParse(artist.MBID, out var mbid))
        {
            return new List<MusicTrackBase>();
        }

        var key = mbid.ToString("D");
        if (!_cache.TryGetValue(key, out List<MusicTrackBase>? tracks) || tracks == null)
        {
            tracks = await GetTopTracksAsync(key);
            _cache.Set(key, tracks, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = CacheLifetime });
        }

        // A copy: the caller may change its list.
        return tracks.ToList();
    }

    /// <inheritdoc />
    /// <remarks>
    /// The listeners change slowly: an artist is asked once a day (<see cref="CacheLifetime"/>), and all the artists
    /// not in the cache in one call. Anything but an MBID is left out.
    /// </remarks>
    public async Task<IReadOnlyDictionary<string, long>> GetArtistListeners(IReadOnlyCollection<string> mbids, bool cachedOnly, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, long>();
        var missing = new Dictionary<string, List<string>>();
        foreach (var mbid in mbids.Distinct())
        {
            if (!Guid.TryParse(mbid, out var guid))
            {
                continue;
            }

            var key = guid.ToString("D");
            if (_listeners.TryGetValue(key, out long listeners))
            {
                if (listeners != UnknownListeners)
                {
                    result[mbid] = listeners;
                }
            }
            else
            {
                (missing.TryGetValue(key, out var asked) ? asked : missing[key] = new List<string>()).Add(mbid);
            }
        }

        if (cachedOnly || missing.Count == 0)
        {
            return result;
        }

        var answer = await GetArtistListenersAsync(missing.Keys.ToList(), cancellationToken);
        foreach (var (key, asked) in missing)
        {
            var listeners = answer.TryGetValue(key, out var count) ? count : UnknownListeners;
            _listeners.Set(key, listeners, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = CacheLifetime });
            if (listeners != UnknownListeners)
            {
                asked.ForEach(mbid => result[mbid] = listeners);
            }
        }
        return result;
    }

    public Task<MusicArtistBase?> GetArtistByMBID(string mbid)
    {
        throw new NotImplementedException();
    }

    public Task<MusicArtistBase> SearchArtistByName(string name)
    {
        throw new NotImplementedException();
    }

    public Task<IReadOnlyList<MusicArtistBase>> SearchArtistsByName(string name, int limit, int offset)
    {
        throw new NotImplementedException();
    }

    public Task<MusicTrackBase?> SearchTrack(string artistName, string trackName)
    {
        throw new NotImplementedException();
    }

    public void Dispose()
    {
        _cache.Dispose();
        _listeners.Dispose();
    }

    /// <summary>
    /// <c>total_user_count</c> of each artist ListenBrainz knows; it answers null counts for the others.
    /// </summary>
    private async Task<Dictionary<string, long>> GetArtistListenersAsync(IReadOnlyList<string> mbids, CancellationToken cancellationToken)
    {
        // A string, not JsonContent: JsonContent streams the body chunked, and ListenBrainz answers a chunked body with
        // 400 "The browser (or proxy) sent a request that this server could not understand" (checked 2026-12-11).
        using var request = new HttpRequestMessage(HttpMethod.Post, ArtistPopularityAddress)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { artist_mbids = mbids }), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Token", _token);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        EnsureJson(response);

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var result = new Dictionary<string, long>();
        foreach (var artist in json.RootElement.EnumerateArray())
        {
            if (artist.TryGetProperty("artist_mbid", out var mbid) && Guid.TryParse(mbid.GetString(), out var guid)
                && artist.TryGetProperty("total_user_count", out var count) && count.ValueKind == JsonValueKind.Number)
            {
                result[guid.ToString("D")] = count.GetInt64();
            }
        }
        return result;
    }

    /// <summary>
    /// Against scrapers ListenBrainz may answer 200 with a "Verifying your browser" page (seen for .NET on Windows in #100).
    /// </summary>
    private static void EnsureJson(HttpResponseMessage response)
    {
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType != "application/json")
        {
            throw new HttpRequestException($"ListenBrainz answered {mediaType ?? "no content type"} instead of JSON: a browser check page for bots?");
        }
    }

    private async Task<List<MusicTrackBase>> GetTopTracksAsync(string mbid)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, ApiAddress + mbid);
        request.Headers.Authorization = new AuthenticationHeaderValue("Token", _token);
        using var response = await _httpClient.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new List<MusicTrackBase>();
        }
        response.EnsureSuccessStatusCode();
        EnsureJson(response);

        await using var stream = await response.Content.ReadAsStreamAsync();
        using var json = await JsonDocument.ParseAsync(stream);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<MusicTrackBase>();
        foreach (var recording in json.RootElement.EnumerateArray())
        {
            var name = recording.TryGetProperty("recording_name", out var value) ? value.GetString()?.Trim() : null;
            // The same song often has several recordings (album, single, remaster): each name once.
            if (string.IsNullOrEmpty(name) || !names.Add(name))
            {
                continue;
            }

            var artistName = recording.TryGetProperty("artist_name", out var artist) ? artist.GetString() : null;
            result.Add(new ListenBrainzMusicTrack(name, artistName));
            if (result.Count == TopTracksLimit)
            {
                break;
            }
        }
        return result;
    }
}
