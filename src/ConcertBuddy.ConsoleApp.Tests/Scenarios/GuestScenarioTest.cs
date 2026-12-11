using ConcertBuddy.ConsoleApp.TelegramBot.Handler;
using ConcertBuddy.ConsoleApp.TelegramBot.Helper;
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
using Shouldly;
using System.Text.Json.Nodes;

namespace ConcertBuddy.ConsoleApp.Tests.Scenarios;

/// <summary>
/// Guest mode (#14): "@bot metallica" in a chat the bot is not in. Telegram allows one answer: the artist card, filled
/// in by an edit as in the inline search, or a short text when there is no card to give.
/// </summary>
public class GuestScenarioTest : BotHostTestBase
{
    private const string Mbid = TestArtist.MetallicaMbid;
    private const string NamesakeMbid = "00000000-0000-0000-0000-000000000002";
    private const string LightCard = "🇺🇸 <b>Metallica</b>\nGroup · United States · 1981 -";

    private readonly IMusicSearcherClient _music = A.Fake<IMusicSearcherClient>();

    public GuestScenarioTest()
    {
        // By default an artist has nothing beyond the light card, so the answer is not edited.
        A.CallTo(() => _music.SearchArtistByMBID(A<string>._)).Returns(new MusicArtist(TestArtist.Metallica()));
    }

    [Fact]
    public async Task Guest_ExactNameNotFirst_ItsLightCardThenFilledIn()
    {
        // Arrange: MusicBrainz lists another artist first, but only Metallica has exactly the typed name.
        ArtistsFor("metallica", TestArtist.Numbered(1), TestArtist.Metallica());
        ReturnsMetallicaWithWikipedia();
        var telegram = new FakeTelegram(CreateGuestUpdate(1, "@test_bot metallica"));

        // Act
        await RunUntilHandled(telegram);

        // Assert
        telegram.Requests.Select(x => x.Method).ShouldBe(new[] { "answerGuestQuery", "editMessageText" });
        var answer = telegram.RequestsOf("answerGuestQuery").Single();
        answer["guest_query_id"]!.GetValue<string>().ShouldBe("gq1");
        var result = answer["result"]!;
        result["type"]!.GetValue<string>().ShouldBe("article");
        result["id"]!.GetValue<string>().ShouldBe($"g_{Mbid}");
        result["title"]!.GetValue<string>().ShouldBe("🇺🇸 Metallica");
        result["input_message_content"]!["message_text"]!.GetValue<string>().ShouldBe(LightCard);
        result["input_message_content"]!["parse_mode"]!.GetValue<string>().ShouldBe("HTML", StringCompareShould.IgnoreCase);
        Buttons(result).ShouldBe(new[] { $"🎸 Open in ConcertBuddy url https://t.me/test_bot?start=a_{Mbid}", "🔎 Other artists current chat metallica" });

        var edit = telegram.RequestsOf("editMessageText").Single();
        edit["inline_message_id"]!.GetValue<string>().ShouldBe(FakeTelegram.GuestInlineMessageId);
        edit["text"]!.GetValue<string>().ShouldBe(LightCard + "\n<blockquote expandable>Metallica is an American heavy metal band.</blockquote>");
        edit["link_preview_options"]!["url"]!.GetValue<string>().ShouldBe("https://en.wikipedia.org/wiki/Metallica");
        Buttons(edit).ShouldBe(Buttons(result));
        HandledLines().Single().ShouldStartWith("Handled update: GuestMessage /search in Group chat from user -: Found in ");
    }

    [Fact]
    public async Task Guest_SeveralWithTheName_TheFirstFoundWithOtherArtists()
    {
        // Arrange
        ArtistsFor("Metallica", TestArtist.Namesake(2), TestArtist.Metallica());
        var telegram = new FakeTelegram(CreateGuestUpdate(1, "@test_bot Metallica"));

        // Act
        await RunUntilHandled(telegram);

        // Assert
        var result = telegram.RequestsOf("answerGuestQuery").Single()["result"]!;
        result["id"]!.GetValue<string>().ShouldBe($"g_{NamesakeMbid}");
        Buttons(result).ShouldBe(new[] { $"🎸 Open in ConcertBuddy url https://t.me/test_bot?start=a_{NamesakeMbid}", "🔎 Other artists current chat Metallica" });
    }

