using FakeItEasy;
using Microsoft.Extensions.Logging;
using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicBrainz;
using MusicSearcher.Search;
using Shouldly;

namespace MusicSearcher.Tests.Search;

public class ArtistSearchTest
{
    private const int PageSize = 5;

    private static readonly SearchArtist Metallica = SearchArtist.Numbered("Metallica", 1);
    private static readonly SearchArtist Parody = SearchArtist.Numbered("Metalica#parody", 2);
    private static readonly SearchArtist Other = SearchArtist.Numbered("La Naranja", 3);

    private readonly IMusicSearcherClient _music = A.Fake<IMusicSearcherClient>();
    private readonly ListLogger<ArtistSearch> _logger = new();
    private readonly ArtistSearch _search;

    public ArtistSearchTest()
    {
        _search = new ArtistSearch(_music, _logger);
        Listeners();
        A.CallTo(() => _music.SearchArtistsByName(A<string>._, A<ScoreType>._, A<int>._, A<int>._)).Returns(Array.Empty<MusicArtistBase>());
        A.CallTo(() => _music.SuggestSpelling(A<string>._)).Returns((string?)null);
        A.CallTo(() => _music.SearchArtistsBySimilarName(A<string>._, A<int>._)).Returns(Array.Empty<MusicArtistBase>());
    }

