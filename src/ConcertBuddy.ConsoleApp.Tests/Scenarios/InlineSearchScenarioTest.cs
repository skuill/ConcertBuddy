using ConcertBuddy.ConsoleApp.TelegramBot.Handler;
using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using ConcertBuddy.ConsoleApp.Tests.Host;
using ConcertBuddy.ConsoleApp.Tests.TelegramBot.Screens;
using FakeItEasy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MusicSearcher;
using MusicSearcher.Model;
using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicBrainz;
using MusicSearcher.MusicService;
using MusicSearcher.Search;
using Shouldly;
using System.Text.Json.Nodes;

namespace ConcertBuddy.ConsoleApp.Tests.Scenarios;

/// <summary>
/// Inline search by name (#14): "@bot metallica" in any chat lists light cards, the sent one gets the biography and the
/// Wikipedia preview, and its button opens the artist in the bot.
/// </summary>
public class InlineSearchScenarioTest : BotHostTestBase
{
    private const string Mbid = TestArtist.MetallicaMbid;
    private const string InlineMessageId = "BAAAAN4AAAAuNWE";

    private readonly IMusicSearcherClient _music = A.Fake<IMusicSearcherClient>();

    [Fact]
    public async Task InlineQuery_ArtistName_LightCardsFromTheSearchAlone()
    {
        // Arrange: an artist without an MBID cannot be opened later, so it is no result.
        A.CallTo(() => _music.SearchArtistsByName("metallica", A<ScoreType>._, ArtistSearch.Window, 0))
            .Returns(new MusicArtistBase[] { TestArtist.Metallica(), new TestArtist { NameValue = "No id" }, TestArtist.Namesake(2) });
        var telegram = new FakeTelegram(CreateInlineUpdate(1, " metallica "));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        var answer = telegram.RequestsOf("answerInlineQuery").Single();
        answer["inline_query_id"]!.GetValue<string>().ShouldBe("iq1");
        answer["cache_time"]!.GetValue<int>().ShouldBe(300);
        answer["is_personal"].ShouldBeNull();
        var results = answer["results"]!.AsArray();
        results.Select(result => result!["id"]!.GetValue<string>()).ShouldBe(new[] { $"a_{Mbid}", "a_00000000-0000-0000-0000-000000000002" });
        var first = results[0]!;
        first["type"]!.GetValue<string>().ShouldBe("article");
        first["title"]!.GetValue<string>().ShouldBe("🇺🇸 Metallica");
        first["description"]!.GetValue<string>().ShouldBe("Group · United States · 1981 -");
        var content = first["input_message_content"]!;
        content["message_text"]!.GetValue<string>().ShouldBe("🇺🇸 <b>Metallica</b>\nGroup · United States · 1981 -");
        content["parse_mode"]!.GetValue<string>().ShouldBe("HTML", StringCompareShould.IgnoreCase);
        content["link_preview_options"]!["is_disabled"]!.GetValue<bool>().ShouldBeTrue();
        var open = first["reply_markup"]!["inline_keyboard"]!.AsArray().Single()!.AsArray().Single()!;
        open["text"]!.GetValue<string>().ShouldBe("🎸 Open in ConcertBuddy");
        open["url"]!.GetValue<string>().ShouldBe($"https://t.me/test_bot?start=a_{Mbid}");
        HandledLines().Single().ShouldStartWith("Handled update: InlineQuery /search in Group chat from user -: Found in ");
        A.CallTo(() => _music.SearchArtistByMBID(A<string>._)).MustNotHaveHappened();
    }

    [Theory]
    [InlineData("")]
    [InlineData("m")]
    [InlineData(" m! ")]
    public async Task InlineQuery_LessThanTwoLetters_NoSearch(string query)
    {
        // Arrange
        var telegram = new FakeTelegram(CreateInlineUpdate(1, query));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        var answer = telegram.RequestsOf("answerInlineQuery").Single();
        answer["results"]!.AsArray().ShouldBeEmpty();
        answer["cache_time"]!.GetValue<int>().ShouldBe(300);
        HandledLines().Single().ShouldContain(": NotFound in ");
        NoMusicCalls();
    }

