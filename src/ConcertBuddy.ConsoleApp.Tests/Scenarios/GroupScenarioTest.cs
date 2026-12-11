using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using ConcertBuddy.ConsoleApp.Tests.Host;
using ConcertBuddy.ConsoleApp.Tests.TelegramBot.Screens;
using FakeItEasy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MusicSearcher;
using MusicSearcher.Model;
using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicBrainz;
using MusicSearcher.Search;
using Shouldly;
using System.Text.Json.Nodes;

namespace ConcertBuddy.ConsoleApp.Tests.Scenarios;

/// <summary>
/// The search in a group (#14): the command from the group menu and the bot's answer are ephemeral, seen only by the one
/// who asked; the chosen artist is posted for everyone; anyone else who taps it gets a copy of their own.
/// </summary>
public class GroupScenarioTest : BotHostTestBase
{
    private const string Mbid = TestArtist.MetallicaMbid;
    private const int CommandId = 77;
    private const string Card = "🇺🇸 <b>Metallica</b>\nGroup · United States · 1981 -";
    private const string AskedBy = "\n\n<i>Asked by Tester</i>";

    private readonly IMusicSearcherClient _music = A.Fake<IMusicSearcherClient>();

    public GroupScenarioTest()
    {
        // One artist has exactly the typed name: in a private chat the card would open at once.
        A.CallTo(() => _music.SearchArtistsByName("metallica", A<ScoreType>._, ArtistSearch.Window, 0)).Returns(new MusicArtistBase[] { TestArtist.Metallica(), TestArtist.Numbered(2) });
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).Returns(new MusicArtist(TestArtist.Metallica()));
    }

    [Fact]
    public async Task Search_CommandFromTheGroupMenu_EphemeralAnswerThenTheListNotTheCard()
    {
        // Arrange
        var telegram = new FakeTelegram(CreateTextUpdate(1, "/search@test_bot metallica", "group", CommandId));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.Select(x => x.Method).ShouldBe(new[] { "sendMessage", "editEphemeralMessageText" });
        var searching = telegram.RequestsOf("sendMessage").Single();
        searching["text"]!.GetValue<string>().ShouldBe("🔍 Searching for <b>metallica</b>…");
        searching["reply_parameters"]!.ToJsonString().ShouldBe($$"""{"ephemeral_message_id":{{CommandId}}}""");
        searching["ephemeral_message_parameters"]!.ToJsonString().ShouldBe($$"""{"receiver_user_id":{{TesterId}}}""");

        var list = telegram.RequestsOf("editEphemeralMessageText").Single();
        Target(list).ShouldBe($"10|{TesterId}|{FakeTelegram.SentEphemeralMessageId}");
        list["text"]!.GetValue<string>().ShouldBe("Choose the artist for <b>metallica</b>:");
        ButtonData(list).ShouldBe(new[] { $"c|{Mbid}|0|metallica", "c|00000000-0000-0000-0000-000000000002|0|metallica", "/delete" });
        A.CallTo(() => _music.SearchArtistByMBID(A<string>._)).MustNotHaveHappened();
        HandledLines().Single().ShouldStartWith("Handled update: Message /search in Group chat from user -: Found in ");
    }

    [Fact]
    public async Task Search_CommandTypedBeforeTheAppKnewTheMenu_ListForEveryoneSayingWhoAsked()
    {
        // Arrange: right after the bot sets the menu, the app sends a typed command as a normal message.
        var telegram = new FakeTelegram(CreateTextUpdate(1, "/search metallica", "group"));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.Select(x => x.Method).ShouldBe(new[] { "sendMessage", "editMessageText" });
        var searching = telegram.RequestsOf("sendMessage").Single();
        searching["text"]!.GetValue<string>().ShouldBe("🔍 Searching for <b>metallica</b>…" + AskedBy);
        searching["ephemeral_message_parameters"].ShouldBeNull();
        searching["reply_parameters"].ShouldBeNull();
        var list = telegram.RequestsOf("editMessageText").Single();
        list["message_id"]!.GetValue<int>().ShouldBe(FakeTelegram.SentMessageId);
        list["text"]!.GetValue<string>().ShouldBe("Choose the artist for <b>metallica</b>:" + AskedBy);
    }

    [Fact]
    public async Task Search_EphemeralAnswerRefused_ListForEveryoneSayingWhoAsked()
    {
        // Arrange: for example the 15 s after the command passed.
        var telegram = new FakeTelegram(CreateTextUpdate(1, "/search metallica", "group", CommandId))
        {
            EphemeralSendResponse = _ => FakeTelegram.BadRequest("ephemeral reply is too late"),
        };

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.Select(x => x.Method).ShouldBe(new[] { "sendMessage", "sendMessage", "editMessageText" });
        telegram.RequestsOf("sendMessage")[1]["text"]!.GetValue<string>().ShouldBe("🔍 Searching for <b>metallica</b>…" + AskedBy);
        telegram.RequestsOf("editMessageText").Single()["text"]!.GetValue<string>().ShouldBe("Choose the artist for <b>metallica</b>:" + AskedBy);
        var warning = Logs.Entries.Single(x => x.Level == LogLevel.Warning);
        warning.Message.ShouldBe("Telegram refused the ephemeral answer to a command, posting it to the group");
        HandledLines().Single().ShouldContain(": Found in ");
    }

    [Fact]
    public async Task Search_FromTheMenuWithoutAName_PrivateHintToReplyTo()
    {
        // Arrange: a command chosen from the menu is sent at once, without a name.
        var telegram = new FakeTelegram(CreateTextUpdate(1, "/search@test_bot", "group", CommandId));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        var hint = telegram.Requests.ShouldHaveSingleItem();
        hint.Method.ShouldBe("sendMessage");
        hint.Body["text"]!.GetValue<string>().ShouldBe(InfoScreens.SearchHint(inGroup: true).Html);
        hint.Body["reply_parameters"]!["ephemeral_message_id"]!.GetValue<int>().ShouldBe(CommandId);
        hint.Body["ephemeral_message_parameters"]!["receiver_user_id"]!.GetValue<long>().ShouldBe(TesterId);
    }

    [Fact]
    public async Task Search_PrivateReplyToTheHint_SearchedPrivately()
    {
        // Arrange: a reply to the bot's ephemeral message is ephemeral too.
        var telegram = new FakeTelegram(CreateTextUpdate(1, "metallica", "group", ephemeralMessageId: 78));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.RequestsOf("sendMessage").Single()["reply_parameters"]!["ephemeral_message_id"]!.GetValue<int>().ShouldBe(78);
        telegram.RequestsOf("editEphemeralMessageText").Single()["text"]!.GetValue<string>().ShouldBe("Choose the artist for <b>metallica</b>:");
        HandledLines().Single().ShouldStartWith("Handled update: Message /search in Group chat from user -: Found in ");
    }

    [Fact]
    public async Task Help_FromTheGroupMenu_PrivateHelpWithTheGroupSearch()
    {
        // Arrange
        var telegram = new FakeTelegram(CreateTextUpdate(1, "/help@test_bot", "group", CommandId));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        var help = telegram.RequestsOf("sendMessage").Single();
        help["text"]!.GetValue<string>().ShouldContain(InfoScreens.GroupSearchHelp);
        help["ephemeral_message_parameters"]!["receiver_user_id"]!.GetValue<long>().ShouldBe(TesterId);
    }

    [Fact]
    public async Task Help_ButtonOnAPrivateMessage_GroupHelpInPlace()
    {
        // Arrange
        var telegram = new FakeTelegram(CreateCallbackUpdate(1, "w", "group", ephemeralMessageId: FakeTelegram.SentEphemeralMessageId));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.Select(x => x.Method).ShouldBe(new[] { "answerCallbackQuery", "editEphemeralMessageText" });
        telegram.RequestsOf("editEphemeralMessageText").Single()["text"]!.GetValue<string>().ShouldContain(InfoScreens.GroupSearchHelp);
    }

    [Fact]
    public async Task TryAgain_OnThePrivateList_ListNotTheCard()
    {
        // Arrange: a new search from a button, with one artist of exactly the name.
        var telegram = new FakeTelegram(CreateCallbackUpdate(1, "n|0|metallica", "group", ephemeralMessageId: FakeTelegram.SentEphemeralMessageId));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.RequestsOf("editEphemeralMessageText").Select(x => x["text"]!.GetValue<string>()).ShouldBe(new[]
        {
            "🔍 Searching for <b>metallica</b>…",
            "Choose the artist for <b>metallica</b>:",
        });
        A.CallTo(() => _music.SearchArtistByMBID(A<string>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task Text_ReplyToACardForEveryone_Ignored()
    {
        // Arrange: the bot gets the replies to its messages in a group; under a card that is talk, not a search.
        var telegram = new FakeTelegram(CreateTextUpdate(1, "nice band", "group"));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.ShouldBeEmpty();
        A.CallTo(_music).Where(call => call.Method.Name != nameof(IDisposable.Dispose)).MustNotHaveHappened();
        HandledLines().Single().ShouldStartWith("Handled update: Message none in Group chat from user -: Found in ");
    }

    [Fact]
    public async Task Choose_ArtistOnThePrivateList_CardPostedForEveryoneAndTheListGone()
    {
        // Arrange
        var telegram = new FakeTelegram(ChooseOnThePrivateList(1));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.Select(x => x.Method).ShouldBe(new[] { "answerCallbackQuery", "sendMessage", "deleteEphemeralMessage" });
        var card = telegram.RequestsOf("sendMessage").Single();
        card["text"]!.GetValue<string>().ShouldBe(Card + AskedBy);
        card["ephemeral_message_parameters"].ShouldBeNull();
        card["link_preview_options"]!["is_disabled"]!.GetValue<bool>().ShouldBeTrue();
        // No way back to the search: only the one who asked saw it.
        ButtonData(card).ShouldBe(new[] { $"l|{Mbid}|1", $"u|{Mbid}", "/delete" });
        Target(telegram.RequestsOf("deleteEphemeralMessage").Single()).ShouldBe($"10|{TesterId}|{FakeTelegram.SentEphemeralMessageId}");
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).MustHaveHappenedOnceExactly();
        HandledLines().Single().ShouldStartWith("Handled update: CallbackQuery /artist in Group chat from user -: Found in ");
    }

    [Fact]
    public async Task Choose_ArtistDoesNotLoad_BusyInThePrivateListAndTryAgainChoosesAgain()
    {
        // Arrange
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).ThrowsAsync(new MusicServiceUnavailableException("MusicBrainz", new HttpRequestException("503")));
        var telegram = new FakeTelegram(ChooseOnThePrivateList(1));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.Select(x => x.Method).ShouldBe(new[] { "answerCallbackQuery", "editEphemeralMessageText" });
        var busy = telegram.RequestsOf("editEphemeralMessageText").Single();
        busy["text"]!.GetValue<string>().ShouldStartWith("⚠️ MusicBrainz is busy or down right now.");
        ButtonData(busy).ShouldBe(new[] { $"c|{Mbid}|0|metallica", "/delete" });
        HandledLines().Single().ShouldContain(": Unavailable in ");
    }

    [Fact]
    public async Task Choose_SlowArtistThenAnotherOnTheSamePrivateList_OnlyTheNewerCardIsPosted()
    {
        // Arrange: the first artist waits like MusicBrainz retries, the second one is chosen meanwhile and loads at once.
        const string secondMbid = "00000000-0000-0000-0000-000000000002";
        var slowStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSlow = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        A.CallTo(() => _music.SearchArtistByMBID(Mbid)).ReturnsLazily(async () =>
        {
            slowStarted.SetResult();
            await releaseSlow.Task;
            return (MusicArtistBase)new MusicArtist(TestArtist.Metallica());
        });
        A.CallTo(() => _music.SearchArtistByMBID(secondMbid)).Returns(new MusicArtist(TestArtist.Numbered(2)));
        var telegram = new FakeTelegram(ChooseOnThePrivateList(1));
        using var host = CreateHost(telegram, services => services.AddScoped(_ => _music));
        await host.StartAsync(Token);
        await slowStarted.Task.WaitAsync(SafetyTimeout, Token);

        // Act
        telegram.AddUpdate(CreateCallbackUpdate(2, $"c|{secondMbid}|0|metallica", "group", ephemeralMessageId: FakeTelegram.SentEphemeralMessageId));
        await WaitUntil(() => HandledLines().Count == 1);
        releaseSlow.SetResult();
        await WaitUntil(() => HandledLines().Count == 2);
        await host.StopAsync(Token);

        // Assert: the slow one ends after the newer choice and posts nothing.
        telegram.Requests.Select(x => x.Method).ShouldBe(new[] { "answerCallbackQuery", "answerCallbackQuery", "sendMessage", "deleteEphemeralMessage" });
        telegram.RequestsOf("sendMessage").Single()["text"]!.GetValue<string>().ShouldStartWith("🎤 <b>Artist 2</b>");
        HandledLines()[0].ShouldContain(": Found in ");
        HandledLines()[1].ShouldContain(": Superseded in ");
    }

    [Fact]
    public async Task Tap_TheOneWhoAskedOnThePostedCard_TheCardChangesForEveryoneAndSaysWhoAsked()
    {
        // Arrange
        var telegram = new FakeTelegram(ChooseOnThePrivateList(1));
        using var host = await StartAsync(telegram, handled: 1);

        // Act
        telegram.AddUpdate(CreateCallbackUpdate(2, $"a|{Mbid}|0|", "group"));
        await WaitUntil(() => HandledLines().Count == 2);
        await host.StopAsync(Token);

        // Assert
        telegram.Requests.Skip(3).Select(x => x.Method).ShouldBe(new[] { "answerCallbackQuery", "editMessageText" });
        var edit = telegram.RequestsOf("editMessageText").Single();
        edit["message_id"]!.GetValue<int>().ShouldBe(FakeTelegram.SentMessageId);
        edit["text"]!.GetValue<string>().ShouldBe(Card + AskedBy);
    }

    [Fact]
    public async Task Tap_SomeoneElseOnThePostedCard_TheirOwnCopyInPlaceOfIt()
    {
        // Arrange
        var telegram = new FakeTelegram(ChooseOnThePrivateList(1));
        using var host = await StartAsync(telegram, handled: 1);

        // Act
        telegram.AddUpdate(CreateCallbackUpdate(2, $"a|{Mbid}|0|", "group", fromId: OtherUserId));
        await WaitUntil(() => HandledLines().Count == 2);
        await host.StopAsync(Token);

        // Assert: the copy is sent at once (Telegram takes it only within 15 s of the tap), then gets the screen.
        telegram.Requests.Skip(3).Select(x => x.Method).ShouldBe(new[] { "sendMessage", "answerCallbackQuery", "editEphemeralMessageText" });
        var copy = telegram.RequestsOf("sendMessage")[1];
        copy["text"]!.GetValue<string>().ShouldBe(CommonScreens.Loading.Html);
        copy["ephemeral_message_parameters"]!.ToJsonString().ShouldBe("""{"callback_query_id":"q2","replace_callback_query_message":true}""");
        var screen = telegram.RequestsOf("editEphemeralMessageText").Single();
        Target(screen).ShouldBe($"10|{OtherUserId}|{FakeTelegram.SentEphemeralMessageId}");
        screen["text"]!.GetValue<string>().ShouldBe(Card);
        telegram.RequestsOf("editMessageText").ShouldBeEmpty();
        HandledLines()[1].ShouldStartWith("Handled update: CallbackQuery /artist in Group chat from user -: Found in ");
    }

    [Fact]
    public async Task Tap_CopyRefused_AskYourOwnAlert()
    {
        // Arrange: a card for everyone that nobody owns any more (a restart), and Telegram refuses the copy.
        var telegram = new FakeTelegram(CreateCallbackUpdate(1, $"a|{Mbid}|0|", "group", fromId: OtherUserId))
        {
            EphemeralSendResponse = _ => FakeTelegram.BadRequest("ephemeral reply is not allowed"),
        };

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.Select(x => x.Method).ShouldBe(new[] { "sendMessage", "answerCallbackQuery" });
        var answer = telegram.RequestsOf("answerCallbackQuery").Single();
        answer["text"]!.GetValue<string>().ShouldBe(CommonScreens.AskYourOwn);
        answer["show_alert"]!.GetValue<bool>().ShouldBeTrue();
        A.CallTo(_music).Where(call => call.Method.Name != nameof(IDisposable.Dispose)).MustNotHaveHappened();
        Logs.Entries.Single(x => x.Level == LogLevel.Warning).Message.ShouldBe("Telegram refused the copy of a screen for the user who tapped it");
        HandledLines().Single().ShouldContain(": Refused in ");
    }

    [Fact]
    public async Task Delete_SomeoneElseOnThePostedCard_OnlyTheOneWhoAskedCanRemoveIt()
    {
        // Arrange
        var telegram = new FakeTelegram(ChooseOnThePrivateList(1));
        using var host = await StartAsync(telegram, handled: 1);

        // Act
        telegram.AddUpdate(CreateCallbackUpdate(2, "/delete", "group", fromId: OtherUserId));
        await WaitUntil(() => HandledLines().Count == 2);
        telegram.AddUpdate(CreateCallbackUpdate(3, "/delete", "group"));
        await WaitUntil(() => HandledLines().Count == 3);
        await host.StopAsync(Token);

        // Assert
        telegram.Requests.Skip(3).Select(x => x.Method).ShouldBe(new[] { "answerCallbackQuery", "deleteMessage", "answerCallbackQuery" });
        var refused = telegram.RequestsOf("answerCallbackQuery")[1];
        refused["callback_query_id"]!.GetValue<string>().ShouldBe("q2");
        refused["text"]!.GetValue<string>().ShouldBe(CommonScreens.NotYours);
        refused["show_alert"]!.GetValue<bool>().ShouldBeTrue();
        telegram.RequestsOf("deleteMessage").Single()["message_id"]!.GetValue<int>().ShouldBe(FakeTelegram.SentMessageId);
        HandledLines()[1].ShouldContain(": Refused in ");
    }

    [Fact]
    public async Task Delete_OnThePrivateList_TheListGoesAwayForItsReceiverOnly()
    {
        // Arrange
        var telegram = new FakeTelegram(CreateCallbackUpdate(1, "/delete", "group", ephemeralMessageId: FakeTelegram.SentEphemeralMessageId));

        // Act
        await RunUntilHandled(telegram, 1);

        // Assert
        telegram.Requests.Select(x => x.Method).ShouldBe(new[] { "deleteEphemeralMessage", "answerCallbackQuery" });
        Target(telegram.RequestsOf("deleteEphemeralMessage").Single()).ShouldBe($"10|{TesterId}|{FakeTelegram.SentEphemeralMessageId}");
    }

    private static string ChooseOnThePrivateList(int updateId)
    {
        return CreateCallbackUpdate(updateId, $"c|{Mbid}|0|metallica", "group", ephemeralMessageId: FakeTelegram.SentEphemeralMessageId);
    }

    private async Task<IHost> StartAsync(FakeTelegram telegram, int handled)
    {
        var host = CreateHost(telegram, services => services.AddScoped(_ => _music));
        await host.StartAsync(Token);
        await WaitUntil(() => HandledLines().Count == handled);
        return host;
    }

    private async Task RunUntilHandled(FakeTelegram telegram, int updates)
    {
        using var host = await StartAsync(telegram, updates);
        await host.StopAsync(Token);
    }

    /// <summary>
    /// Where an ephemeral request goes: chat, receiver, ephemeral message.
    /// </summary>
    private static string Target(JsonNode request)
    {
        return $"{request["chat_id"]}|{request["receiver_user_id"]}|{request["ephemeral_message_id"]}";
    }

    private static List<string> ButtonData(JsonNode request)
    {
        return request["reply_markup"]!["inline_keyboard"]!.AsArray()
            .SelectMany(row => row!.AsArray())
            .Select(button => button!["callback_data"]!.GetValue<string>())
            .ToList();
    }
}
