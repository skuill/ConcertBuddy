using FakeItEasy;
using Hqub.MusicBrainz;
using LyricsScraperNET;
using LyricsScraperNET.Models.Requests;
using LyricsScraperNET.Models.Responses;
using Microsoft.Extensions.Logging;
using MusicSearcher.Model;
using MusicSearcher.Model.Abstract;
using MusicSearcher.Model.Wikipedia;
using MusicSearcher.MusicService;
using MusicSearcher.MusicService.Abstract;
using MusicSearcher.MusicService.SetlistFm;
using MusicSearcher.MusicService.Wikipedia;
using MusicSearcher.Tests.Http;
using Shouldly;
using System.Net;

namespace MusicSearcher.Tests;

public class MusicSearcherClientTest
{
    private const string Artist = "Metallica";
    private const string Song = "One";
    private const string Mbid = "65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab";

    private readonly ILyricsScraperClient _lyricsClient = A.Fake<ILyricsScraperClient>();
    private readonly ISetlistFmServiceClient _setlistClient = A.Fake<ISetlistFmServiceClient>();
    private readonly ILogger<MusicSearcherClient> _logger = A.Fake<ILogger<MusicSearcherClient>>();

    [Fact]
    public async Task SearchTrack_TwoServices_CombinesTheirResults()
    {
        // Arrange
        var yandex = CreateService(CreateTrack(MusicServiceType.Yandex, "One", downloadLink: "https://audio"));
        var other = CreateService(CreateTrack(MusicServiceType.MusicBrainz, "One (Live)", externalLink: "https://musicbrainz.org"));
        var client = CreateClient(yandex, other);

        // Act
        var result = (MusicTrack)await client.SearchTrack(Artist, Song);

        // Assert
        result.Count().ShouldBe(2);
        result.TrackName.ShouldBe("One");
        result.DownloadLink.ShouldBe("https://audio");
        result.TrackExternalLink.ShouldBe("https://musicbrainz.org");
        A.CallTo(() => yandex.SearchTrack(Artist, Song)).MustHaveHappenedOnceExactly();
        A.CallTo(() => other.SearchTrack(Artist, Song)).MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task SearchTrack_ServiceHasNoTrack_EmptyAndInformationNotError()
    {
        // Arrange: a stage solo like "Joe Hahn Solo" is no track of a music service.
        var service = A.Fake<IMusicServiceClient>();
        A.CallTo(() => service.SearchTrack(A<string>._, A<string>._)).Returns((MusicTrackBase?)null);
        var client = CreateClient(service);

        // Act
        var result = (MusicTrack)await client.SearchTrack("Linkin Park", "Joe Hahn Solo");

        // Assert
        result.ShouldBeEmpty();
        result.DownloadLink.ShouldBeNull();
        AssertLogged(LogLevel.Information, 1, "Music service [");
        AssertLogged(LogLevel.Error, 0);
    }

    [Fact]
    public async Task SearchTrack_FirstServiceHasNoTrack_AsksTheNextOne()
    {
        // Arrange
        var empty = A.Fake<IMusicServiceClient>();
        A.CallTo(() => empty.SearchTrack(A<string>._, A<string>._)).Returns((MusicTrackBase?)null);
        var working = CreateService(CreateTrack(MusicServiceType.Yandex, "One", downloadLink: "https://audio"));
        var client = CreateClient(empty, working);

        // Act
        var result = (MusicTrack)await client.SearchTrack(Artist, Song);

        // Assert
        result.Count().ShouldBe(1);
        result.DownloadLink.ShouldBe("https://audio");
    }

    [Fact]
    public async Task SearchTrack_ServiceFails_UsesOtherServices()
    {
        // Arrange
        var failing = A.Fake<IMusicServiceClient>();
        A.CallTo(() => failing.SearchTrack(A<string>._, A<string>._)).ThrowsAsync(new InvalidOperationException("Service is down"));
        var notImplemented = A.Fake<IMusicServiceClient>();
        A.CallTo(() => notImplemented.SearchTrack(A<string>._, A<string>._)).ThrowsAsync(new NotImplementedException());
        var working = CreateService(CreateTrack(MusicServiceType.Yandex, "One"));
        var client = CreateClient(failing, notImplemented, working);

        // Act
        var result = (MusicTrack)await client.SearchTrack(Artist, Song);

        // Assert
        result.Count().ShouldBe(1);
        result.TrackName.ShouldBe("One");
        AssertLogged(LogLevel.Error, 1, "Can't get track from music service");
    }

    [Fact]
    public async Task SearchLyric_Found_ReturnsLyricAndSendsArtistAndSong()
    {
        // Arrange
        A.CallTo(() => _lyricsClient.SearchLyricAsync(A<SearchRequest>._, A<CancellationToken>._))
            .Returns(LyricsScraperModelFactory.SearchResult(SearchResultCode.Found, "Lyric text"));
        var client = CreateClient();

        // Act
        var result = await client.SearchLyric(Artist, Song);

        // Assert
        result.ShouldBeEquivalentTo(new MusicLyric { IsSuccessSearchResult = true, LyricText = "Lyric text" });
        A.CallTo(() => _lyricsClient.SearchLyricAsync(
            A<SearchRequest>.That.Matches(x => x is ArtistAndSongSearchRequest && ((ArtistAndSongSearchRequest)x).Artist == Artist && ((ArtistAndSongSearchRequest)x).Song == Song),
            A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task SearchLyric_NotFound_IsNotSuccess()
    {
        // Arrange
        A.CallTo(() => _lyricsClient.SearchLyricAsync(A<SearchRequest>._, A<CancellationToken>._))
            .Returns(LyricsScraperModelFactory.SearchResult(SearchResultCode.NotFound));
        var client = CreateClient();

        // Act
        var result = await client.SearchLyric(Artist, Song);

        // Assert
        result.IsSuccessSearchResult.ShouldBeFalse();
    }

    [Fact]
    public async Task SearchLyric_NoResult_IsNotSuccess()
    {
        // Arrange
        A.CallTo(() => _lyricsClient.SearchLyricAsync(A<SearchRequest>._, A<CancellationToken>._))
            .Returns(Task.FromResult<SearchResult>(null!));
        var client = CreateClient();

        // Act
        var result = await client.SearchLyric(Artist, Song);

        // Assert
        result.ShouldBeEquivalentTo(MusicLyric.Empty());
    }

    [Fact]
    public async Task SearchArtistSetlists_Page_ReturnsResultOfSetlistClient()
    {
        // Arrange
        var setlists = new MusicSetlists { Total = 851, Page = 2 };
        A.CallTo(() => _setlistClient.SearchArtistSetlists(Mbid, 2)).Returns(setlists);
        var client = CreateClient();

        // Act
        var result = await client.SearchArtistSetlists(Mbid, 2);

        // Assert
        result.ShouldBeSameAs(setlists);
        A.CallTo(() => _setlistClient.SearchArtistSetlists(Mbid, 2)).MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task SearchSetlist_Id_ReturnsResultOfSetlistClient()
    {
        // Arrange
        var setlist = new MusicSetlist { Id = "4b48efd6" };
        A.CallTo(() => _setlistClient.SearchSetlist("4b48efd6")).Returns(setlist);
        var client = CreateClient();

        // Act
        var result = await client.SearchSetlist("4b48efd6");

        // Assert
        result.ShouldBeSameAs(setlist);
        A.CallTo(() => _setlistClient.SearchSetlist("4b48efd6")).MustHaveHappenedOnceExactly();
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task SearchArtistsByName_MusicBrainzFails_Unavailable(HttpStatusCode status)
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(() => new HttpResponseMessage(status));
        var client = CreateClient(handler);

        // Act
        var exception = await Should.ThrowAsync<MusicServiceUnavailableException>(() => client.SearchArtistsByName(UniqueName()));

        // Assert
        exception.Service.ShouldBe("MusicBrainz");
        // Without Wikipedia: MusicBrainz, then MusicBrainz once more.
        handler.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task SearchArtistsByName_NetworkError_Unavailable()
    {
        // Arrange
        var client = CreateClient(new FakeHttpMessageHandler(() => throw new HttpRequestException("Connection reset")));

        // Act
        var exception = await Should.ThrowAsync<MusicServiceUnavailableException>(() => client.SearchArtistsByName(UniqueName()));

        // Assert
        exception.InnerException.ShouldBeOfType<HttpRequestException>();
    }

    [Fact]
    public async Task SearchArtistsByName_SameNameAgain_FromTheCacheWithoutARequest()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(SearchAnswer);
        var client = CreateClient(handler);
        var first = await client.SearchArtistsByName(Artist);

        // Act
        var second = await client.SearchArtistsByName(Artist);

        // Assert
        handler.Calls.ShouldBe(1);
        first.Select(x => (x.MBID, x.Name)).ShouldBe(new (string?, string?)[] { (Mbid, Artist) });
        second.Select(x => (x.MBID, x.Name)).ShouldBe(new (string?, string?)[] { (Mbid, Artist) });
    }

    [Fact]
    public async Task SearchArtistsByName_BusyThenAgain_TheBusyAnswerIsNotCached()
    {
        // Arrange: both turns of the first search are busy.
        var busy = () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        var handler = new FakeHttpMessageHandler(busy, busy, SearchAnswer);
        var client = CreateClient(handler);
        await Should.ThrowAsync<MusicServiceUnavailableException>(() => client.SearchArtistsByName(Artist));

        // Act
        var result = await client.SearchArtistsByName(Artist);

        // Assert
        handler.Calls.ShouldBe(3);
        result.Select(x => (x.MBID, x.Name)).ShouldBe(new (string?, string?)[] { (Mbid, Artist) });
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SearchArtistsByName_EmptyName_EmptyWithoutRequest(string name)
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(() => throw new InvalidOperationException("No request expected"));
        var client = CreateClient(handler);

        // Act
        var result = await client.SearchArtistsByName(name);

        // Assert
        result.ShouldBeEmpty();
        handler.Calls.ShouldBe(0);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task SearchArtistByMBID_MusicBrainzHasNoSuchArtist_EmptyArtist(HttpStatusCode status)
    {
        // Arrange
        var client = CreateClient(new FakeHttpMessageHandler(() => new HttpResponseMessage(status)));

        // Act
        var result = await client.SearchArtistByMBID(Guid.NewGuid().ToString());

        // Assert
        result.Name.ShouldBeNull();
    }

    [Fact]
    public async Task SearchArtistByMBID_MusicBrainzFails_Unavailable()
    {
        // Arrange
        var client = CreateClient(new FakeHttpMessageHandler(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));

        // Act
        var exception = await Should.ThrowAsync<MusicServiceUnavailableException>(() => client.SearchArtistByMBID(Guid.NewGuid().ToString()));

        // Assert
        exception.Service.ShouldBe("MusicBrainz");
    }

    [Fact]
    public async Task SearchArtistsByName_MusicBrainzBusy_ArtistsOfWikidataThatHaveAnMbid()
    {
        // Arrange
        var wikipedia = CreateWikipedia();
        A.CallTo(() => wikipedia.SearchArtistsByName(Artist, 5, 10)).Returns(new MusicArtistBase[]
        {
            WikipediaArtist(Artist, Mbid),
            WikipediaArtist("Metallica Tribute", mbid: null),
        });
        var client = CreateClient(Busy(), wikipedia);

        // Act
        var result = (await client.SearchArtistsByName(Artist, limit: 5, offset: 10)).ToList();

        // Assert
        result.Select(x => (x.MBID, x.Name)).ShouldBe(new (string?, string?)[] { (Mbid, Artist) });
        result[0].IsMusicArtistExist(MusicServiceType.MusicBrainz).ShouldBeFalse();
        result[0].IsMusicArtistExist(MusicServiceType.Wikipedia).ShouldBeTrue();
        A.CallTo(() => wikipedia.SearchArtistsByName(Artist, 5, 10)).MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task SearchArtistsByName_MusicBrainzAnswers_WikidataIsNotAsked()
    {
        // Arrange
        var wikipedia = CreateWikipedia();
        var client = CreateClient(new FakeHttpMessageHandler(SearchAnswer), wikipedia);

        // Act
        var result = (await client.SearchArtistsByName(Artist)).ToList();

        // Assert
        result[0].IsMusicArtistExist(MusicServiceType.MusicBrainz).ShouldBeTrue();
        A.CallTo(() => wikipedia.SearchArtistsByName(A<string>._, A<int>._, A<int>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task SearchArtistsByName_MusicBrainzAndWikidataBusy_Unavailable()
    {
        // Arrange
        var wikipedia = CreateWikipedia();
        A.CallTo(() => wikipedia.SearchArtistsByName(Artist, 5, 0)).ThrowsAsync(new TimeoutException());
        var musicBrainz = Busy();
        var client = CreateClient(musicBrainz, wikipedia);

        // Act
        var exception = await Should.ThrowAsync<MusicServiceUnavailableException>(() => client.SearchArtistsByName(Artist));

        // Assert: MusicBrainz, Wikidata, MusicBrainz once more.
        exception.Service.ShouldBe("MusicBrainz");
        musicBrainz.Calls.ShouldBe(2);
        A.CallTo(() => wikipedia.SearchArtistsByName(Artist, 5, 0)).MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task SearchArtistsByName_MusicBrainzBusyAndWikidataFails_MusicBrainzAgainFindsTheArtists()
    {
        // Arrange
        var wikipedia = CreateWikipedia();
        A.CallTo(() => wikipedia.SearchArtistsByName(Artist, 5, 0)).ThrowsAsync(new TimeoutException());
        var musicBrainz = new FakeHttpMessageHandler(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable), SearchAnswer);
        var client = CreateClient(musicBrainz, wikipedia);

        // Act
        var result = (await client.SearchArtistsByName(Artist)).ToList();

        // Assert
        result.Select(x => (x.MBID, x.Name)).ShouldBe(new (string?, string?)[] { (Mbid, Artist) });
        result[0].IsMusicArtistExist(MusicServiceType.MusicBrainz).ShouldBeTrue();
        musicBrainz.Calls.ShouldBe(2);
        A.CallTo(() => wikipedia.SearchArtistsByName(Artist, 5, 0)).MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task SearchArtistByMBID_MusicBrainzBusyAndWikipediaFails_MusicBrainzAgainGivesTheFullCardAndCachesIt()
    {
        // Arrange: Wikipedia fails both for the card and for the biography afterwards.
        var wikipedia = CreateWikipedia();
        A.CallTo(() => wikipedia.GetArtistByMBID(Mbid)).ThrowsAsync(new TimeoutException("Wikipedia did not answer"));
        var musicBrainz = new FakeHttpMessageHandler(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable), ArtistAnswer);
        var client = CreateClient(musicBrainz, wikipedia);

        // Act
        var first = await client.SearchArtistByMBID(Mbid);
        var second = await client.SearchArtistByMBID(Mbid);

        // Assert
        foreach (var result in new[] { first, second })
        {
            (result.Name, result.MBID, result.Country).ShouldBe((Artist, Mbid, "US"));
            result.IsMusicArtistExist(MusicServiceType.MusicBrainz).ShouldBeTrue();
        }
        musicBrainz.Calls.ShouldBe(2);
        A.CallTo(() => wikipedia.GetArtistByMBID(Mbid)).MustHaveHappenedTwiceExactly();
    }

    [Fact]
    public async Task SearchArtistsByName_MusicBrainzBusyAndWikidataHasNoArtistWithAnMbid_UnavailableNotNothingFound()
    {
        // Arrange
        var wikipedia = CreateWikipedia();
        A.CallTo(() => wikipedia.SearchArtistsByName(Artist, 5, 0)).Returns(new MusicArtistBase[] { WikipediaArtist("Metallica Tribute", mbid: null) });
        var client = CreateClient(Busy(), wikipedia);

        // Act, Assert
        await Should.ThrowAsync<MusicServiceUnavailableException>(() => client.SearchArtistsByName(Artist));
    }

    [Fact]
    public async Task SearchArtistByMBID_MusicBrainzBusy_CardOfWikipediaNotCached()
    {
        // Arrange
        var wikipedia = CreateWikipedia();
        A.CallTo(() => wikipedia.GetArtistByMBID(Mbid)).Returns(WikipediaArtist(Artist, Mbid, new Uri("https://en.wikipedia.org/wiki/Metallica")));
        var musicBrainz = Busy();
        var client = CreateClient(musicBrainz, wikipedia);

        // Act
        var first = await client.SearchArtistByMBID(Mbid);
        var second = await client.SearchArtistByMBID(Mbid);

        // Assert
        foreach (var result in new[] { first, second })
        {
            (result.Name, result.MBID, result.ExternalUrl).ShouldBe((Artist, Mbid, new Uri("https://en.wikipedia.org/wiki/Metallica")));
            result.IsMusicArtistExist(MusicServiceType.MusicBrainz).ShouldBeFalse();
        }
        // Not cached: the second tap asks MusicBrainz again.
        musicBrainz.Calls.ShouldBe(2);
        A.CallTo(() => wikipedia.GetArtistByMBID(Mbid)).MustHaveHappenedTwiceExactly();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SearchArtistByMBID_MusicBrainzBusyAndWikipediaDoesNotHelp_Unavailable(bool wikipediaFails)
    {
        // Arrange
        var wikipedia = CreateWikipedia();
        var call = A.CallTo(() => wikipedia.GetArtistByMBID(Mbid));
        if (wikipediaFails)
        {
            call.ThrowsAsync(new TimeoutException("Wikipedia did not answer"));
        }
        else
        {
            call.Returns((MusicArtistBase?)null);
        }
        var musicBrainz = Busy();
        var client = CreateClient(musicBrainz, wikipedia);

        // Act
        var exception = await Should.ThrowAsync<MusicServiceUnavailableException>(() => client.SearchArtistByMBID(Mbid));

        // Assert: MusicBrainz, Wikipedia, MusicBrainz once more.
        exception.Service.ShouldBe("MusicBrainz");
        musicBrainz.Calls.ShouldBe(2);
        A.CallTo(() => wikipedia.GetArtistByMBID(Mbid)).MustHaveHappenedOnceExactly();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SearchArtistByMBID_MusicBrainzAnswers_WikipediaAddsTheArticleOrNothingWithoutWarning(bool hasItem)
    {
        // Arrange
        var url = new Uri("https://en.wikipedia.org/wiki/Metallica");
        var wikipedia = CreateWikipedia();
        A.CallTo(() => wikipedia.GetArtistByMBID(Mbid)).Returns(hasItem ? WikipediaArtist(Artist, Mbid, url) : null);
        var client = CreateClient(new FakeHttpMessageHandler(ArtistAnswer), wikipedia);

        // Act
        var result = await client.SearchArtistByMBID(Mbid);

        // Assert
        (result.Name, result.MBID, result.Country, result.Biography, result.ExternalUrl).ShouldBe(hasItem
            ? (Artist, Mbid, "US", "Metallica is an American heavy metal band.", url)
            : (Artist, Mbid, "US", null, null));
        result.IsMusicArtistExist(MusicServiceType.Wikipedia).ShouldBe(hasItem);
        AssertLogged(LogLevel.Warning, 0);
    }

    [Fact]
    public async Task SearchArtistByMBID_MusicBrainzHasNoSuchArtist_WikipediaIsNotAsked()
    {
        // Arrange
        var wikipedia = CreateWikipedia();
        var client = CreateClient(new FakeHttpMessageHandler(() => new HttpResponseMessage(HttpStatusCode.NotFound)), wikipedia);

        // Act
        var result = await client.SearchArtistByMBID(Mbid);

        // Assert
        result.Name.ShouldBeNull();
        A.CallTo(() => wikipedia.GetArtistByMBID(A<string>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task SearchTopTracks_ServiceGivesTracks_TheTracks()
    {
        // Arrange: a service without top tracks comes first.
        var tracks = new List<MusicTrackBase> { CreateTrack(MusicServiceType.ListenBrainz, "Enter Sandman"), CreateTrack(MusicServiceType.ListenBrainz, Song) };
        var yandex = CreateTopTracksService(MusicServiceType.Yandex);
        A.CallTo(() => yandex.SearchTopTracks(A<MusicArtistBase>._)).ThrowsAsync(new NotImplementedException());
        var listenBrainz = CreateTopTracksService(MusicServiceType.ListenBrainz);
        A.CallTo(() => listenBrainz.SearchTopTracks(A<MusicArtistBase>._)).Returns(tracks);
        var client = CreateClient(new FakeHttpMessageHandler(ArtistAnswer), yandex, listenBrainz);

        // Act
        var result = await client.SearchTopTracks(Mbid);

        // Assert
        result.ShouldBe(tracks);
        A.CallTo(() => listenBrainz.SearchTopTracks(A<MusicArtistBase>.That.Matches(x => x.MBID == Mbid))).MustHaveHappenedOnceExactly();
        AssertLogged(LogLevel.Warning, 0);
    }

    [Fact]
    public async Task SearchTopTracks_ServiceHasNone_EmptyWithoutWarning()
    {
        // Arrange
        var listenBrainz = CreateTopTracksService(MusicServiceType.ListenBrainz);
        A.CallTo(() => listenBrainz.SearchTopTracks(A<MusicArtistBase>._)).Returns(new List<MusicTrackBase>());
        var client = CreateClient(new FakeHttpMessageHandler(ArtistAnswer), listenBrainz);

        // Act
        var result = await client.SearchTopTracks(Mbid);

        // Assert
        result.ShouldBeEmpty();
        AssertLogged(LogLevel.Warning, 0);
    }

    [Fact]
    public async Task SearchTopTracks_ServiceFails_UnavailableNotNothingFound()
    {
        // Arrange
        var error = new HttpRequestException("401 Unauthorized");
        var listenBrainz = CreateTopTracksService(MusicServiceType.ListenBrainz);
        A.CallTo(() => listenBrainz.SearchTopTracks(A<MusicArtistBase>._)).ThrowsAsync(error);
        var client = CreateClient(new FakeHttpMessageHandler(ArtistAnswer), listenBrainz);

        // Act
        var exception = await Should.ThrowAsync<MusicServiceUnavailableException>(() => client.SearchTopTracks(Mbid));

        // Assert
        (exception.Service, exception.InnerException).ShouldBe(("ListenBrainz", (Exception?)error));
        AssertLogged(LogLevel.Warning, 1, $"ListenBrainz did not answer the top tracks of [{Mbid}]");
    }

    [Fact]
    public async Task SearchArtistsByName_TextWithQuerySyntax_EscapedWordsNotAPhrase()
    {
        // Arrange (#49): a phrase in quotes found nothing for "Metallica One".
        var handler = new FakeHttpMessageHandler(SearchAnswer);
        var client = CreateClient(handler);

        // Act
        await client.SearchArtistsByName($"AC/DC NOT {UniqueName()}", limit: 5, offset: 25);

        // Assert
        var query = Query(handler);
        query["query"].ShouldStartWith(@"AC\/DC not test\-");
        (query["limit"], query["offset"]).ShouldBe(("5", "25"));
    }

    [Fact]
    public async Task SearchArtistsByName_ArtistWithAliases_AliasesOfMusicBrainz()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(() => SearchAnswer("""
            [{"sort-name":"Kino","name":"Kino","locale":null,"type":"Search hint","primary":null},
             {"sort-name":"Кино","name":"Kino","locale":"en","type":"Artist name","primary":true},
             {"sort-name":"Jay‐Z","name":"Jay‐Z","locale":null,"type":null,"primary":null},
             {"sort-name":"","name":"","locale":null,"type":null,"primary":null}]
            """));
        var client = CreateClient(handler);

        // Act
        var result = await client.SearchArtistsByName(UniqueName());

        // Assert: the MusicBrainz hyphen as the one people type, each name once.
        result.Single().Aliases.ShouldBe(new[] { "Kino", "Jay-Z" });
    }

    [Fact]
    public async Task SearchArtistsBySimilarName_Text_EveryWordWithOneTypo()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(SearchAnswer);
        var client = CreateClient(handler);
        var name = UniqueName();

        // Act
        var result = await client.SearchArtistsBySimilarName($"metalika {name}", 10);

        // Assert
        result.Select(x => (x.MBID, x.Name)).ShouldBe(new (string?, string?)[] { (Mbid, Artist) });
        var query = Query(handler);
        query["query"].ShouldBe($@"metalika~1 AND {name.Replace("-", @"\-")}~1");
        query["limit"].ShouldBe("10");
    }

    [Fact]
    public async Task SearchArtistsBySimilarName_MusicBrainzFails_EmptyAndWarningWithoutTheText()
    {
        // Arrange: the user then sees what the first search found.
        var handler = Busy();
        var client = CreateClient(handler);

        // Act
        var result = await client.SearchArtistsBySimilarName(UniqueName(), 25);

        // Assert
        result.ShouldBeEmpty();
        handler.Calls.ShouldBe(1);
        AssertLogged(LogLevel.Warning, 1, "MusicBrainz did not answer the search of similar names");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task SearchArtistsBySimilarName_EmptyName_EmptyWithoutRequest(string name)
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(() => throw new InvalidOperationException("No request expected"));

        // Act
        var result = await CreateClient(handler).SearchArtistsBySimilarName(name, 25);

        // Assert
        result.ShouldBeEmpty();
        handler.Calls.ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetArtistListeners_Source_ItsListenersWithATimeLimit(bool cachedOnly)
    {
        // Arrange
        var source = CreateListenersSource();
        var listeners = new Dictionary<string, long> { [Mbid] = 436672 };
        var token = CancellationToken.None;
        A.CallTo(() => ((IArtistListenersSource)source).GetArtistListeners(A<IReadOnlyCollection<string>>._, cachedOnly, A<CancellationToken>._))
            .ReturnsLazily(call =>
            {
                token = call.GetArgument<CancellationToken>(2);
                return Task.FromResult<IReadOnlyDictionary<string, long>>(listeners);
            });
        var client = CreateClient(source);

        // Act
        var result = await client.GetArtistListeners(new[] { Mbid }, cachedOnly);

        // Assert
        result.ShouldBeSameAs(listeners);
        token.CanBeCanceled.ShouldBeTrue();
        A.CallTo(() => ((IArtistListenersSource)source).GetArtistListeners(A<IReadOnlyCollection<string>>.That.IsSameSequenceAs(Mbid), cachedOnly, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task GetArtistListeners_SourceFails_WhatIsInItsCacheAndWarning()
    {
        // Arrange: the search goes on in the order of MusicBrainz.
        var source = CreateListenersSource();
        var cached = new Dictionary<string, long> { [Mbid] = 436672 };
        A.CallTo(() => ((IArtistListenersSource)source).GetArtistListeners(A<IReadOnlyCollection<string>>._, false, A<CancellationToken>._))
            .ThrowsAsync(new TaskCanceledException("timeout"));
        A.CallTo(() => ((IArtistListenersSource)source).GetArtistListeners(A<IReadOnlyCollection<string>>._, true, A<CancellationToken>._))
            .Returns(cached);
        var client = CreateClient(source);

        // Act
        var result = await client.GetArtistListeners(new[] { Mbid, "00000000-0000-0000-0000-000000000002" });

        // Assert
        result.ShouldBeSameAs(cached);
        AssertLogged(LogLevel.Warning, 1, "ListenBrainz did not answer the listeners of 2 artists");
    }

    [Fact]
    public async Task GetArtistListeners_NoSourceOrNoMbids_EmptyWithoutCalls()
    {
        // Arrange
        var source = CreateListenersSource();

        // Act
        var withoutSource = await CreateClient(CreateWikipedia()).GetArtistListeners(new[] { Mbid });
        var withoutMbids = await CreateClient(source).GetArtistListeners(Array.Empty<string>());

        // Assert
        withoutSource.ShouldBeEmpty();
        withoutMbids.ShouldBeEmpty();
        A.CallTo(() => ((IArtistListenersSource)source).GetArtistListeners(A<IReadOnlyCollection<string>>._, A<bool>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task SuggestSpelling_Source_ItsSuggestion()
    {
        // Arrange
        var source = CreateSpellingSource();
        A.CallTo(() => ((ISpellingSuggestionSource)source).SuggestSpelling("metalika")).Returns("metallica");

        // Act
        var result = await CreateClient(source).SuggestSpelling("metalika");

        // Assert
        result.ShouldBe("metallica");
    }

    [Fact]
    public async Task SuggestSpelling_SourceFails_NullAndWarning()
    {
        // Arrange
        var source = CreateSpellingSource();
        A.CallTo(() => ((ISpellingSuggestionSource)source).SuggestSpelling(A<string>._)).ThrowsAsync(new TimeoutException("5 s"));

        // Act
        var result = await CreateClient(source).SuggestSpelling("metalika");

        // Assert
        result.ShouldBeNull();
        AssertLogged(LogLevel.Warning, 1, "Wikipedia did not answer the spelling suggestion");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task SuggestSpelling_NoText_NullWithoutCalls(string text)
    {
        // Arrange
        var source = CreateSpellingSource();

        // Act
        var result = await CreateClient(source).SuggestSpelling(text);

        // Assert
        result.ShouldBeNull();
        A.CallTo(() => ((ISpellingSuggestionSource)source).SuggestSpelling(A<string>._)).MustNotHaveHappened();
    }

    private static IMusicServiceClient CreateListenersSource()
    {
        var source = A.Fake<IMusicServiceClient>(options => options.Implements<IArtistListenersSource>());
        A.CallTo(() => source.MusicServiceType).Returns(MusicServiceType.ListenBrainz);
        A.CallTo(() => source.GetAvailableSearch()).Returns(AvailableSearchType.None);
        return source;
    }

    private static IMusicServiceClient CreateSpellingSource()
    {
        var source = A.Fake<IMusicServiceClient>(options => options.Implements<ISpellingSuggestionSource>());
        A.CallTo(() => source.MusicServiceType).Returns(MusicServiceType.Wikipedia);
        A.CallTo(() => source.GetAvailableSearch()).Returns(AvailableSearchType.MBID);
        return source;
    }

    /// <summary>
    /// The parameters of the last MusicBrainz request, decoded.
    /// </summary>
    private static System.Collections.Specialized.NameValueCollection Query(FakeHttpMessageHandler handler)
    {
        return System.Web.HttpUtility.ParseQueryString(handler.LastRequest!.RequestUri!.Query);
    }

    private static FakeHttpMessageHandler Busy() => new(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

    /// <summary>
    /// A service of top tracks: it does not take part in the artist card.
    /// </summary>
    private static IMusicServiceClient CreateTopTracksService(MusicServiceType type)
    {
        var service = A.Fake<IMusicServiceClient>();
        A.CallTo(() => service.MusicServiceType).Returns(type);
        A.CallTo(() => service.GetAvailableSearch()).Returns(AvailableSearchType.None);
        return service;
    }

    private static IMusicServiceClient CreateWikipedia()
    {
        var wikipedia = A.Fake<IMusicServiceClient>();
        A.CallTo(() => wikipedia.MusicServiceType).Returns(MusicServiceType.Wikipedia);
        A.CallTo(() => wikipedia.GetAvailableSearch()).Returns(AvailableSearchType.MBID);
        return wikipedia;
    }

    private static WikipediaMusicArtist WikipediaArtist(string name, string? mbid, Uri? url = null)
    {
        var article = url == null ? null : new WikipediaArticle(name, "Metallica is an American heavy metal band.", url);
        return new WikipediaMusicArtist(mbid!, new WikidataEntity("Q15920", name, "American heavy metal band", mbid, new Dictionary<string, string>()), article);
    }

    private void AssertLogged(LogLevel level, int times, string messageStart = "")
    {
        A.CallTo(_logger)
            .Where(call => call.Method.Name == nameof(ILogger.Log)
                && call.GetArgument<LogLevel>(0) == level
                && Message(call.GetArgument<object>(2)).StartsWith(messageStart, StringComparison.Ordinal))
            .MustHaveHappened(times, Times.Exactly);
    }

    private static string Message(object? state) => state?.ToString() ?? string.Empty;

    private MusicSearcherClient CreateClient(params IMusicServiceClient[] services)
    {
        return new MusicSearcherClient(_lyricsClient, _setlistClient, services, new MusicBrainzClient(), _logger);
    }

    private MusicSearcherClient CreateClient(HttpMessageHandler musicBrainz, params IMusicServiceClient[] services)
    {
        var httpClient = new HttpClient(musicBrainz) { BaseAddress = new Uri(MusicBrainzClient.ServiceBaseAddress) };
        return new MusicSearcherClient(_lyricsClient, _setlistClient, services, new MusicBrainzClient(httpClient), _logger);
    }

    private static string UniqueName() => $"test-{Guid.NewGuid():N}";

    /// <summary>
    /// A MusicBrainz artist search with one artist, in the JSON the client asks for.
    /// </summary>
    private static HttpResponseMessage SearchAnswer() => SearchAnswer(aliases: "[]");

    private static HttpResponseMessage SearchAnswer(string aliases)
    {
        var json = $$"""{"created":"2026-11-21T00:00:00.000Z","count":1,"offset":0,"artists":[{"id":"{{Mbid}}","type":"Group","score":100,"name":"{{Artist}}","sort-name":"{{Artist}}","country":"US","aliases":{{aliases}}}]}""";
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
    }

    /// <summary>
    /// A MusicBrainz artist by MBID, in the JSON the client asks for.
    /// </summary>
    private static HttpResponseMessage ArtistAnswer()
    {
        var json = $$"""{"id":"{{Mbid}}","type":"Group","name":"{{Artist}}","sort-name":"{{Artist}}","country":"US"}""";
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
    }

    private static IMusicServiceClient CreateService(MusicTrackBase track)
    {
        var service = A.Fake<IMusicServiceClient>();
        A.CallTo(() => service.SearchTrack(A<string>._, A<string>._)).Returns(track);
        return service;
    }

    private static MusicTrackBase CreateTrack(MusicServiceType type, string name, string? downloadLink = null, string? externalLink = null)
    {
        var track = A.Fake<MusicTrackBase>();
        A.CallTo(() => track.MusicServiceType).Returns(type);
        A.CallTo(() => track.TrackName).Returns(name);
        A.CallTo(() => track.DownloadLink).Returns(downloadLink);
        A.CallTo(() => track.TrackExternalLink).Returns(externalLink);
        return track;
    }
}
