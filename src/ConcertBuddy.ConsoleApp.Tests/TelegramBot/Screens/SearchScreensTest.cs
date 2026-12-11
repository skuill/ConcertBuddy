using ConcertBuddy.ConsoleApp.TelegramBot.Callback;
using ConcertBuddy.ConsoleApp.TelegramBot.Command.Abstract;
using ConcertBuddy.ConsoleApp.TelegramBot.Handler;
using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using FakeItEasy;
using Microsoft.Extensions.Options;
using MusicSearcher;
using MusicSearcher.Model;
using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicBrainz;
using MusicSearcher.MusicService;
using MusicSearcher.Search;
using Shouldly;

namespace ConcertBuddy.ConsoleApp.Tests.TelegramBot.Screens;

public class SearchScreensTest
{
    private readonly IMusicSearcherClient _music = A.Fake<IMusicSearcherClient>();
    private readonly CallbackCodec _codec = new();
    private readonly SearchScreens _screens;

    public SearchScreensTest()
    {
        _screens = new SearchScreens(new ArtistSearch(_music), _codec, new ArtistScreens(_music, _codec, Options.Create(new Configuration()), new BotIdentity()));
        Listeners();
        A.CallTo(() => _music.SuggestSpelling(A<string>._)).Returns((string?)null);
        A.CallTo(() => _music.SearchArtistsBySimilarName(A<string>._, A<int>._)).Returns(Array.Empty<MusicArtistBase>());
    }

