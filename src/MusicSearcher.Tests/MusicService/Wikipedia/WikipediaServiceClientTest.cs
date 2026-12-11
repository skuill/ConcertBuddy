using FakeItEasy;
using Microsoft.Extensions.Time.Testing;
using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicService;
using MusicSearcher.MusicService.Wikipedia;
using Shouldly;

namespace MusicSearcher.Tests.MusicService.Wikipedia;

public class WikipediaServiceClientTest
{
    private const string Mbid = "65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab";
    private const string MbidQuery = $"haswbstatement:P434={Mbid}";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SafetyTimeout = TimeSpan.FromSeconds(5);
    private static readonly Uri EnglishUrl = new("https://en.wikipedia.org/wiki/Metallica");
    private static readonly Uri RussianUrl = new("https://ru.wikipedia.org/wiki/Metallica");

    private readonly IWikimediaApi _api = A.Fake<IWikimediaApi>();
    private readonly FakeTimeProvider _time = new();

    [Fact]
    public async Task GetArtistByMBID_EnglishAndRussianArticles_EnglishLeadAndLink()
    {
        // Arrange
        GivenItem(new Dictionary<string, string> { ["en"] = "Metallica", ["ru"] = "Metallica" });
        A.CallTo(() => _api.GetArticleAsync("en", "Metallica", A<CancellationToken>._))
            .Returns(new WikipediaArticle("Metallica", "Metallica is an American heavy metal band.", EnglishUrl));

        // Act
        var result = await CreateClient().GetArtistByMBID(Mbid);

        // Assert
        Values(result).ShouldBe(Expected("Metallica is an American heavy metal band.", EnglishUrl));
        A.CallTo(() => _api.SearchEntitiesAsync(MbidQuery, 1, 0, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _api.GetEntitiesAsync(A<IReadOnlyList<string>>.That.IsSameSequenceAs(new[] { "Q15920" }), false, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _api.GetArticleAsync("ru", A<string>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task GetArtistByMBID_OnlyRussianArticle_RussianLeadAndLink()
    {
        // Arrange
        GivenItem(new Dictionary<string, string> { ["ru"] = "Metallica" });
        A.CallTo(() => _api.GetArticleAsync("ru", "Metallica", A<CancellationToken>._))
            .Returns(new WikipediaArticle("Metallica", "Metallica — американская метал-группа.", RussianUrl));

        // Act
        var result = await CreateClient().GetArtistByMBID(Mbid);

        // Assert
        Values(result).ShouldBe(Expected("Metallica — американская метал-группа.", RussianUrl));
        A.CallTo(() => _api.GetArticleAsync("en", A<string>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task GetArtistByMBID_ItemWithoutArticles_NameAndDescriptionWithoutBiography()
    {
        // Arrange
        GivenItem(new Dictionary<string, string>());

        // Act
        var result = await CreateClient().GetArtistByMBID(Mbid);

        // Assert
        Values(result).ShouldBe(Expected(biography: null, url: null));
        A.CallTo(() => _api.GetArticleAsync(A<string>._, A<string>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task GetArtistByMBID_EmptyLead_NoBiographyButTheLink()
    {
        // Arrange
        GivenItem(new Dictionary<string, string> { ["en"] = "Metallica" });
        A.CallTo(() => _api.GetArticleAsync("en", "Metallica", A<CancellationToken>._)).Returns(new WikipediaArticle("Metallica", "", EnglishUrl));

        // Act
        var result = await CreateClient().GetArtistByMBID(Mbid);

        // Assert
        Values(result).ShouldBe(Expected(biography: null, EnglishUrl));
    }

    [Fact]
    public async Task GetArtistByMBID_TheSameArtistAgain_FromTheCacheForADay()
    {
        // Arrange
        GivenItem(new Dictionary<string, string>());
        var client = CreateClient();

        // Act
        var first = await client.GetArtistByMBID(Mbid);
        _time.Advance(WikipediaServiceClient.CacheLifetime - TimeSpan.FromSeconds(1));
        var cached = await client.GetArtistByMBID(Mbid);
        _time.Advance(TimeSpan.FromSeconds(2));
        await client.GetArtistByMBID(Mbid);

        // Assert
        cached.ShouldBeSameAs(first);
        A.CallTo(() => _api.SearchEntitiesAsync(MbidQuery, 1, 0, A<CancellationToken>._)).MustHaveHappenedTwiceExactly();
    }

    [Fact]
    public async Task GetArtistByMBID_NoItem_NullAndCached()
    {
        // Arrange
        A.CallTo(() => _api.SearchEntitiesAsync(MbidQuery, 1, 0, A<CancellationToken>._)).Returns(Array.Empty<string>());
        var client = CreateClient();

        // Act
        var first = await client.GetArtistByMBID(Mbid);
        var second = await client.GetArtistByMBID(Mbid);

        // Assert
        first.ShouldBeNull();
        second.ShouldBeNull();
        A.CallTo(() => _api.SearchEntitiesAsync(A<string>._, A<int>._, A<int>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not an mbid")]
    [InlineData("x haswbstatement:P31")]
    public async Task GetArtistByMBID_NotAnMbid_NullWithoutRequests(string mbid)
    {
        // Act
        var result = await CreateClient().GetArtistByMBID(mbid);

        // Assert
        result.ShouldBeNull();
        A.CallTo(_api).MustNotHaveHappened();
    }

    [Fact]
    public async Task GetArtistByMBID_NoAnswerInTime_TimeoutAndNotCached()
    {
        // Arrange: the search waits until it is cancelled, the second time it finds nothing.
        A.CallTo(() => _api.SearchEntitiesAsync(MbidQuery, 1, 0, A<CancellationToken>._))
            .ReturnsLazily(call => WaitForCancellation(call.GetArgument<CancellationToken>(3))).Once()
            .Then.Returns(Array.Empty<string>());
        var client = CreateClient();

        // Act
        var call = client.GetArtistByMBID(Mbid);
        _time.Advance(Timeout);
        var exception = await Should.ThrowAsync<TimeoutException>(() => call.WaitAsync(SafetyTimeout));
        var again = await client.GetArtistByMBID(Mbid);

        // Assert
        exception.Message.ShouldBe($"Wikipedia did not answer the artist [{Mbid}] in 5 s.");
        again.ShouldBeNull();
        A.CallTo(() => _api.SearchEntitiesAsync(MbidQuery, 1, 0, A<CancellationToken>._)).MustHaveHappenedTwiceExactly();
    }

    [Fact]
    public async Task GetArtistByMBID_Error_ThrownAndNotCached()
    {
        // Arrange
        A.CallTo(() => _api.SearchEntitiesAsync(MbidQuery, 1, 0, A<CancellationToken>._))
            .Throws(new HttpRequestException("Wikimedia answered the error [cirrussearch-too-busy-error]")).Once()
            .Then.Returns(Array.Empty<string>());
        var client = CreateClient();

        // Act
        await Should.ThrowAsync<HttpRequestException>(() => client.GetArtistByMBID(Mbid));
        await client.GetArtistByMBID(Mbid);

        // Assert
        A.CallTo(() => _api.SearchEntitiesAsync(MbidQuery, 1, 0, A<CancellationToken>._)).MustHaveHappenedTwiceExactly();
    }

    [Fact]
    public async Task SearchArtistsByName_Items_OnlyThoseWithAnMbidAndANameInTheirOrder()
    {
        // Arrange
        var ids = new[] { "Q15920", "Q1", "Q2", "Q3" };
        A.CallTo(() => _api.SearchEntitiesAsync("Metallica haswbstatement:P434", 5, 10, A<CancellationToken>._)).Returns(ids);
        A.CallTo(() => _api.GetEntitiesAsync(A<IReadOnlyList<string>>.That.IsSameSequenceAs(ids), true, A<CancellationToken>._)).Returns(new[]
        {
            new WikidataEntity("Q15920", "Metallica", "American heavy metal band", Mbid, new Dictionary<string, string> { ["en"] = "Metallica" }),
            new WikidataEntity("Q1", "No MBID", "band", null, new Dictionary<string, string>()),
            new WikidataEntity("Q2", null, "no name", "00000000-0000-0000-0000-000000000002", new Dictionary<string, string>()),
            new WikidataEntity("Q3", "James Hetfield", "American guitarist and singer", "00000000-0000-0000-0000-000000000003", new Dictionary<string, string>()),
        });

        // Act
        var result = await CreateClient().SearchArtistsByName("Metallica", 5, 10);

        // Assert
        result.Select(Values).ShouldBe(new[]
        {
            (MusicServiceType.Wikipedia, (string?)"Metallica", (string?)Mbid, (string?)"American heavy metal band", (string?)null, (Uri?)null, (string?)null, (string?)null, (string?)null, (string?)null),
            (MusicServiceType.Wikipedia, "James Hetfield", "00000000-0000-0000-0000-000000000003", "American guitarist and singer", null, null, null, null, null, null),
        });
        A.CallTo(() => _api.GetArticleAsync(A<string>._, A<string>._, A<CancellationToken>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task SearchArtistsByName_NoAnswerInTime_Timeout()
    {
        // Arrange
        A.CallTo(() => _api.SearchEntitiesAsync(A<string>._, A<int>._, A<int>._, A<CancellationToken>._))
            .ReturnsLazily(call => WaitForCancellation(call.GetArgument<CancellationToken>(3)));
        var client = CreateClient();

        // Act
        var call = client.SearchArtistsByName("Metallica", 5, 0);
        _time.Advance(Timeout);

        // Assert
        (await Should.ThrowAsync<TimeoutException>(() => call.WaitAsync(SafetyTimeout)))
            .Message.ShouldBe("Wikipedia did not answer the artist search in 5 s.");
    }

    [Fact]
    public async Task OtherSearches_NotImplemented_SoMusicSearcherClientSkipsTheService()
    {
        // Arrange
        var client = CreateClient();

        // Act, Assert
        await Should.ThrowAsync<NotImplementedException>(() => client.SearchArtistByName("Metallica"));
        await Should.ThrowAsync<NotImplementedException>(() => client.SearchTrack("Metallica", "One"));
        await Should.ThrowAsync<NotImplementedException>(() => client.SearchTopTracks(A.Fake<MusicArtistBase>()));
        client.GetAvailableSearch().ShouldBe(MusicSearcher.Model.AvailableSearchType.MBID);
    }

    [Fact]
    public async Task SuggestSpelling_TheSameTextAgain_FromTheCacheForADay()
    {
        // Arrange
        A.CallTo(() => _api.SuggestSpellingAsync("metalika", A<CancellationToken>._)).Returns("metallica");
        var client = CreateClient();

        // Act
        var first = await client.SuggestSpelling("metalika");
        _time.Advance(WikipediaServiceClient.CacheLifetime - TimeSpan.FromSeconds(1));
        var cached = await client.SuggestSpelling("metalika");
        _time.Advance(TimeSpan.FromSeconds(2));
        await client.SuggestSpelling("metalika");

        // Assert
        (first, cached).ShouldBe(("metallica", "metallica"));
        A.CallTo(() => _api.SuggestSpellingAsync("metalika", A<CancellationToken>._)).MustHaveHappenedTwiceExactly();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("METALLICA")]
    public async Task SuggestSpelling_NoneOrTheTextItself_NullAndCached(string? suggestion)
    {
        // Arrange
        A.CallTo(() => _api.SuggestSpellingAsync("Metallica", A<CancellationToken>._)).Returns(suggestion);
        var client = CreateClient();

        // Act
        var first = await client.SuggestSpelling("Metallica");
        var second = await client.SuggestSpelling("Metallica");

        // Assert
        (first, second).ShouldBe(((string?)null, (string?)null));
        A.CallTo(() => _api.SuggestSpellingAsync(A<string>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task SuggestSpelling_NoAnswerInTime_TimeoutAndNotCached()
    {
        // Arrange
        A.CallTo(() => _api.SuggestSpellingAsync("metalika", A<CancellationToken>._))
            .ReturnsLazily(call => WaitForSuggestion(call.GetArgument<CancellationToken>(1))).Once()
            .Then.Returns("metallica");
        var client = CreateClient();

        // Act
        var call = client.SuggestSpelling("metalika");
        _time.Advance(Timeout);
        var exception = await Should.ThrowAsync<TimeoutException>(() => call.WaitAsync(SafetyTimeout));
        var again = await client.SuggestSpelling("metalika");

        // Assert
        exception.Message.ShouldBe("Wikipedia did not answer the spelling suggestion in 5 s.");
        again.ShouldBe("metallica");
    }

    private static async Task<string?> WaitForSuggestion(CancellationToken cancellationToken)
    {
        await Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);
        return null;
    }

    private void GivenItem(IReadOnlyDictionary<string, string> articles)
    {
        A.CallTo(() => _api.SearchEntitiesAsync(MbidQuery, 1, 0, A<CancellationToken>._)).Returns(new[] { "Q15920" });
        A.CallTo(() => _api.GetEntitiesAsync(A<IReadOnlyList<string>>._, false, A<CancellationToken>._))
            .Returns(new[] { new WikidataEntity("Q15920", "Metallica", "American heavy metal band", null, articles) });
    }

    private static (MusicServiceType, string?, string?, string?, string?, Uri?, string?, string?, string?, string?) Expected(string? biography, Uri? url)
    {
        return (MusicServiceType.Wikipedia, "Metallica", Mbid, "American heavy metal band", biography, url, null, null, null, null);
    }

    /// <summary>
    /// Everything the artist tells, so a test compares the whole artist.
    /// </summary>
    private static (MusicServiceType, string?, string?, string?, string?, Uri?, string?, string?, string?, string?) Values(MusicArtistBase? artist)
    {
        artist.ShouldNotBeNull();
        artist.Score.ShouldBeNull();
        return (artist.MusicServiceType, artist.Name, artist.MBID, artist.Description, artist.Biography, artist.ExternalUrl, artist.Type, artist.Area, artist.ActiveYears, artist.Country);
    }

    private static async Task<IReadOnlyList<string>> WaitForCancellation(CancellationToken cancellationToken)
    {
        await Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);
        return Array.Empty<string>();
    }

    private WikipediaServiceClient CreateClient() => new(_api, _time, Timeout);
}
