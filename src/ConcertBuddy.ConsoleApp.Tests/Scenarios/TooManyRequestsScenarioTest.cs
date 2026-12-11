using ConcertBuddy.ConsoleApp.Tests.Host;
using ConcertBuddy.ConsoleApp.Tests.TelegramBot.Screens;
using FakeItEasy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MusicSearcher;
using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicBrainz;
using MusicSearcher.Search;
using Shouldly;
using System.Net;

namespace ConcertBuddy.ConsoleApp.Tests.Scenarios;

/// <summary>
/// "Too Many Requests: retry after X" (429) on the edits of a screen (#14): a flood in a group, or fast taps. A button of
/// a new search edits the message twice, "Searching…" and the list. The Telegram client sends an edit again by itself
/// when X is at most <see cref="ServiceCollectionExtensions.TelegramRetryThresholdSeconds"/>, up to
/// <see cref="ServiceCollectionExtensions.TelegramRetryCount"/> times in all.
/// </summary>
public class TooManyRequestsScenarioTest : BotHostTestBase
{
    private const string Search = "n|0|Metallica";

    private readonly IMusicSearcherClient _music = A.Fake<IMusicSearcherClient>();

    public TooManyRequestsScenarioTest()
    {
        A.CallTo(() => _music.SearchArtistsByName("Metallica", A<ScoreType>._, ArtistSearch.Window, 0)).Returns(new MusicArtistBase[] { TestArtist.Metallica(), TestArtist.Namesake(2) });
    }

    [Fact]
    public async Task Button_TooManyRequestsOnEveryEditOnce_EachEditSentAgainAndTheListShown()
    {
        // Arrange: retry after 0 s, so the test does not wait.
        var edits = 0;
        var telegram = new FakeTelegram(CreateCallbackUpdate(1, Search));
        telegram.EditResponse = () => ++edits % 2 == 1 ? TooManyRequests(0) : FakeTelegram.Ok(FakeTelegram.Message);

        // Act
        await RunUntilHandled(telegram);

        // Assert
        telegram.RequestsOf("editMessageText").Select(x => x["text"]!.GetValue<string>()).ShouldBe(new[]
        {
            "🔍 Searching for <b>Metallica</b>…",
            "🔍 Searching for <b>Metallica</b>…",
            "Choose the artist for <b>Metallica</b>:",
            "Choose the artist for <b>Metallica</b>:",
        });
        telegram.RequestsOf("sendMessage").ShouldBeEmpty();
        HandledLines().Single().ShouldContain(": Found in ");
        Logs.Entries.ShouldNotContain(x => x.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Button_TooManyRequestsTwiceOnTheSameEdit_SentAThirdTimeAndTheListShown()
    {
        // Arrange
        var edits = 0;
        var telegram = new FakeTelegram(CreateCallbackUpdate(1, Search));
        telegram.EditResponse = () => ++edits <= 2 ? TooManyRequests(0) : FakeTelegram.Ok(FakeTelegram.Message);

        // Act
        await RunUntilHandled(telegram);

        // Assert
        telegram.RequestsOf("editMessageText").Count.ShouldBe(4);
        telegram.RequestsOf("editMessageText").Last()["text"]!.GetValue<string>().ShouldBe("Choose the artist for <b>Metallica</b>:");
        HandledLines().Single().ShouldContain(": Found in ");
    }

    [Fact]
    public async Task Button_TooManyRequestsThreeTimesOnTheSameEdit_TheCommandFails()
    {
        // Arrange
        var telegram = new FakeTelegram(CreateCallbackUpdate(1, Search));
        telegram.EditResponse = () => TooManyRequests(0);

        // Act
        await RunUntilHandled(telegram);

        // Assert: the third 429 ends the command, the list is never edited in.
        telegram.RequestsOf("editMessageText").Select(x => x["text"]!.GetValue<string>()).ShouldAllBe(text => text == "🔍 Searching for <b>Metallica</b>…");
        telegram.RequestsOf("editMessageText").Count.ShouldBe(3);
        HandledLines().Single().ShouldContain(": Error in ");
        telegram.Answers.Single().ShouldContain("Something goes wrong");
    }

    [Fact]
    public async Task Button_TooManyRequestsWithALongerWaitThanTheThreshold_NotSentAgainAndTheCommandFails()
    {
        // Arrange: a second more than the 60 s threshold, written out so that a changed threshold fails here.
        var telegram = new FakeTelegram(CreateCallbackUpdate(1, Search));
        telegram.EditResponse = () => TooManyRequests(61);

        // Act
        await RunUntilHandled(telegram);

        // Assert
        telegram.RequestsOf("editMessageText").Count.ShouldBe(1);
        HandledLines().Single().ShouldContain(": Error in ");
    }

    private static HttpResponseMessage TooManyRequests(int retryAfter)
    {
        return FakeTelegram.Json(HttpStatusCode.TooManyRequests, $$$"""{"ok":false,"error_code":429,"description":"Too Many Requests: retry after {{{retryAfter}}}","parameters":{"retry_after":{{{retryAfter}}}}}""");
    }

    private async Task RunUntilHandled(FakeTelegram telegram)
    {
        using var host = CreateHost(telegram, services => services.AddScoped(_ => _music));
        await host.StartAsync(Token);
        await WaitUntil(() => HandledLines().Count == 1);
        await host.StopAsync(Token);
    }
}
