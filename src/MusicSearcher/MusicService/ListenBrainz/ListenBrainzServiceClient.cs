using Microsoft.Extensions.Caching.Memory;
using MusicSearcher.Caching;
using MusicSearcher.Model;
using MusicSearcher.Model.Abstract;
using MusicSearcher.Model.ListenBrainz;
using MusicSearcher.MusicService.Abstract;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace MusicSearcher.MusicService.ListenBrainz;

/// <summary>
/// The top tracks of an artist by its MBID from the open listening data of ListenBrainz (#100), in place of Last.fm.
/// The endpoint needs the token of a ListenBrainz account, free with a MusicBrainz account.
/// </summary>
public sealed class ListenBrainzServiceClient : IMusicServiceClient, IDisposable
{
    public const string ApiAddress = "https://api.listenbrainz.org/1/popularity/top-recordings-for-artist/";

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

    public ListenBrainzServiceClient(HttpClient httpClient, string token, TimeProvider? timeProvider = null)
    {
        _httpClient = httpClient;
        _token = token;
        _cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = CacheSize, Clock = new TimeProviderClock(timeProvider ?? TimeProvider.System) });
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
        // Against scrapers ListenBrainz may answer 200 with a "Verifying your browser" page (seen for .NET on Windows in #100).
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType != "application/json")
        {
            throw new HttpRequestException($"ListenBrainz answered {mediaType ?? "no content type"} instead of JSON: a browser check page for bots?");
        }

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
