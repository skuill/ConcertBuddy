using ConcertBuddy.ConsoleApp.TelegramBot.Callback;
using ConcertBuddy.ConsoleApp.TelegramBot.Command.Abstract;
using ConcertBuddy.ConsoleApp.TelegramBot.Handler;
using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using FakeItEasy;
using Microsoft.Extensions.Options;
using MusicSearcher;
using MusicSearcher.Model;
using MusicSearcher.MusicService;
using Shouldly;

namespace ConcertBuddy.ConsoleApp.Tests.TelegramBot.Screens;

public class ArtistScreensTest
{
    private const string Mbid = TestArtist.MetallicaMbid;
    private static readonly Uri ArticleUrl = new("https://en.wikipedia.org/wiki/Metallica");

    private readonly IMusicSearcherClient _music = A.Fake<IMusicSearcherClient>();
    private readonly CallbackCodec _codec = new();

    [Fact]
    public async Task CardAsync_FromSearch_CardWithPreviewShortBiographyAndResults()
    {
        // Arrange
        var wikipedia = new TestArtist
        {
            Service = MusicServiceType.Wikipedia,
            NameValue = "Metallica",
            BiographyValue = $"Metallica {new string('a', 700)}",
            ExternalUrlValue = ArticleUrl,
        };
        Returns(new MusicArtist(new List<MusicSearcher.Model.Abstract.MusicArtistBase> { TestArtist.Metallica(), wikipedia }));

        // Act
        var result = await CreateScreens(topTracks: true).CardAsync(Mbid, 5, "metallica");

        // Assert: the biography is one long word here, so it is cut right at the limit.
        result.Result.ShouldBe(CommandResult.Found);
        ScreenDump.Of(result.Screen).ShouldBe($"""
            🇺🇸 <b>Metallica</b>
            Group · United States · 1981 -
            <blockquote expandable>Metallica {new string('a', ArtistScreens.MaxBiographyLength - 10)}…</blockquote>
            ---
            📝 Setlists → l|{Mbid}|1 [Primary] | 📅 Upcoming → u|{Mbid}
            📖 Full biography → b|{Mbid} | 📻 Top tracks → o|{Mbid}
            ⬅️ Results → s|5|metallica | ❌ → /delete
            preview: https://en.wikipedia.org/wiki/Metallica
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task CardAsync_ShortBiography_WholeOnTheCardWithoutFullBiography()
    {
        // Arrange
        var wikipedia = new TestArtist
        {
            Service = MusicServiceType.Wikipedia,
            BiographyValue = $"{new string('a', ArtistScreens.MaxBiographyLength)}\n",
            ExternalUrlValue = ArticleUrl,
        };
        Returns(new MusicArtist(new List<MusicSearcher.Model.Abstract.MusicArtistBase> { TestArtist.Metallica(), wikipedia }));

        // Act
        var result = await CreateScreens(topTracks: false).CardAsync(Mbid, 0, "");

        // Assert
        ScreenDump.Of(result.Screen).ShouldBe($"""
            🇺🇸 <b>Metallica</b>
            Group · United States · 1981 -
            <blockquote expandable>{new string('a', ArtistScreens.MaxBiographyLength)}</blockquote>
            ---
            📝 Setlists → l|{Mbid}|1 [Primary] | 📅 Upcoming → u|{Mbid}
            ❌ → /delete
            preview: https://en.wikipedia.org/wiki/Metallica
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task CardAsync_NoWikipediaNoTopTracks_OnlyMusicBrainzData()
    {
        // Arrange
        Returns(new MusicArtist(TestArtist.Metallica()));

        // Act
        var result = await CreateScreens(topTracks: false).CardAsync(Mbid, 0, "");

        // Assert
        ScreenDump.Of(result.Screen).ShouldBe($"""
            🇺🇸 <b>Metallica</b>
            Group · United States · 1981 -
            ---
            📝 Setlists → l|{Mbid}|1 [Primary] | 📅 Upcoming → u|{Mbid}
            ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task CardAsync_MusicBrainzBusyCardFromWikipedia_DescriptionAndNote()
    {
        // Arrange: MusicSearcherClient gave the card of Wikipedia alone (#91, #100).
        var wikipedia = new TestArtist
        {
            Service = MusicServiceType.Wikipedia,
            NameValue = "Metallica",
            MbidValue = Mbid,
            DescriptionValue = "American heavy metal band",
            BiographyValue = "Metallica is an American heavy metal band.",
            ExternalUrlValue = ArticleUrl,
        };
        Returns(new MusicArtist(wikipedia));

        // Act
        var result = await CreateScreens(topTracks: true).CardAsync(Mbid, 0, "metallica");

        // Assert
        result.Result.ShouldBe(CommandResult.Found);
        ScreenDump.Of(result.Screen).ShouldBe($"""
            🎤 <b>Metallica</b>
            American heavy metal band
            <i>MusicBrainz is busy, so this comes from Wikipedia.</i>
            <blockquote expandable>Metallica is an American heavy metal band.</blockquote>
            ---
            📝 Setlists → l|{Mbid}|1 [Primary] | 📅 Upcoming → u|{Mbid}
            📻 Top tracks → o|{Mbid}
            ⬅️ Results → s|0|metallica | ❌ → /delete
            preview: https://en.wikipedia.org/wiki/Metallica
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task CardAsync_NameOnly_NoDescriptionLine()
    {
        // Arrange
        Returns(new MusicArtist(new TestArtist { NameValue = "<Nobody>", MbidValue = Mbid }));

        // Act
        var result = await CreateScreens(topTracks: false).CardAsync(Mbid, 0, "");

        // Assert
        result.Screen.Html.ShouldBe("🎤 <b>&lt;Nobody&gt;</b>");
    }

    [Fact]
    public async Task CardAsync_MusicBrainzHasNoSuchArtist_NotFoundWithResults()
    {
        // Arrange
        Returns(new MusicArtist());

        // Act
        var result = await CreateScreens(topTracks: false).CardAsync(Mbid, 0, "metallica");

        // Assert
        result.Result.ShouldBe(CommandResult.NotFound);
        ScreenDump.Of(result.Screen).ShouldBe("""
            🤷 MusicBrainz does not have this artist any more. Try the search again.
            ---
            ⬅️ Results → s|0|metallica | ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task PostedCardAsync_FromThePrivateList_CardWithoutTheWayBackToTheSearch()
    {
        // Arrange (#14): the search was seen only by the one who asked, the card goes to everyone.
        Returns(new MusicArtist(TestArtist.Metallica()));

        // Act
        var result = await CreateScreens(topTracks: false).PostedCardAsync(Mbid, 5, "metallica");

        // Assert
        result.Result.ShouldBe(CommandResult.Found);
        ScreenDump.Of(result.Screen).ShouldBe($"""
            🇺🇸 <b>Metallica</b>
            Group · United States · 1981 -
            ---
            📝 Setlists → l|{Mbid}|1 [Primary] | 📅 Upcoming → u|{Mbid}
            ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task PostedCardAsync_MusicBrainzDown_TryAgainChoosesTheArtistAgain()
    {
        // Arrange: the busy screen stays in the private list; its Try again must post the card once it loads.
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).ThrowsAsync(new MusicServiceUnavailableException("MusicBrainz", new TimeoutException()));

        // Act
        var result = await CreateScreens(topTracks: false).PostedCardAsync(Mbid, 5, "metallica");

        // Assert
        result.Result.ShouldBe(CommandResult.Unavailable);
        ScreenDump.Of(result.Screen).ShouldBe($"""
            ⚠️ MusicBrainz is busy or down right now. It is not your query: try again in a minute.
            ---
            🔄 Try again → c|{Mbid}|5|metallica [Primary] | ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task PostedCardAsync_MusicBrainzHasNoSuchArtist_NotFoundWithResultsOfThePrivateList()
    {
        // Arrange
        Returns(new MusicArtist());

        // Act
        var result = await CreateScreens(topTracks: false).PostedCardAsync(Mbid, 5, "metallica");

        // Assert
        result.Result.ShouldBe(CommandResult.NotFound);
        ScreenDump.Of(result.Screen).ShouldBe("""
            🤷 MusicBrainz does not have this artist any more. Try the search again.
            ---
            ⬅️ Results → s|5|metallica | ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task CardAsync_MusicBrainzDown_TryAgainTheSameCard()
    {
        // Arrange
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).ThrowsAsync(new MusicServiceUnavailableException("MusicBrainz", new TimeoutException()));

        // Act
        var result = await CreateScreens(topTracks: false).CardAsync(Mbid, 5, "metallica");

        // Assert
        result.Result.ShouldBe(CommandResult.Unavailable);
        ScreenDump.Of(result.Screen).ShouldBe($"""
            ⚠️ MusicBrainz is busy or down right now. It is not your query: try again in a minute.
            ---
            🔄 Try again → a|{Mbid}|5|metallica [Primary] | ❌ → /delete
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task BiographyAsync_Lead_RichParagraphsAndWikipediaCredit()
    {
        // Arrange
        var wikipedia = new TestArtist
        {
            Service = MusicServiceType.Wikipedia,
            BiographyValue = "Metallica is a band & more.\n\nFormed in 1981.  \n",
            ExternalUrlValue = ArticleUrl,
        };
        Returns(new MusicArtist(new List<MusicSearcher.Model.Abstract.MusicArtistBase> { TestArtist.Metallica(), wikipedia }));

        // Act
        var result = await CreateScreens(topTracks: true).BiographyAsync(Mbid);

        // Assert
        result.Result.ShouldBe(CommandResult.Found);
        result.Screen.IsRich.ShouldBeTrue();
        ScreenDump.Of(result.Screen).ShouldBe($"""
            <h3>📖 Metallica</h3><p>Metallica is a band &amp; more.</p><p>Formed in 1981.</p><footer>The start of the <a href="https://en.wikipedia.org/wiki/Metallica">Wikipedia article</a>, text under CC BY-SA 4.0</footer>
            ---
            ⬅️ Artist → a|{Mbid}|0|
            preview: none
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task BiographyAsync_NoArticleLink_TextWithoutCredit()
    {
        // Arrange: the biography without a Wikipedia page comes from another service.
        Returns(new MusicArtist(new TestArtist { NameValue = "Metallica", BiographyValue = "Short summary." }));

        // Act
        var result = await CreateScreens(topTracks: false).BiographyAsync(Mbid);

        // Assert
        result.Screen.Html.ShouldBe("<h3>📖 Metallica</h3><p>Short summary.</p>");
    }

    [Fact]
    public async Task BiographyAsync_NoBiography_NotFoundPlainScreen()
    {
        // Arrange
        Returns(new MusicArtist(TestArtist.Metallica()));

        // Act
        var result = await CreateScreens(topTracks: false).BiographyAsync(Mbid);

        // Assert
        result.Result.ShouldBe(CommandResult.NotFound);
        result.Screen.IsRich.ShouldBeFalse();
        result.Screen.Html.ShouldBe("📖 Wikipedia has no article about <b>Metallica</b> yet.");
    }

    [Fact]
    public async Task BiographyAsync_MusicBrainzDown_TryAgainTheBiography()
    {
        // Arrange
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).ThrowsAsync(new MusicServiceUnavailableException("MusicBrainz", new TimeoutException()));

        // Act
        var result = await CreateScreens(topTracks: false).BiographyAsync(Mbid);

        // Assert
        result.Result.ShouldBe(CommandResult.Unavailable);
        result.Screen.Keyboard.InlineKeyboard.First().First().CallbackData.ShouldBe($"b|{Mbid}");
    }

    [Fact]
    public void SharedCard_SearchResult_LightCardWithOpenInTheBot()
    {
        // Act
        var card = CreateScreens(topTracks: true).SharedCard(TestArtist.Metallica());

        // Assert: no services asked, the search result is all the card needs.
        ScreenDump.Of(card).ShouldBe($"""
            title: 🇺🇸 Metallica
            description: Group · United States · 1981 -
            🇺🇸 <b>Metallica</b>
            Group · United States · 1981 -
            ---
            🎸 Open in ConcertBuddy → https://t.me/test_bot?start=a_{Mbid}
            preview: none
            """.ReplaceLineEndings("\n"));
        A.CallTo(_music).MustNotHaveHappened();
    }

    [Fact]
    public void SharedCard_BotDoesNotKnowItsUsername_NoButton()
    {
        // Act
        var card = CreateScreens(topTracks: false, username: null).SharedCard(TestArtist.Metallica());

        // Assert
        card.Keyboard.ShouldBeNull();
    }

    [Fact]
    public async Task SharedFullCardAsync_WithWikipedia_ShortBiographyAndTheArticleAsPreview()
    {
        // Arrange
        var wikipedia = new TestArtist
        {
            Service = MusicServiceType.Wikipedia,
            BiographyValue = $"Metallica {new string('a', 700)}",
            ExternalUrlValue = ArticleUrl,
        };
        Returns(new MusicArtist(new List<MusicSearcher.Model.Abstract.MusicArtistBase> { TestArtist.Metallica(), wikipedia }));

        // Act
        var card = await CreateScreens(topTracks: true).SharedFullCardAsync(Mbid);

        // Assert: the same short biography as on the card in the bot, and no buttons of the bot's screens.
        ScreenDump.Of(card!).ShouldBe($"""
            title: 🇺🇸 Metallica
            description: Group · United States · 1981 -
            🇺🇸 <b>Metallica</b>
            Group · United States · 1981 -
            <blockquote expandable>Metallica {new string('a', ArtistScreens.MaxBiographyLength - 10)}…</blockquote>
            ---
            🎸 Open in ConcertBuddy → https://t.me/test_bot?start=a_{Mbid}
            preview: https://en.wikipedia.org/wiki/Metallica
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task SharedFullCardAsync_NoWikipedia_NullAsNothingToAdd()
    {
        // Arrange
        Returns(new MusicArtist(TestArtist.Metallica()));

        // Act
        var card = await CreateScreens(topTracks: true).SharedFullCardAsync(Mbid);

        // Assert
        card.ShouldBeNull();
    }

    [Fact]
    public async Task SharedFullCardAsync_ArtistGone_Null()
    {
        // Arrange
        Returns(new MusicArtist());

        // Act
        var card = await CreateScreens(topTracks: true).SharedFullCardAsync(Mbid);

        // Assert
        card.ShouldBeNull();
    }

    [Fact]
    public async Task SharedFullCardAsync_MusicBrainzAndWikipediaDown_Throws()
    {
        // Arrange
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).ThrowsAsync(new MusicServiceUnavailableException("MusicBrainz", new TimeoutException()));

        // Act, Assert
        await Should.ThrowAsync<MusicServiceUnavailableException>(() => CreateScreens(topTracks: true).SharedFullCardAsync(Mbid));
    }

    [Theory]
    [InlineData(Mbid, true)]
    [InlineData("65F4F0C5-EF9E-490C-AEE3-909E7AE6B2AB", true)]
    [InlineData("65f4f0c5ef9e490caee3909e7ae6b2ab", false)]
    [InlineData("{65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab}", false)]
    [InlineData("metallica", false)]
    [InlineData("", false)]
    public void IsMbid_OnlyTheDashedForm(string text, bool expected)
    {
        ArtistScreens.IsMbid(text).ShouldBe(expected);
    }

    private void Returns(MusicArtist artist)
    {
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).Returns(artist);
    }

    private ArtistScreens CreateScreens(bool topTracks, string? username = "test_bot")
    {
        var configuration = topTracks ? new Configuration { ListenBrainzToken = "token" } : new Configuration();
        return new ArtistScreens(_music, _codec, Options.Create(configuration), new BotIdentity { Username = username });
    }
}
