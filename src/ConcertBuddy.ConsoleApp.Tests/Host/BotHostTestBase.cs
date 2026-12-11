using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Text.Json.Nodes;

namespace ConcertBuddy.ConsoleApp.Tests.Host;

/// <summary>
/// The real host with a fake Telegram, captured logs and a fake clock.
/// </summary>
public abstract class BotHostTestBase
{
    protected const string TokenArgument = "--Configuration:TelegramToken=123456:test-token";
    protected const long TesterId = 987654321;

    /// <summary>
    /// Another member of a group, who did not ask for the screen (#14).
    /// </summary>
    protected const long OtherUserId = 123123123;
    protected static readonly TimeSpan SafetyTimeout = TimeSpan.FromSeconds(30);

    internal CapturingLoggerProvider Logs { get; } = new();

    internal CountingTimeProvider Time { get; } = new();

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    internal IHost CreateHost(FakeTelegram telegram, Action<IServiceCollection>? configureServices, params string[] arguments)
    {
        return Program.CreateHost(arguments.Prepend(TokenArgument).ToArray(), services =>
        {
            services.AddHttpClient(ServiceCollectionExtensions.TelegramClientName).ConfigurePrimaryHttpMessageHandler(() => telegram);
            services.AddSingleton<ILoggerProvider>(Logs);
            services.AddSingleton<TimeProvider>(Time);
            configureServices?.Invoke(services);
        });
    }

    internal IHost CreateHost(FakeTelegram telegram, params string[] arguments)
    {
        return CreateHost(telegram, null, arguments);
    }

    protected List<string> HandledLines()
    {
        return Logs.Entries.Where(x => x.Message.StartsWith("Handled update:")).Select(x => x.Message).ToList();
    }

    protected static async Task WaitUntil(Func<bool> condition, Func<string>? describe = null)
    {
        var deadline = DateTime.UtcNow + SafetyTimeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException(describe?.Invoke() ?? "The condition was not met in time.");
            }
            await Task.Delay(5, Token);
        }
    }

    /// <summary>
    /// A text message; with <paramref name="ephemeralMessageId"/> an ephemeral one in a group, seen only by the bot (#14):
    /// a command from the group menu, or a reply to the bot's ephemeral message.
    /// </summary>
    protected static string CreateTextUpdate(int updateId, string text, string chatType = "private", int? ephemeralMessageId = null)
    {
        var message = new JsonObject
        {
            ["message_id"] = ephemeralMessageId == null ? updateId : 0,
            ["date"] = 1,
            ["chat"] = new JsonObject { ["id"] = 10, ["type"] = chatType, ["title"] = chatType == "private" ? null : "T" },
            ["from"] = new JsonObject { ["id"] = TesterId, ["is_bot"] = false, ["first_name"] = "Tester" },
            ["text"] = text,
        };
        if (ephemeralMessageId != null)
        {
            message["ephemeral_message_id"] = ephemeralMessageId;
            message["receiver_user"] = new JsonObject { ["id"] = 123456, ["is_bot"] = true, ["first_name"] = "TestBot" };
        }
        return new JsonObject { ["update_id"] = updateId, ["message"] = message }.ToJsonString();
    }

    /// <summary>
    /// A press of a button with this data under the message the bot sent (<see cref="FakeTelegram.SentMessageId"/>), or under another message.
    /// </summary>
    /// <remarks>
    /// With <paramref name="ephemeralMessageId"/> the button is on an ephemeral message of the bot in a group, seen only by
    /// the user who pressed it (#14); <paramref name="fromId"/> is who pressed it.
    /// </remarks>
    protected static string CreateCallbackUpdate(
        int updateId,
        string? data,
        string chatType = "private",
        JsonObject? richMessage = null,
        int messageId = FakeTelegram.SentMessageId,
        int? ephemeralMessageId = null,
        long fromId = TesterId)
    {
        var message = new JsonObject
        {
            ["message_id"] = ephemeralMessageId == null ? messageId : 0,
            ["date"] = 1,
            ["chat"] = new JsonObject { ["id"] = 10, ["type"] = chatType, ["title"] = chatType == "private" ? null : "T" },
        };
        if (ephemeralMessageId != null)
        {
            message["ephemeral_message_id"] = ephemeralMessageId;
            message["receiver_user"] = new JsonObject { ["id"] = fromId, ["is_bot"] = false, ["first_name"] = "Tester" };
        }
        if (richMessage == null)
        {
            message["text"] = "x";
        }
        else
        {
            message["rich_message"] = richMessage;
        }
        var query = new JsonObject
        {
            ["id"] = $"q{updateId}",
            ["from"] = new JsonObject { ["id"] = fromId, ["is_bot"] = false, ["first_name"] = fromId == TesterId ? "Tester" : "Other" },
            ["chat_instance"] = "1",
            ["message"] = message,
        };
        if (data != null)
        {
            query["data"] = data;
        }
        return new JsonObject { ["update_id"] = updateId, ["callback_query"] = query }.ToJsonString();
    }
}