    [Fact]
    public async Task SearchAsync_FullPage_ListWithNextPage()
    {
        // Arrange
        Returns("Metallica", TestArtist.Metallica(), TestArtist.Numbered(2), TestArtist.Numbered(3), TestArtist.Numbered(4), TestArtist.Numbered(5), TestArtist.Numbered(6));

        // Act
        var result = await _screens.SearchAsync("Metallica", 0);

        // Assert
        result.Result.ShouldBe(CommandResult.Found);
        ScreenDump.Of(result.Screen).ShouldBe("""
            Choose the artist for <b>Metallica</b>:
            ---
            🇺🇸 Metallica · Group · United States · 1981 - → c|65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab|0|Metallica
            🎤 Artist 2 · Person → c|00000000-0000-0000-0000-000000000002|0|Metallica
            🎤 Artist 3 · Person → c|00000000-0000-0000-0000-000000000003|0|Metallica
            🎤 Artist 4 · Person → c|00000000-0000-0000-0000-000000000004|0|Metallica
            🎤 Artist 5 · Person → c|00000000-0000-0000-0000-000000000005|0|Metallica
            ❌ → /delete | ➡️ → s|5|Metallica
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("Metallica")]
    [InlineData("  metallica ")]
    [InlineData("METALLICA!")]
    public async Task SearchAsync_NewSearchOneArtistWithTheName_CardAtOnceWithNotThisArtist(string text)
    {
        // Arrange
        Returns(text, TestArtist.Metallica(), TestArtist.Numbered(2));
        A.CallTo(() => _music.SearchArtistByMBID(TestArtist.MetallicaMbid)).Returns(new MusicArtist(TestArtist.Metallica()));

        // Act
        var result = await _screens.SearchAsync(text, 0, newSearch: true);

        // Assert
        result.Result.ShouldBe(CommandResult.Found);
        ScreenDump.Of(result.Screen).ShouldBe($"""
            🇺🇸 <b>Metallica</b>
            Group · United States · 1981 -
            ---
            📝 Setlists → l|{TestArtist.MetallicaMbid}|1 [Primary] | 📅 Upcoming → u|{TestArtist.MetallicaMbid}
            🔄 Not this artist? → s|0|{text} | ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task SearchAsync_NewSearchInAGroup_ListEvenWithOneArtistOfTheName()
    {
        // Arrange (#14): in a group the chosen artist is posted for everyone, so the user always chooses.
        Returns("metallica", TestArtist.Metallica(), TestArtist.Numbered(2));

        // Act
        var result = await _screens.SearchAsync("metallica", 0, newSearch: true, opensCard: false);

        // Assert
        result.Result.ShouldBe(CommandResult.Found);
        result.Screen.Html.ShouldBe("Choose the artist for <b>metallica</b>:");
        A.CallTo(() => _music.SearchArtistByMBID(A<string>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task SearchAsync_NewSearchTwoArtistsWithTheName_ListWithoutTheCard()
    {
        // Arrange
        Returns("Metallica", TestArtist.Metallica(), TestArtist.Namesake(2));

        // Act
        var result = await _screens.SearchAsync("Metallica", 0, newSearch: true);

        // Assert
        result.Screen.Html.ShouldBe("Choose the artist for <b>Metallica</b>:");
        A.CallTo(() => _music.SearchArtistByMBID(A<string>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task SearchAsync_NewSearchNamesakeMuchLessListened_CardOfTheListenedOneAtOnce()
    {
        // Arrange (#49): the namesake comes first at MusicBrainz, the listeners of ListenBrainz decide.
        var namesake = TestArtist.Namesake(2);
        Returns("Metallica", namesake, TestArtist.Metallica());
        Listeners((TestArtist.MetallicaMbid, 1_000_000), (namesake.MBID!, 100));
        A.CallTo(() => _music.SearchArtistByMBID(TestArtist.MetallicaMbid)).Returns(new MusicArtist(TestArtist.Metallica()));

        // Act
        var result = await _screens.SearchAsync("Metallica", 0, newSearch: true);

        // Assert
        result.Result.ShouldBe(CommandResult.Found);
        result.Screen.Html.ShouldStartWith("🇺🇸 <b>Metallica</b>");
        A.CallTo(() => _music.GetArtistListeners(A<IReadOnlyCollection<string>>.That.IsSameSequenceAs(namesake.MBID!, TestArtist.MetallicaMbid), false))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task SearchAsync_NamesakesInTheList_MoreListenedFirst()
    {
        // Arrange (#49)
        var namesake = TestArtist.Namesake(2);
        Returns("Metallica", namesake, TestArtist.Numbered(3), TestArtist.Metallica());
        Listeners((TestArtist.MetallicaMbid, 1_000), (namesake.MBID!, 500));

        // Act
        var result = await _screens.SearchAsync("Metallica", 0);

        // Assert: the names first, then the rest in the order of MusicBrainz.
        result.Screen.Keyboard.InlineKeyboard.Select(row => row.First().CallbackData).ShouldBe(new[]
        {
            $"c|{TestArtist.MetallicaMbid}|0|Metallica",
            $"c|{namesake.MBID}|0|Metallica",
            "c|00000000-0000-0000-0000-000000000003|0|Metallica",
            "/delete",
        });
    }

    [Fact]
    public async Task SearchAsync_PageOrBackToTheResults_ListEvenWithOneArtistOfTheName()
    {
        // Arrange: "Not this artist?" and "Results" lead here, they must not open the card again.
        Returns("Metallica", TestArtist.Metallica(), TestArtist.Numbered(2));

        // Act
        var result = await _screens.SearchAsync("Metallica", 0);

        // Assert
        result.Screen.Html.ShouldBe("Choose the artist for <b>Metallica</b>:");
        A.CallTo(() => _music.SearchArtistByMBID(A<string>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task SearchAsync_NothingInTheTypedLayout_DidYouMeanListOfTheOtherLayout()
    {
        // Arrange
        Returns("ьуефддшсф");
        Returns("metallica", TestArtist.Metallica(), TestArtist.Numbered(2));

        // Act
        var result = await _screens.SearchAsync("ьуефддшсф", 0, newSearch: true);

        // Assert: the list of the swapped text, its buttons lead back to it; no card at once, the user did not type it.
        result.Result.ShouldBe(CommandResult.Found);
        ScreenDump.Of(result.Screen).ShouldBe("""
            🤔 No artist named <b>ьуефддшсф</b>. Did you mean <b>metallica</b>?
            ---
            🇺🇸 Metallica · Group · United States · 1981 - → c|65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab|0|metallica
            🎤 Artist 2 · Person → c|00000000-0000-0000-0000-000000000002|0|metallica
            ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task SearchAsync_NothingInBothLayouts_NotFoundForTheTypedText()
    {
        // Arrange
        Returns("Metalica");
        Returns("ьуефдшсф");

        // Act
        var result = await _screens.SearchAsync("Metalica", 0, newSearch: true);

        // Assert
        result.Result.ShouldBe(CommandResult.NotFound);
        result.Screen.Html.ShouldStartWith("🤷 Nothing found for <b>Metalica</b>.");
        A.CallTo(() => _music.SearchArtistsByName("ьуефдшсф", A<ScoreType>._, ArtistSearch.Window, 0)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _music.SuggestSpelling("Metalica")).MustHaveHappenedOnceExactly();
        A.CallTo(() => _music.SearchArtistsBySimilarName("Metalica", ArtistSearch.Window)).MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task SearchAsync_NoArtistCloseButASpelling_DidYouMeanListOfTheSpelling()
    {
        // Arrange (#49): the typed text found only other names, Wikipedia knows the spelling.
        Returns("metalika", TestArtist.Numbered(3));
        A.CallTo(() => _music.SuggestSpelling("metalika")).Returns("metallica");
        Returns("metallica", TestArtist.Metallica(), TestArtist.Numbered(2));

        // Act
        var result = await _screens.SearchAsync("metalika", 0, newSearch: true);

        // Assert: no card at once, the user did not type the name.
        result.Result.ShouldBe(CommandResult.Found);
        ScreenDump.Of(result.Screen).ShouldBe("""
            🤔 No artist named <b>metalika</b>. Did you mean <b>metallica</b>?
            ---
            🇺🇸 Metallica · Group · United States · 1981 - → c|65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab|0|metallica
            🎤 Artist 2 · Person → c|00000000-0000-0000-0000-000000000002|0|metallica
            ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task SearchAsync_OnlySimilarNamesClose_CloseNamesOnOnePage()
    {
        // Arrange (#49): neither the other layout nor Wikipedia help, a typo per word finds the name.
        Returns("Metallicca", TestArtist.Numbered(3));
        A.CallTo(() => _music.SearchArtistsBySimilarName("Metallicca", ArtistSearch.Window))
            .Returns(new MusicArtistBase[] { TestArtist.Numbered(2), TestArtist.Metallica(), TestArtist.Numbered(4), TestArtist.Numbered(5), TestArtist.Numbered(6), TestArtist.Numbered(7) });

        // Act
        var result = await _screens.SearchAsync("Metallicca", 0, newSearch: true);

        // Assert: the close name first; the buttons keep the typed text; no next page, it would search the typed text.
        result.Result.ShouldBe(CommandResult.Found);
        ScreenDump.Of(result.Screen).ShouldBe("""
            🤔 No artist named <b>Metallicca</b>. Close names:
            ---
            🇺🇸 Metallica · Group · United States · 1981 - → c|65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab|0|Metallicca
            🎤 Artist 2 · Person → c|00000000-0000-0000-0000-000000000002|0|Metallicca
            🎤 Artist 4 · Person → c|00000000-0000-0000-0000-000000000004|0|Metallicca
            🎤 Artist 5 · Person → c|00000000-0000-0000-0000-000000000005|0|Metallicca
            🎤 Artist 6 · Person → c|00000000-0000-0000-0000-000000000006|0|Metallicca
            ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task SearchAsync_NextPageWithNothing_NoOtherSpellings()
    {
        // Arrange
        Returns("Metalica", TestArtist.Numbered(1), TestArtist.Numbered(2), TestArtist.Numbered(3), TestArtist.Numbered(4), TestArtist.Numbered(5));

        // Act
        var result = await _screens.SearchAsync("Metalica", 5);

        // Assert
        result.Result.ShouldBe(CommandResult.NotFound);
        A.CallTo(() => _music.SearchArtistsByName("ьуефдшсф", A<ScoreType>._, A<int>._, A<int>._)).MustNotHaveHappened();
        A.CallTo(() => _music.SuggestSpelling(A<string>._)).MustNotHaveHappened();
        A.CallTo(() => _music.SearchArtistsBySimilarName(A<string>._, A<int>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task SearchAsync_OtherLayoutBusy_TryAgainTheTypedText()
    {
        // Arrange
        Returns("ьуефддшсф");
        A.CallTo(() => _music.SearchArtistsByName("metallica", A<ScoreType>._, ArtistSearch.Window, 0))
            .ThrowsAsync(new MusicServiceUnavailableException("MusicBrainz", new HttpRequestException("503")));

        // Act
        var result = await _screens.SearchAsync("ьуефддшсф", 0, newSearch: true);

        // Assert
        result.Result.ShouldBe(CommandResult.Unavailable);
        result.Screen.Keyboard.InlineKeyboard.First().First().CallbackData.ShouldBe("n|0|ьуефддшсф");
    }

    [Fact]
    public async Task SearchAsync_MusicBrainzBusyListFromWikidata_DescriptionsAndNoteUnderTheTitle()
    {
        // Arrange: MusicSearcherClient gave the artists of Wikidata (#91, #100): names, MBIDs and descriptions.
        Returns("Metallica",
            new MusicArtist(new TestArtist { Service = MusicServiceType.Wikipedia, NameValue = "Metallica", MbidValue = TestArtist.MetallicaMbid, DescriptionValue = "American heavy metal band" }),
            new MusicArtist(new TestArtist { Service = MusicServiceType.Wikipedia, NameValue = "Metallica Tribute", MbidValue = "00000000-0000-0000-0000-000000000002" }));

        // Act
        var result = await _screens.SearchAsync("Metallica", 0);

        // Assert
        result.Result.ShouldBe(CommandResult.Found);
        ScreenDump.Of(result.Screen).ShouldBe("""
            Choose the artist for <b>Metallica</b>:
            <i>MusicBrainz is busy, so this comes from Wikidata.</i>
            ---
            🎤 Metallica · American heavy metal band → c|65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab|0|Metallica
            🎤 Metallica Tribute → c|00000000-0000-0000-0000-000000000002|0|Metallica
            ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task SearchAsync_LastPage_PageNumberAndBackButton()
    {
        // Arrange
        Returns("Metallica", TestArtist.Numbered(1), TestArtist.Numbered(2), TestArtist.Numbered(3), TestArtist.Numbered(4), TestArtist.Numbered(5), TestArtist.Numbered(6));

        // Act
        var result = await _screens.SearchAsync("Metallica", 5);

        // Assert
        result.Result.ShouldBe(CommandResult.Found);
        ScreenDump.Of(result.Screen).ShouldBe("""
            Choose the artist for <b>Metallica</b> (page 2):
            ---
            🎤 Artist 6 · Person → c|00000000-0000-0000-0000-000000000006|5|Metallica
            ⬅️ → s|0|Metallica | ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task SearchAsync_PageAfterTheWindow_NextArtistsOfMusicBrainz()
    {
        // Arrange (#49): the first five pages come from one request, later ones from MusicBrainz in its order.
        A.CallTo(() => _music.SearchArtistsByName("Metallica", A<ScoreType>._, SearchScreens.PageSize, ArtistSearch.Window))
            .Returns(new MusicArtistBase[] { TestArtist.Numbered(26), TestArtist.Numbered(27), TestArtist.Numbered(28), TestArtist.Numbered(29), TestArtist.Numbered(30) });

        // Act
        var result = await _screens.SearchAsync("Metallica", ArtistSearch.Window);

        // Assert
        result.Result.ShouldBe(CommandResult.Found);
        result.Screen.Html.ShouldBe("Choose the artist for <b>Metallica</b> (page 6):");
        result.Screen.Keyboard.InlineKeyboard.Last().Select(button => button.CallbackData).ShouldBe(new[] { "s|20|Metallica", "/delete", "s|30|Metallica" });
        A.CallTo(() => _music.SearchArtistsByName(A<string>._, A<ScoreType>._, ArtistSearch.Window, 0)).MustNotHaveHappened();
        A.CallTo(() => _music.GetArtistListeners(A<IReadOnlyCollection<string>>._, A<bool>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task SearchAsync_NothingFound_TipsAndExamples()
    {
        // Arrange
        Returns("<Metalica>");

        // Act
        var result = await _screens.SearchAsync("<Metalica>", 0);

        // Assert
        result.Result.ShouldBe(CommandResult.NotFound);
        ScreenDump.Of(result.Screen).ShouldBe("""
            🤷 Nothing found for <b>&lt;Metalica&gt;</b>.

            • Check the spelling
            • Send the name of the band, not of a song
            • Try the original spelling (Кино, not Kino)

            Or try one of these:
            ---
            Metallica → n|0|Metallica | Linkin Park → n|0|Linkin Park
            Foo Fighters → n|0|Foo Fighters | Ed Sheeran → n|0|Ed Sheeran
            ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task SearchAsync_EmptyNextPage_NoMoreAndBack()
    {
        // Arrange
        Returns("Metallica", TestArtist.Metallica(), TestArtist.Numbered(2), TestArtist.Numbered(3), TestArtist.Numbered(4), TestArtist.Numbered(5));

        // Act
        var result = await _screens.SearchAsync("Metallica", 10);

        // Assert
        result.Result.ShouldBe(CommandResult.NotFound);
        ScreenDump.Of(result.Screen).ShouldBe("""
            No more artists for <b>Metallica</b>.
            ---
            ⬅️ → s|5|Metallica | ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task SearchAsync_MusicBrainzDown_TryAgainTheSamePage()
    {
        // Arrange
        A.CallTo(() => _music.SearchArtistsByName("Metallica", A<ScoreType>._, ArtistSearch.Window, 0))
            .ThrowsAsync(new MusicServiceUnavailableException("MusicBrainz", new HttpRequestException("503")));

        // Act
        var result = await _screens.SearchAsync("Metallica", 5);

        // Assert
        result.Result.ShouldBe(CommandResult.Unavailable);
        ScreenDump.Of(result.Screen).ShouldBe("""
            ⚠️ MusicBrainz is busy or down right now. It is not your query: try again in a minute.
            ---
            🔄 Try again → n|5|Metallica [Primary] | ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task SearchAsync_OtherError_NotHidden()
    {
        // Arrange: a bug is not "service unavailable", the update handler logs it as an error.
        A.CallTo(() => _music.SearchArtistsByName(A<string>._, A<ScoreType>._, A<int>._, A<int>._)).ThrowsAsync(new InvalidOperationException("bug"));

        // Act & Assert
        await Should.ThrowAsync<InvalidOperationException>(() => _screens.SearchAsync("Metallica", 0));
    }

    [Fact]
    public async Task SearchAsync_LongText_ButtonsKeepItInMemory()
    {
        // Arrange
        var text = "The Very Long Name Of A Band That Does Not Fit Into The Button";
        Returns(text, TestArtist.Metallica());

        // Act
        var result = await _screens.SearchAsync(text, 0);

        // Assert
        var data = result.Screen.Keyboard.InlineKeyboard.First().Single().CallbackData!;
        data.ShouldStartWith("~");
        _codec.TryDecode(data, out var payload).ShouldBeTrue();
        payload.ShouldBe(new CallbackPayload(CallbackActions.Choose, $"{TestArtist.MetallicaMbid}|0|{text}"));
    }

    [Fact]
    public void Searching_Text_Encoded()
    {
        ScreenDump.Of(SearchScreens.Searching("AC&DC")).ShouldBe("🔍 Searching for <b>AC&amp;DC</b>…\n---\npreview: none");
    }

    [Theory]
    [InlineData("  Metallica  ", "Metallica")]
    [InlineData("", "")]
    public void CleanText_Spaces_Trimmed(string text, string expected)
    {
        SearchScreens.CleanText(text).ShouldBe(expected);
    }

    [Fact]
    public void CleanText_VeryLong_Shortened()
    {
        SearchScreens.CleanText(new string('x', 500)).Length.ShouldBe(SearchScreens.MaxSearchTextLength + 1);
    }

    /// <summary>
    /// The artists of the one request of the search (#49): the first <see cref="ArtistSearch.Window"/> of MusicBrainz.
    /// </summary>
    private void Returns(string text, params MusicArtistBase[] artists)
    {
        A.CallTo(() => _music.SearchArtistsByName(text, A<ScoreType>._, ArtistSearch.Window, 0)).Returns(artists);
    }

    private void Listeners(params (string Mbid, long Count)[] listeners)
    {
        A.CallTo(() => _music.GetArtistListeners(A<IReadOnlyCollection<string>>._, A<bool>._))
            .Returns(listeners.ToDictionary(x => x.Mbid, x => x.Count));
    }
}
