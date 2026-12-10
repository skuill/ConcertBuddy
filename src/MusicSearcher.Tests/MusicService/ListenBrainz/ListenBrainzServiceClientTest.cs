using FakeItEasy;
using Microsoft.Extensions.Time.Testing;
using MusicSearcher.Model;
using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicService;
using MusicSearcher.MusicService.ListenBrainz;
using MusicSearcher.Tests.Http;
using Shouldly;
using System.Net;
using System.Text;

namespace MusicSearcher.Tests.MusicService.ListenBrainz;

public class ListenBrainzServiceClientTest
{
    private const string Mbid = "65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab";
    private const string Token = "test-token";

    private readonly FakeTimeProvider _time = new();

    [Fact]
    public async Task SearchTopTracks_Recordings_TenNamesEachOnceMostListenedFirstWithTheToken()
    {
        // Arrange: a shortened copy of a real answer (2026-12-10), the same song twice and a recording without a name.
        var names = new[] { "Nothing Else Matters", "Master of Puppets", "nothing else matters", "Enter Sandman", "", "One", "For Whom the Bell Tolls", "The Unforgiven", "Sad but True", "Fade to Black", "The Day That Never Comes", "Wherever I May Roam", "Fuel" };
        var handler = Answer(Recordings(names));

        // Act
        var result = await CreateClient(handler).SearchTopTracks(Artist(Mbid));

        // Assert
        result.Select(track => (track.MusicServiceType, track.TrackName, string.Join(",", track.ArtistsNames ?? Array.Empty<string>()), track.DownloadLink, track.TrackExternalLink))
            .ShouldBe(new[] { "Nothing Else Matters", "Master of Puppets", "Enter Sandman", "One", "For Whom the Bell Tolls", "The Unforgiven", "Sad but True", "Fade to Black", "The Day That Never Comes", "Wherever I May Roam" }
                .Select(name => (MusicServiceType.ListenBrainz, (string?)name, "Metallica", (string?)null, (string?)null)));
        handler.LastRequest!.RequestUri.ShouldBe(new Uri($"https://api.listenbrainz.org/1/popularity/top-recordings-for-artist/{Mbid}"));
        handler.LastRequest.Headers.Authorization!.ToString().ShouldBe($"Token {Token}");
    }

    [Fact]
    public async Task SearchTopTracks_TheSameArtistAgain_FromTheCacheForADay()
    {
        // Arrange
        var handler = Answer(Recordings("One"));
        var client = CreateClient(handler);

        // Act
        await client.SearchTopTracks(Artist(Mbid));
        _time.Advance(ListenBrainzServiceClient.CacheLifetime - TimeSpan.FromSeconds(1));
        var cached = await client.SearchTopTracks(Artist(Mbid.ToUpperInvariant()));
        _time.Advance(TimeSpan.FromSeconds(2));
        await client.SearchTopTracks(Artist(Mbid));

        // Assert
        cached.Select(track => track.TrackName).ShouldBe(new[] { "One" });
        handler.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task SearchTopTracks_CallerChangesTheList_TheCacheKeepsItsTracks()
    {
        // Arrange
        var client = CreateClient(Answer(Recordings("One", "Fuel")));

        // Act
        (await client.SearchTopTracks(Artist(Mbid))).Clear();
        var again = await client.SearchTopTracks(Artist(Mbid));

        // Assert
        again.Select(track => track.TrackName).ShouldBe(new[] { "One", "Fuel" });
    }

    [Fact]
    public async Task SearchTopTracks_UnknownArtist_EmptyAndCached()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(() => new HttpResponseMessage(HttpStatusCode.NotFound));
        var client = CreateClient(handler);

        // Act
        var first = await client.SearchTopTracks(Artist(Mbid));
        var second = await client.SearchTopTracks(Artist(Mbid));

        // Assert
        first.ShouldBeEmpty();
        second.ShouldBeEmpty();
        handler.Calls.ShouldBe(1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("../../1/user/x")]
    public async Task SearchTopTracks_NoMbid_EmptyWithoutRequest(string? mbid)
    {
        // Arrange
        var handler = Answer(Recordings("One"));

        // Act
        var result = await CreateClient(handler).SearchTopTracks(Artist(mbid));

        // Assert
        result.ShouldBeEmpty();
        handler.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task SearchTopTracks_Refused_ThrowsAndNotCached()
    {
        // Arrange: a wrong token gets 401.
        var handler = new FakeHttpMessageHandler(
            () => new HttpResponseMessage(HttpStatusCode.Unauthorized),
            () => Json(Recordings("One")));
        var client = CreateClient(handler);

        // Act
        var exception = await Should.ThrowAsync<HttpRequestException>(() => client.SearchTopTracks(Artist(Mbid)));
        var again = await client.SearchTopTracks(Artist(Mbid));

        // Assert
        exception.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        again.Select(track => track.TrackName).ShouldBe(new[] { "One" });
    }

    [Fact]
    public async Task SearchTopTracks_BrowserCheckPage_ThrowsAndNotCached()
    {
        // Arrange: against scrapers ListenBrainz answered .NET on Windows 200 with an HTML page (#100).
        var handler = new FakeHttpMessageHandler(
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<!DOCTYPE html><title>Verifying your browser</title>", Encoding.UTF8, "text/html") },
            () => Json(Recordings("One")));
        var client = CreateClient(handler);

        // Act
        var exception = await Should.ThrowAsync<HttpRequestException>(() => client.SearchTopTracks(Artist(Mbid)));
        var again = await client.SearchTopTracks(Artist(Mbid));

        // Assert
        exception.Message.ShouldBe("ListenBrainz answered text/html instead of JSON: a browser check page for bots?");
        again.Select(track => track.TrackName).ShouldBe(new[] { "One" });
    }

    [Fact]
    public async Task OtherSearches_NotImplemented_SoMusicSearcherClientSkipsTheService()
    {
        // Arrange
        var client = CreateClient(Answer("[]"));

        // Act, Assert
        await Should.ThrowAsync<NotImplementedException>(() => client.GetArtistByMBID(Mbid));
        await Should.ThrowAsync<NotImplementedException>(() => client.SearchArtistByName("Metallica"));
        await Should.ThrowAsync<NotImplementedException>(() => client.SearchArtistsByName("Metallica", 5, 0));
        await Should.ThrowAsync<NotImplementedException>(() => client.SearchTrack("Metallica", "One"));
        client.GetAvailableSearch().ShouldBe(AvailableSearchType.None);
    }

    private static string Recordings(params string[] names)
    {
        var items = names.Select((name, index) =>
            $$"""{"artist_mbids":["{{Mbid}}"],"artist_name":"Metallica","length":388760,"recording_mbid":"00000000-0000-0000-0000-{{index:D12}}","recording_name":"{{name}}","release_name":"Metallica","total_listen_count":{{1000 - index}},"total_user_count":{{100 - index}}}""");
        return $"[{string.Join(",", items)}]";
    }

    private static FakeHttpMessageHandler Answer(string json) => new(() => Json(json));

    private static HttpResponseMessage Json(string json)
    {
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private static MusicArtistBase Artist(string? mbid)
    {
        var artist = A.Fake<MusicArtistBase>();
        A.CallTo(() => artist.MBID).Returns(mbid);
        A.CallTo(() => artist.Name).Returns("Metallica");
        return artist;
    }

    private ListenBrainzServiceClient CreateClient(HttpMessageHandler handler) => new(new HttpClient(handler), Token, _time);
}
