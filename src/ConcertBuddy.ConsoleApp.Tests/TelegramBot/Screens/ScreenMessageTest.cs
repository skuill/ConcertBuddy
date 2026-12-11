using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using Shouldly;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace ConcertBuddy.ConsoleApp.Tests.TelegramBot.Screens;

public class ScreenMessageTest
{
    private const long UserId = 42;
    private static readonly Chat Group = new() { Id = 10, Type = ChatType.Group };

    [Fact]
    public void Of_MessageForEveryone_ChatAndMessageId()
    {
        // Act
        var message = ScreenMessage.Of(new Message { Id = 100, Chat = Group }, UserId);

        // Assert
        message.ShouldBe(new ScreenMessage(10, 100));
        message.IsEphemeral.ShouldBeFalse();
    }

    [Fact]
    public void Of_EphemeralMessage_ItsOwnIdAndItsReceiver()
    {
        // Act (#14): Telegram names the receiver of an ephemeral message; its message id is 0.
        var message = ScreenMessage.Of(new Message { Id = 0, Chat = Group, EphemeralMessageId = 500, ReceiverUser = new User { Id = 7 } }, UserId);

        // Assert
        message.ShouldBe(new ScreenMessage(10, 500, 7));
        message.IsEphemeral.ShouldBeTrue();
    }

    [Fact]
    public void Of_EphemeralMessageWithoutReceiver_TheGivenUser()
    {
        // Act
        var message = ScreenMessage.Of(new Message { Id = 0, Chat = Group, EphemeralMessageId = 500 }, UserId);

        // Assert
        message.ShouldBe(new ScreenMessage(10, 500, UserId));
    }
}