    [Fact]
    public async Task InlineQuery_TwoLetters_Searches()
    {
        // Arrange
        A.CallTo(() => _music.SearchArtistsByName("U2", A<ScoreType>._, ArtistSearch.Window, 0)).Returns(new MusicArtistBase[] { TestArtist.Numbered(2) });
        var telegram = new FakeTelegram(CreateInlineUpdate(1, "U2"));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.RequestsOf("answerInlineQuery").Single()["results"]!.AsArray().Count.ShouldBe(1);
    }

    [Fact]
    public async Task InlineQuery_NothingFound_NoResultsCached()
    {
        // Arrange
        A.CallTo(() => _music.SearchArtistsByName("qwzx", A<ScoreType>._, ArtistSearch.Window, 0)).Returns(Array.Empty<MusicArtistBase>());
        var telegram = new FakeTelegram(CreateInlineUpdate(1, "qwzx"));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        var answer = telegram.RequestsOf("answerInlineQuery").Single();
        answer["results"]!.AsArray().ShouldBeEmpty();
        answer["cache_time"]!.GetValue<int>().ShouldBe(300);
        HandledLines().Single().ShouldContain(": NotFound in ");
    }

    [Fact]
    public async Task InlineQuery_NoArtistClose_NoOtherSpellingsAndListenersFromTheCache()
    {
        // Arrange (#49): a query comes with every typed letter, so it asks no service more than the search.
        A.CallTo(() => _music.SearchArtistsByName("ьуефддшсф", A<ScoreType>._, ArtistSearch.Window, 0)).Returns(new MusicArtistBase[] { TestArtist.Numbered(2) });
        var telegram = new FakeTelegram(CreateInlineUpdate(1, "ьуефддшсф"));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.RequestsOf("answerInlineQuery").Single()["results"]!.AsArray().Count.ShouldBe(1);
        A.CallTo(() => _music.SearchArtistsByName(A<string>._, A<ScoreType>._, A<int>._, A<int>._)).MustHaveHappenedOnceExactly();
        A.CallTo(() => _music.SuggestSpelling(A<string>._)).MustNotHaveHappened();
        A.CallTo(() => _music.SearchArtistsBySimilarName(A<string>._, A<int>._)).MustNotHaveHappened();
        A.CallTo(() => _music.GetArtistListeners(A<IReadOnlyCollection<string>>._, false)).MustNotHaveHappened();
        A.CallTo(() => _music.GetArtistListeners(A<IReadOnlyCollection<string>>._, true)).MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task InlineQuery_MusicBrainzAndWikidataDown_NoResultsNotCached()
    {
        // Arrange
        A.CallTo(() => _music.SearchArtistsByName("metallica", A<ScoreType>._, ArtistSearch.Window, 0))
            .ThrowsAsync(new MusicServiceUnavailableException("MusicBrainz", new HttpRequestException("503")));
        var telegram = new FakeTelegram(CreateInlineUpdate(1, "metallica"));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        var answer = telegram.RequestsOf("answerInlineQuery").Single();
        answer["results"]!.AsArray().ShouldBeEmpty();
        answer["cache_time"]!.GetValue<int>().ShouldBe(0);
        HandledLines().Single().ShouldContain(": Unavailable in ");
    }

    [Fact]
    public async Task ChosenResult_Artist_TheSentCardGetsTheBiographyAndTheWikipediaPreview()
    {
        // Arrange
        ReturnsMetallicaWithWikipedia();
        var telegram = new FakeTelegram(CreateChosenUpdate(1, $"a_{Mbid}", InlineMessageId));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        var edit = telegram.Requests.Single();
        edit.Method.ShouldBe("editMessageText");
        edit.Body["inline_message_id"]!.GetValue<string>().ShouldBe(InlineMessageId);
        edit.Body["chat_id"].ShouldBeNull();
        edit.Body["text"]!.GetValue<string>().ShouldBe("🇺🇸 <b>Metallica</b>\nGroup · United States · 1981 -\n"
            + "<blockquote expandable>Metallica is an American heavy metal band.</blockquote>");
        edit.Body["parse_mode"]!.GetValue<string>().ShouldBe("HTML", StringCompareShould.IgnoreCase);
        var preview = edit.Body["link_preview_options"]!;
        preview["url"]!.GetValue<string>().ShouldBe("https://en.wikipedia.org/wiki/Metallica");
        preview["show_above_text"]!.GetValue<bool>().ShouldBeTrue();
        preview["prefer_large_media"]!.GetValue<bool>().ShouldBeTrue();
        edit.Body["reply_markup"]!["inline_keyboard"]![0]![0]!["url"]!.GetValue<string>().ShouldBe($"https://t.me/test_bot?start=a_{Mbid}");
        HandledLines().Single().ShouldStartWith("Handled update: ChosenInlineResult /artist in no chat from user -: Found in ");
    }

    [Fact]
    public async Task ChosenResult_NoInlineMessageId_NothingToEditNoLookup()
    {
        // Arrange
        var telegram = new FakeTelegram(CreateChosenUpdate(1, $"a_{Mbid}", inlineMessageId: null));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.ShouldBeEmpty();
        HandledLines().Single().ShouldContain(": NotFound in ");
        NoMusicCalls();
    }

    [Theory]
    [InlineData("4b48efd6")]
    [InlineData("a_metallica")]
    [InlineData("a_")]
    public async Task ChosenResult_NotAnArtist_Ignored(string resultId)
    {
        // Arrange: a shared setlist is reported too once inline feedback is on.
        var telegram = new FakeTelegram(CreateChosenUpdate(1, resultId, InlineMessageId));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.ShouldBeEmpty();
        HandledLines().Single().ShouldStartWith("Handled update: ChosenInlineResult none in no chat from user -: Found in ");
        NoMusicCalls();
    }

    [Fact]
    public async Task ChosenResult_UserKeySecretSet_LogsTheKeyOfTheSender()
    {
        // Arrange
        var telegram = new FakeTelegram(CreateChosenUpdate(1, "4b48efd6", InlineMessageId));
        using var host = CreateHost(telegram, services => services.AddScoped(_ => _music), "--Configuration:UserKeySecret=test-secret");
        var expectedKey = host.Services.GetRequiredService<UserKeys>().Get(TesterId);

        // Act
        await host.StartAsync(Token);
        await WaitUntil(() => HandledLines().Count == 1);
        await host.StopAsync(Token);

        // Assert
        expectedKey.ShouldNotBe(UserKeys.NoKey);
        HandledLines().Single().ShouldStartWith($"Handled update: ChosenInlineResult none in no chat from user {expectedKey}: Found in ");
    }

    [Fact]
    public async Task ChosenResult_MusicBrainzAndWikipediaDown_TheLightCardStays()
    {
        // Arrange
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).ThrowsAsync(new MusicServiceUnavailableException("MusicBrainz", new TimeoutException()));
        var telegram = new FakeTelegram(CreateChosenUpdate(1, $"a_{Mbid}", InlineMessageId));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.ShouldBeEmpty();
        HandledLines().Single().ShouldContain(": Unavailable in ");
    }