    [Fact]
    public async Task SearchAsync_NewSearch_OneRequestOrderedByListenersAndTheConfidentArtist()
    {
        // Arrange
        Found("Metalica", Parody, Other, Metallica);
        Listeners((Metallica, 300_000), (Parody, 20));

        // Act
        var result = await _search.SearchAsync("Metalica", 0, PageSize, ArtistSearchMode.NewSearch);

        // Assert
        Labels(result).ShouldBe("Metallica | Metalica#parody | La Naranja");
        (result.Text, result.Kind, result.HasNextPage, result.Confident).ShouldBe(("Metalica", ArtistSearchKind.Typed, false, (MusicArtistBase?)Metallica));
        A.CallTo(() => _music.GetArtistListeners(A<IReadOnlyCollection<string>>.That.IsSameSequenceAs(Parody.MBID!, Other.MBID!, Metallica.MBID!), false))
            .MustHaveHappenedOnceExactly();
        A.CallTo(() => _music.SearchArtistsByName(A<string>._, A<ScoreType>._, A<int>._, A<int>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _music.SuggestSpelling(A<string>._)).MustNotHaveHappened();
        _logger.Entries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(ArtistSearchMode.Page)]
    [InlineData(ArtistSearchMode.Inline)]
    public async Task SearchAsync_NotANewSearch_NeverConfident(ArtistSearchMode mode)
    {
        // Arrange: "Not this artist?" and "Results" lead back to the list, and the inline list has no card at once.
        Found("Metallica", Metallica);
        Listeners((Metallica, 300_000));

        // Act
        var result = await _search.SearchAsync("Metallica", 0, PageSize, mode);

        // Assert
        Labels(result).ShouldBe("Metallica");
        result.Confident.ShouldBeNull();
    }

    [Fact]
    public async Task SearchAsync_Inline_ListenersFromTheCacheOnlyAndNoOtherSpellings()
    {
        // Arrange: an inline query comes with every typed letter.
        Found("ьуефддшсф");

        // Act
        var result = await _search.SearchAsync("ьуефддшсф", 0, PageSize, ArtistSearchMode.Inline);

        // Assert
        result.Artists.ShouldBeEmpty();
        A.CallTo(() => _music.SearchArtistsByName(A<string>._, A<ScoreType>._, A<int>._, A<int>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _music.SuggestSpelling(A<string>._)).MustNotHaveHappened();
        A.CallTo(() => _music.SearchArtistsBySimilarName(A<string>._, A<int>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task SearchAsync_InlineWithArtists_ListenersFromTheCacheOnly()
    {
        // Arrange
        Found("Metallica", Metallica);

        // Act
        await _search.SearchAsync("Metallica", 0, PageSize, ArtistSearchMode.Inline);

        // Assert
        A.CallTo(() => _music.GetArtistListeners(A<IReadOnlyCollection<string>>._, true)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _music.GetArtistListeners(A<IReadOnlyCollection<string>>._, false)).MustNotHaveHappened();
    }

    [Fact]
    public async Task SearchAsync_NoArtistCloseButInTheOtherLayout_TheOtherLayoutAndNoMoreTurns()
    {
        // Arrange (#94)
        Found("ьуефддшсф", Other);
        Found("metallica", Metallica, Other);

        // Act
        var result = await _search.SearchAsync("ьуефддшсф", 0, PageSize, ArtistSearchMode.NewSearch);

        // Assert: no card at once, the user did not type the name.
        Labels(result).ShouldBe("Metallica | La Naranja");
        (result.Text, result.Kind, result.Confident).ShouldBe(("metallica", ArtistSearchKind.OtherLayout, (MusicArtistBase?)null));
        A.CallTo(() => _music.SuggestSpelling(A<string>._)).MustNotHaveHappened();
        _logger.Entries.Where(x => x.Level >= LogLevel.Information)
            .ShouldBe(new[] { (LogLevel.Information, "Artist search: no artist close to the text, the turn OtherLayout found one") });
    }

    [Fact]
    public async Task SearchAsync_OtherLayoutFindsNothingClose_TheSpellingOfWikipedia()
    {
        // Arrange
        Found("metalika", Other);
        Found("ьуефдшлф", Other);
        A.CallTo(() => _music.SuggestSpelling("metalika")).Returns("metallica");
        Found("metallica", Metallica);

        // Act
        var result = await _search.SearchAsync("metalika", 0, PageSize, ArtistSearchMode.NewSearch);

        // Assert
        Labels(result).ShouldBe("Metallica");
        (result.Text, result.Kind, result.Confident).ShouldBe(("metallica", ArtistSearchKind.Spelling, (MusicArtistBase?)null));
        A.CallTo(() => _music.SearchArtistsBySimilarName(A<string>._, A<int>._)).MustNotHaveHappened();
        A.CallTo(() => _music.SearchArtistsByName("ьуефдшлф", A<ScoreType>._, ArtistSearch.Window, 0)).MustHaveHappenedOnceExactly();
    }

    [Theory]
    [InlineData("Metalika")]
    [InlineData("metalika!")]
    [InlineData(" ")]
    public async Task SearchAsync_SpellingIsTheTextItself_NotSearchedAgain(string suggestion)
    {
        // Arrange
        Found("metalika", Other);
        A.CallTo(() => _music.SuggestSpelling("metalika")).Returns(suggestion);

        // Act
        await _search.SearchAsync("metalika", 0, PageSize, ArtistSearchMode.NewSearch);

        // Assert: the typed text and its other layout only.
        A.CallTo(() => _music.SearchArtistsByName(A<string>._, A<ScoreType>._, A<int>._, A<int>._)).MustHaveHappenedTwiceExactly();
        A.CallTo(() => _music.SearchArtistsBySimilarName("metalika", ArtistSearch.Window)).MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task SearchAsync_OnlySimilarNamesClose_RankedByTheTypedTextOnOnePage()
    {
        // Arrange
        var similar = new MusicArtistBase[] { Other, Parody, Metallica }.Concat(Enumerable.Range(10, 5).Select(n => SearchArtist.Numbered($"Artist {n}", n))).ToList();
        A.CallTo(() => _music.SearchArtistsBySimilarName("Metallicca", ArtistSearch.Window)).Returns(similar);
        Listeners((Metallica, 300_000));

        // Act
        var result = await _search.SearchAsync("Metallicca", 0, PageSize, ArtistSearchMode.NewSearch);

        // Assert
        Labels(result).ShouldBe("Metallica | Metalica#parody | La Naranja | Artist 10 | Artist 11");
        (result.Text, result.Kind, result.HasNextPage, result.Confident).ShouldBe(("Metallicca", ArtistSearchKind.Similar, false, (MusicArtistBase?)null));
    }

    [Fact]
    public async Task SearchAsync_NoTurnFindsACloseArtist_WhatTheTypedTextFound()
    {
        // Arrange
        Found("Metallica Stockholm Live", Other);

        // Act
        var result = await _search.SearchAsync("Metallica Stockholm Live", 0, PageSize, ArtistSearchMode.NewSearch);

        // Assert: and the log line tells how often the turns help, without the text.
        Labels(result).ShouldBe("La Naranja");
        (result.Text, result.Kind, result.Confident).ShouldBe(("Metallica Stockholm Live", ArtistSearchKind.Typed, (MusicArtistBase?)null));
        _logger.Entries.Where(x => x.Level >= LogLevel.Information)
            .ShouldBe(new[] { (LogLevel.Information, "Artist search: no artist close to the text, no turn found one") });
    }

    [Fact]
    public async Task SearchAsync_PageOneAgain_TheSameTurnsWithoutTheLogLine()
    {
        // Arrange: the way back from a card of the list of the typed text.
        Found("ьуефддшсф");
        Found("metallica", Metallica);

        // Act
        var result = await _search.SearchAsync("ьуефддшсф", 0, PageSize, ArtistSearchMode.Page);

        // Assert
        (result.Text, result.Kind).ShouldBe(("metallica", ArtistSearchKind.OtherLayout));
        _logger.Entries.ShouldNotContain(x => x.Level >= LogLevel.Information);
    }

    [Fact]
    public async Task SearchAsync_NextPage_CutFromTheSameRequestWithoutTurns()
    {
        // Arrange
        var artists = Enumerable.Range(1, 12).Select(n => (MusicArtistBase)SearchArtist.Numbered($"Artist {n}", n)).ToArray();
        Found("Metalica", artists);

        // Act
        var second = await _search.SearchAsync("Metalica", 5, PageSize, ArtistSearchMode.Page);
        var third = await _search.SearchAsync("Metalica", 10, PageSize, ArtistSearchMode.Page);

        // Assert
        Labels(second).ShouldBe("Artist 6 | Artist 7 | Artist 8 | Artist 9 | Artist 10");
        second.HasNextPage.ShouldBeTrue();
        Labels(third).ShouldBe("Artist 11 | Artist 12");
        third.HasNextPage.ShouldBeFalse();
        A.CallTo(() => _music.SearchArtistsByName("Metalica", A<ScoreType>._, ArtistSearch.Window, 0)).MustHaveHappenedTwiceExactly();
        A.CallTo(() => _music.SuggestSpelling(A<string>._)).MustNotHaveHappened();
    }

    [Theory]
    [InlineData(10, 5, false)]
    [InlineData(11, 5, true)]
    [InlineData(25, 15, true)]
    [InlineData(25, 20, true)]
    [InlineData(24, 20, false)]
    public async Task SearchAsync_Window_NextPageWhenMoreArtistsOrAFullWindow(int found, int offset, bool expected)
    {
        // Arrange: MusicBrainz may have more artists after a full window.
        Found("Metallica", Enumerable.Range(1, found).Select(n => (MusicArtistBase)SearchArtist.Numbered($"Artist {n}", n)).ToArray());

        // Act
        var result = await _search.SearchAsync("Metallica", offset, PageSize, ArtistSearchMode.Page);

        // Assert
        result.HasNextPage.ShouldBe(expected);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(4, false)]
    public async Task SearchAsync_PageAfterTheWindow_MusicBrainzInItsOrder(int found, bool hasNextPage)
    {
        // Arrange
        var artists = Enumerable.Range(26, found).Select(n => (MusicArtistBase)SearchArtist.Numbered($"Artist {n}", n)).ToArray();
        A.CallTo(() => _music.SearchArtistsByName("Metallica", A<ScoreType>._, PageSize, ArtistSearch.Window)).Returns(artists);

        // Act
        var result = await _search.SearchAsync("Metallica", ArtistSearch.Window, PageSize, ArtistSearchMode.Page);

        // Assert
        result.Artists.ShouldBe(artists);
        (result.Text, result.Kind, result.HasNextPage, result.Confident).ShouldBe(("Metallica", ArtistSearchKind.Typed, hasNextPage, (MusicArtistBase?)null));
        A.CallTo(() => _music.GetArtistListeners(A<IReadOnlyCollection<string>>._, A<bool>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task SearchAsync_MusicBrainzAndWikidataDown_Unavailable()
    {
        // Arrange
        A.CallTo(() => _music.SearchArtistsByName("Metallica", A<ScoreType>._, ArtistSearch.Window, 0))
            .ThrowsAsync(new MusicServiceUnavailableException("MusicBrainz", new HttpRequestException("503")));

        // Act, Assert
        (await Should.ThrowAsync<MusicServiceUnavailableException>(() => _search.SearchAsync("Metallica", 0, PageSize, ArtistSearchMode.NewSearch)))
            .Service.ShouldBe("MusicBrainz");
    }

    [Fact]
    public async Task SearchAsync_ArtistsWithoutMbid_NotAskedForListeners()
    {
        // Arrange
        Found("Metallica", new SearchArtist("Metallica", string.Empty), Metallica);

        // Act
        await _search.SearchAsync("Metallica", 0, PageSize, ArtistSearchMode.NewSearch);

        // Assert
        A.CallTo(() => _music.GetArtistListeners(A<IReadOnlyCollection<string>>.That.IsSameSequenceAs(Metallica.MBID!), false)).MustHaveHappenedOnceExactly();
    }

    private void Found(string text, params MusicArtistBase[] artists)
    {
        A.CallTo(() => _music.SearchArtistsByName(text, A<ScoreType>._, ArtistSearch.Window, 0)).Returns(artists);
    }

    private void Listeners(params (SearchArtist Artist, long Count)[] listeners)
    {
        A.CallTo(() => _music.GetArtistListeners(A<IReadOnlyCollection<string>>._, A<bool>._))
            .Returns(listeners.ToDictionary(x => x.Artist.MBID!, x => x.Count));
    }

    private static string Labels(ArtistSearchResult result)
    {
        return string.Join(" | ", result.Artists.Cast<SearchArtist>().Select(x => x.Label));
    }
}