    [Fact]
    public async Task Guest_OneArtistFound_NoOtherArtists()
    {
        // Arrange: nothing to add to the light card, so no edit.
        ArtistsFor("Metallica", TestArtist.Metallica());
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).Returns(new MusicArtist(TestArtist.Metallica()));
        var telegram = new FakeTelegram(CreateGuestUpdate(1, "@test_bot Metallica"));

        // Act
        await RunUntilHandled(telegram);

        // Assert
        telegram.Requests.Select(x => x.Method).ShouldBe(new[] { "answerGuestQuery" });
        Buttons(telegram.RequestsOf("answerGuestQuery").Single()["result"]!).ShouldBe(new[] { $"🎸 Open in ConcertBuddy url https://t.me/test_bot?start=a_{Mbid}" });
    }

    [Fact]
    public async Task Guest_ReplyToTheAnswerWithoutMention_SearchesTheWholeText()
    {
        // Arrange
        ArtistsFor("Megadeth", new TestArtist { NameValue = "Megadeth", MbidValue = NamesakeMbid });
        var telegram = new FakeTelegram(CreateGuestUpdate(1, "Megadeth"));

        // Act
        await RunUntilHandled(telegram);

        // Assert
        telegram.RequestsOf("answerGuestQuery").Single()["result"]!["id"]!.GetValue<string>().ShouldBe($"g_{NamesakeMbid}");
    }

    [Theory]
    [InlineData("@test_bot")]
    [InlineData("@test_bot  x ")]
    public async Task Guest_NoName_HintWithoutSearch(string text)
    {
        // Arrange
        var telegram = new FakeTelegram(CreateGuestUpdate(1, text));

        // Act
        await RunUntilHandled(telegram);

        // Assert
        var result = telegram.RequestsOf("answerGuestQuery").Single()["result"]!;
        result["id"]!.GetValue<string>().ShouldBe("hint");
        result["input_message_content"]!["message_text"]!.GetValue<string>().ShouldBe("🎸 Write an artist name after @test_bot, for example: <code>@test_bot Metallica</code>");
        result["input_message_content"]!["parse_mode"]!.GetValue<string>().ShouldBe("HTML", StringCompareShould.IgnoreCase);
        result["reply_markup"].ShouldBeNull();
        HandledLines().Single().ShouldContain(": NotFound in ");
        NoMusicCalls();
    }

    [Fact]
    public async Task Guest_WrongKeyboardLayout_CardOfTheSwappedName()
    {
        // Arrange
        ArtistsFor("ьуефддшсф");
        ArtistsFor("metallica", TestArtist.Metallica(), TestArtist.Namesake(2));
        var telegram = new FakeTelegram(CreateGuestUpdate(1, "@test_bot ьуефддшсф"));

        // Act
        await RunUntilHandled(telegram);

        // Assert: "Other artists" searches what was found.
        var result = telegram.RequestsOf("answerGuestQuery").Single()["result"]!;
        result["id"]!.GetValue<string>().ShouldBe($"g_{Mbid}");
        Buttons(result).Last().ShouldBe("🔎 Other artists current chat metallica");
    }

    [Fact]
    public async Task Guest_NothingFound_NothingFoundAnswer()
    {
        // Arrange: an artist without an MBID cannot be opened, so it counts as nothing.
        ArtistsFor("zzqx", new TestArtist { NameValue = "No id" });
        var telegram = new FakeTelegram(CreateGuestUpdate(1, "@test_bot zzqx"));

        // Act
        await RunUntilHandled(telegram);

        // Assert
        var result = telegram.RequestsOf("answerGuestQuery").Single()["result"]!;
        result["id"]!.GetValue<string>().ShouldBe("none");
        result["input_message_content"]!["message_text"]!.GetValue<string>().ShouldBe("🤷 Nothing found for <b>zzqx</b>. Check the spelling, or send the name of the band, not of a song.");
        A.CallTo(() => _music.SearchArtistsByName("яяйч", A<ScoreType>._, 5, 0)).MustHaveHappenedOnceExactly();
        HandledLines().Single().ShouldContain(": NotFound in ");
    }

    [Fact]
    public async Task Guest_MusicBrainzAndWikidataDown_BusyAnswer()
    {
        // Arrange
        A.CallTo(() => _music.SearchArtistsByName(A<string>._, A<ScoreType>._, A<int>._, A<int>._))
            .ThrowsAsync(new MusicServiceUnavailableException("MusicBrainz", new HttpRequestException("503")));
        var telegram = new FakeTelegram(CreateGuestUpdate(1, "@test_bot metallica"));

        // Act
        await RunUntilHandled(telegram);

        // Assert
        var result = telegram.RequestsOf("answerGuestQuery").Single()["result"]!;
        result["id"]!.GetValue<string>().ShouldBe("busy");
        result["input_message_content"]!["message_text"]!.GetValue<string>().ShouldBe("⚠️ MusicBrainz is busy or down right now. It is not your query: try again in a minute.");
        HandledLines().Single().ShouldContain(": Unavailable in ");
    }

    [Fact]
    public async Task Guest_ArtistDoesNotLoad_TheLightCardStays()
    {
        // Arrange
        ArtistsFor("metallica", TestArtist.Metallica());
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).ThrowsAsync(new MusicServiceUnavailableException("MusicBrainz", new TimeoutException()));
        var telegram = new FakeTelegram(CreateGuestUpdate(1, "@test_bot metallica"));

        // Act
        await RunUntilHandled(telegram);

        // Assert
        telegram.Requests.Select(x => x.Method).ShouldBe(new[] { "answerGuestQuery" });
        HandledLines().Single().ShouldContain(": Found in ");
    }

    [Fact]
    public async Task Guest_EditRefused_TheLightCardStaysAndAWarning()
    {
        // Arrange: editing a guest answer is not in the Telegram docs.
        ArtistsFor("metallica", TestArtist.Metallica());
        ReturnsMetallicaWithWikipedia();
        var telegram = new FakeTelegram(CreateGuestUpdate(1, "@test_bot metallica"))
        {
            InlineEditResponse = () => FakeTelegram.BadRequest("message can't be edited"),
        };

        // Act
        await RunUntilHandled(telegram);

        // Assert
        HandledLines().Single().ShouldContain(": Found in ");
        Logs.Entries.ShouldContain(x => x.Level == LogLevel.Warning && x.Message == "Telegram refused the edit of a guest answer, the light card stays");
        telegram.RequestsOf("answerGuestQuery").Count.ShouldBe(1);
    }

    [Fact]
    public async Task Guest_SearchFailsWithABug_ErrorAsTheOneAnswer()
    {
        // Arrange
        A.CallTo(() => _music.SearchArtistsByName(A<string>._, A<ScoreType>._, A<int>._, A<int>._)).ThrowsAsync(new InvalidOperationException("bug"));
        var telegram = new FakeTelegram(CreateGuestUpdate(1, "@test_bot metallica"));

        // Act
        await RunUntilHandled(telegram);

        // Assert
        var answer = telegram.RequestsOf("answerGuestQuery").Single();
        answer["guest_query_id"]!.GetValue<string>().ShouldBe("gq1");
        answer["result"]!["input_message_content"]!["message_text"]!.GetValue<string>().ShouldBe(MessageHelper.UnexpectedErrorText);
        telegram.RequestsOf("sendMessage").ShouldBeEmpty();
        HandledLines().Single().ShouldContain(": Error in ");
    }

    [Fact]
    public async Task Guest_FillInFailsWithABug_ErrorButNoSecondAnswer()
    {
        // Arrange: Telegram allows one answer, and the light card is it.
        ArtistsFor("metallica", TestArtist.Metallica());
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).ThrowsAsync(new InvalidOperationException("bug"));
        var telegram = new FakeTelegram(CreateGuestUpdate(1, "@test_bot metallica"));

        // Act
        await RunUntilHandled(telegram);

        // Assert
        telegram.RequestsOf("answerGuestQuery").Single()["result"]!["id"]!.GetValue<string>().ShouldBe($"g_{Mbid}");
        HandledLines().Single().ShouldContain(": Error in ");
    }

    [Fact]
    public async Task Guest_UserKeySecretSet_LogsTheKeyOfTheSender()
    {
        // Arrange
        var telegram = new FakeTelegram(CreateGuestUpdate(1, "@test_bot"));
        using var host = CreateHost(telegram, services => services.AddScoped(_ => _music), "--Configuration:UserKeySecret=test-secret");
        var expectedKey = host.Services.GetRequiredService<UserKeys>().Get(TesterId);

        // Act
        await host.StartAsync(Token);
        await WaitUntil(() => HandledLines().Count == 1);
        await host.StopAsync(Token);

        // Assert
        expectedKey.ShouldNotBe(UserKeys.NoKey);
        HandledLines().Single().ShouldStartWith($"Handled update: GuestMessage /search in Group chat from user {expectedKey}: NotFound in ");
    }

    [Fact]
    public async Task Guest_NoGuestQueryId_NothingToAnswer()
    {
        // Arrange
        var telegram = new FakeTelegram(CreateGuestUpdate(1, "@test_bot metallica", guestQueryId: null));

        // Act
        await RunUntilHandled(telegram);

        // Assert
        telegram.Requests.ShouldBeEmpty();
        HandledLines().Single().ShouldStartWith("Handled update: GuestMessage none in Group chat from user -: ");
        NoMusicCalls();
    }

    private void ArtistsFor(string text, params MusicArtistBase[] artists)
    {
        A.CallTo(() => _music.SearchArtistsByName(text, A<ScoreType>._, 5, 0)).Returns(artists);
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

    private void NoMusicCalls()
    {
        A.CallTo(_music).Where(call => call.Method.Name != nameof(IDisposable.Dispose)).MustNotHaveHappened();
    }

    /// <summary>
    /// Each button as "text url ..." or "text current chat ...": what a guest answer may have.
    /// </summary>
    private static List<string> Buttons(JsonNode request)
    {
        return request["reply_markup"]!["inline_keyboard"]!.AsArray()
            .SelectMany(row => row!.AsArray())
            .Select(button => button!["url"] != null
                ? $"{button["text"]} url {button["url"]}"
                : $"{button!["text"]} current chat {button["switch_inline_query_current_chat"]}")
            .ToList();
    }

    private async Task RunUntilHandled(FakeTelegram telegram)
    {
        using var host = CreateHost(telegram, services => services.AddScoped(_ => _music));
        await host.StartAsync(Token);
        await WaitUntil(() => HandledLines().Count == 1);
        await host.StopAsync(Token);
    }

    /// <summary>
    /// A guest message: the bot is mentioned in a group it is not in, or someone replies to its answer there.
    /// </summary>
    private static string CreateGuestUpdate(int updateId, string text, string? guestQueryId = "")
    {
        var message = new JsonObject
        {
            ["message_id"] = 7,
            ["date"] = 1,
            ["chat"] = new JsonObject { ["id"] = -1001, ["type"] = "group", ["title"] = "Friends" },
            ["from"] = new JsonObject { ["id"] = TesterId, ["is_bot"] = false, ["first_name"] = "Tester" },
            ["text"] = text,
        };
        if (guestQueryId != null)
        {
            message["guest_query_id"] = guestQueryId.Length == 0 ? $"gq{updateId}" : guestQueryId;
        }
        return new JsonObject { ["update_id"] = updateId, ["guest_message"] = message }.ToJsonString();
    }
}