    [Fact]
    public async Task ChosenResult_NoWikipedia_NoEditAsNothingToAdd()
    {
        // Arrange
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).Returns(new MusicArtist(TestArtist.Metallica()));
        var telegram = new FakeTelegram(CreateChosenUpdate(1, $"a_{Mbid}", InlineMessageId));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.ShouldBeEmpty();
        HandledLines().Single().ShouldContain(": NotFound in ");
    }

    [Fact]
    public async Task StartLink_Artist_OpeningThenTheCardWithoutTheWayBackToASearch()
    {
        // Arrange
        ReturnsMetallicaWithWikipedia();
        var telegram = new FakeTelegram(CreateTextUpdate(1, $"/start a_{Mbid}"));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.RequestsOf("sendMessage").Single()["text"]!.GetValue<string>().ShouldBe("🎸 Opening the artist…");
        var edit = telegram.RequestsOf("editMessageText").Single();
        edit["text"]!.GetValue<string>().ShouldStartWith("🇺🇸 <b>Metallica</b>");
        edit["link_preview_options"]!["url"]!.GetValue<string>().ShouldBe("https://en.wikipedia.org/wiki/Metallica");
        var buttons = edit["reply_markup"]!["inline_keyboard"]!.AsArray().SelectMany(row => row!.AsArray()).ToList();
        buttons.Select(button => button!["callback_data"]!.GetValue<string>()).ShouldBe(new[] { $"l|{Mbid}|1", $"u|{Mbid}", "/delete" });
        HandledLines().Single().ShouldStartWith("Handled update: Message /artist in Private chat from user -: Found in ");
    }

    [Theory]
    [InlineData("/start a_")]
    [InlineData("/start a_metallica")]
    [InlineData("/start a_65f4f0c5ef9e490caee3909e7ae6b2ab")]
    public async Task StartLink_NotAnArtist_TheStartMenu(string text)
    {
        // Arrange
        var telegram = new FakeTelegram(CreateTextUpdate(1, text));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.RequestsOf("sendMessage").Single()["text"]!.GetValue<string>().ShouldStartWith("👋 Hi, Tester!");
        NoMusicCalls();
    }

    /// <summary>
    /// No search and no lookup; the host disposes its scope, so <c>Dispose</c> is the one call allowed.
    /// </summary>
    [Fact]
    public async Task DeleteButton_OnAMessageSentThroughInlineMode_OutdatedAlertAndNothingDeleted()
    {
        // Arrange: a press under a message sent through inline mode has inline_message_id and no message (#48).
        var query = new JsonObject
        {
            ["id"] = "q1",
            ["from"] = new JsonObject { ["id"] = TesterId, ["is_bot"] = false, ["first_name"] = "Tester" },
            ["chat_instance"] = "1",
            ["inline_message_id"] = InlineMessageId,
            ["data"] = "/delete",
        };
        var telegram = new FakeTelegram(new JsonObject { ["update_id"] = 1, ["callback_query"] = query }.ToJsonString());

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.Select(x => x.Method).ShouldBe(new[] { "answerCallbackQuery" });
        var answer = telegram.RequestsOf("answerCallbackQuery").Single();
        answer["text"]!.GetValue<string>().ShouldBe(CommonScreens.OutdatedButton);
        answer["show_alert"]!.GetValue<bool>().ShouldBeTrue();
        HandledLines().Single().ShouldStartWith("Handled update: CallbackQuery /delete in no chat from user -: Outdated in ");
        Logs.Entries.ShouldNotContain(x => x.Level >= LogLevel.Warning);
    }

    private void NoMusicCalls()
    {
        A.CallTo(_music).Where(call => call.Method.Name != nameof(IDisposable.Dispose)).MustNotHaveHappened();
    }

    private void ReturnsMetallicaWithWikipedia()
    {
        var wikipedia = new TestArtist
        {
            Service = MusicServiceType.Wikipedia,
            NameValue = "Metallica",
            BiographyValue = "Metallica is an American heavy metal band.",
            ExternalUrlValue = new Uri("https://en.wikipedia.org/wiki/Metallica"),
        };
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).Returns(new MusicArtist(new List<MusicArtistBase> { TestArtist.Metallica(), wikipedia }));
    }

    private async Task RunUntilHandled(FakeTelegram telegram, int updates)
    {
        using var host = CreateHost(telegram, services => services.AddScoped(_ => _music));
        await host.StartAsync(Token);
        await WaitUntil(() => HandledLines().Count == updates);
        await host.StopAsync(Token);
    }

    private static string CreateInlineUpdate(int updateId, string query)
    {
        var inline = new JsonObject
        {
            ["id"] = $"iq{updateId}",
            ["from"] = new JsonObject { ["id"] = TesterId, ["is_bot"] = false, ["first_name"] = "Tester" },
            ["query"] = query,
            ["offset"] = string.Empty,
            ["chat_type"] = "group",
        };
        return new JsonObject { ["update_id"] = updateId, ["inline_query"] = inline }.ToJsonString();
    }

    private static string CreateChosenUpdate(int updateId, string resultId, string? inlineMessageId)
    {
        var chosen = new JsonObject
        {
            ["result_id"] = resultId,
            ["from"] = new JsonObject { ["id"] = TesterId, ["is_bot"] = false, ["first_name"] = "Tester" },
            ["query"] = "metallica",
        };
        if (inlineMessageId != null)
        {
            chosen["inline_message_id"] = inlineMessageId;
        }
        return new JsonObject { ["update_id"] = updateId, ["chosen_inline_result"] = chosen }.ToJsonString();
    }
}
