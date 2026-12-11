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
    private const string OtherMbid = "c6dd9d7b-9fd7-4a6f-8f2f-1a4e7bb3b2a1";
    private const string UnknownMbid = "00000000-0000-0000-0000-000000000003";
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

    [Fact]
    public async Task GetArtistListeners_KnownAndUnknownArtists_ListenersOfTheKnownByTheAskedMbids()
    {
        // Arrange: the format of a real answer (2026-12-11); ListenBrainz answers nulls for an artist it does not know.
        var handler = Answer($$"""
            [{"artist_mbid":"{{Mbid}}","total_listen_count":40000000,"total_user_count":436672},
             {"artist_mbid":"{{OtherMbid}}","total_listen_count":120000,"total_user_count":10148},
             {"artist_mbid":"{{UnknownMbid}}","total_listen_count":null,"total_user_count":null}]
            """);

        // Act
        var result = await CreateClient(handler).GetArtistListeners(new[] { Mbid, OtherMbid.ToUpperInvariant(), UnknownMbid, Mbid }, cachedOnly: false, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(new Dictionary<string, long> { [Mbid] = 436672, [OtherMbid.ToUpperInvariant()] = 10148 }, ignoreOrder: true);
        handler.Calls.ShouldBe(1);
        handler.LastRequest!.Method.ShouldBe(HttpMethod.Post);
        handler.LastRequest.RequestUri.ShouldBe(new Uri("https://api.listenbrainz.org/1/popularity/artist"));
        handler.LastRequest.Headers.Authorization!.ToString().ShouldBe($"Token {Token}");
        handler.LastBody.ShouldBe($$"""{"artist_mbids":["{{Mbid}}","{{OtherMbid}}","{{UnknownMbid}}"]}""");
        // Not chunked: ListenBrainz answers a chunked body with 400.
        handler.LastContentLength.ShouldBe(handler.LastBody!.Length);
        handler.LastRequest.Content!.Headers.ContentType!.MediaType.ShouldBe("application/json");
    }

    [Fact]
    public async Task GetArtistListeners_TheSameArtistsAgain_FromTheCacheForADayTheUnknownToo()
    {
        // Arrange
        var handler = Answer($$"""[{"artist_mbid":"{{Mbid}}","total_user_count":436672},{"artist_mbid":"{{UnknownMbid}}","total_user_count":null}]""");
        var client = CreateClient(handler);
        await client.GetArtistListeners(new[] { Mbid, UnknownMbid }, cachedOnly: false, TestContext.Current.CancellationToken);

        // Act
        _time.Advance(ListenBrainzServiceClient.CacheLifetime - TimeSpan.FromSeconds(1));
        var cached = await client.GetArtistListeners(new[] { UnknownMbid, Mbid }, cachedOnly: false, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromSeconds(2));
        await client.GetArtistListeners(new[] { Mbid }, cachedOnly: false, TestContext.Current.CancellationToken);

        // Assert
        cached.ShouldBe(new Dictionary<string, long> { [Mbid] = 436672 });
        handler.Calls.ShouldBe(2);
        handler.LastBody.ShouldBe($$"""{"artist_mbids":["{{Mbid}}"]}""");
    }

    [Fact]
    public async Task GetArtistListeners_SomeCached_AsksOnlyTheOthers()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(
            () => Json($$"""[{"artist_mbid":"{{Mbid}}","total_user_count":436672}]"""),
            () => Json($$"""[{"artist_mbid":"{{OtherMbid}}","total_user_count":10148}]"""));
        var client = CreateClient(handler);
        await client.GetArtistListeners(new[] { Mbid }, cachedOnly: false, TestContext.Current.CancellationToken);

        // Act
        var result = await client.GetArtistListeners(new[] { Mbid, OtherMbid }, cachedOnly: false, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(new Dictionary<string, long> { [Mbid] = 436672, [OtherMbid] = 10148 }, ignoreOrder: true);
        handler.LastBody.ShouldBe($$"""{"artist_mbids":["{{OtherMbid}}"]}""");
    }

    [Fact]
    public async Task GetArtistListeners_CachedOnly_WhatIsInTheCacheWithoutRequest()
    {
        // Arrange: the inline search asks no service (#49).
        var handler = Answer($$"""[{"artist_mbid":"{{Mbid}}","total_user_count":436672}]""");
        var client = CreateClient(handler);
        await client.GetArtistListeners(new[] { Mbid }, cachedOnly: false, TestContext.Current.CancellationToken);

        // Act
        var result = await client.GetArtistListeners(new[] { Mbid, OtherMbid }, cachedOnly: true, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(new Dictionary<string, long> { [Mbid] = 436672 });
        handler.Calls.ShouldBe(1);
    }

    [Theory]
    [InlineData]
    [InlineData("")]
    [InlineData("not an mbid", "x")]
    public async Task GetArtistListeners_NoMbid_EmptyWithoutRequest(params string[] mbids)
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(() => throw new InvalidOperationException("No request expected"));

        // Act
        var result = await CreateClient(handler).GetArtistListeners(mbids, cachedOnly: false, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeEmpty();
        handler.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task GetArtistListeners_BrowserCheckPage_ThrowsAndNotCached()
    {
        // Arrange: ListenBrainz shows a page for browsers to some clients (seen from Windows, #100).
        var handler = new FakeHttpMessageHandler(
            () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>Verifying your browser</html>", Encoding.UTF8, "text/html") },
            () => Json($$"""[{"artist_mbid":"{{Mbid}}","total_user_count":436672}]"""));
        var client = CreateClient(handler);

        // Act
        var exception = await Should.ThrowAsync<HttpRequestException>(() => client.GetArtistListeners(new[] { Mbid }, cachedOnly: false, TestContext.Current.CancellationToken));
        var again = await client.GetArtistListeners(new[] { Mbid }, cachedOnly: false, TestContext.Current.CancellationToken);

        // Assert
        exception.Message.ShouldStartWith("ListenBrainz answered text/html instead of JSON");
        again.ShouldBe(new Dictionary<string, long> { [Mbid] = 436672 });
    }

    [Fact]
    public async Task GetArtistListeners_Refused_Throws()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(() => new HttpResponseMessage(HttpStatusCode.Unauthorized));

        // Act, Assert
        (await Should.ThrowAsync<HttpRequestException>(() => CreateClient(handler).GetArtistListeners(new[] { Mbid }, cachedOnly: false, TestContext.Current.CancellationToken)))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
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
