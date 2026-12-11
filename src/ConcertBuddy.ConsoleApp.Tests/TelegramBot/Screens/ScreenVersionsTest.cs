using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using Shouldly;

namespace ConcertBuddy.ConsoleApp.Tests.TelegramBot.Screens;

public class ScreenVersionsTest
{
    private const long ChatId = 10;
    private const int MessageId = 100;
    private const long ReceiverId = 42;

    private static readonly ScreenMessage Message = new(ChatId, MessageId);

    private readonly ScreenVersions _versions = new();

    [Fact]
    public void Begin_NewerTapOnTheMessage_OnlyTheNewerIsLatest()
    {
        // Arrange
        var older = _versions.Begin(Message);

        // Act
        var newer = _versions.Begin(Message);

        // Assert
        _versions.IsLatest(Message, older).ShouldBeFalse();
        _versions.IsLatest(Message, newer).ShouldBeTrue();
    }

    [Theory]
    [InlineData(ChatId, MessageId + 1, null)]
    [InlineData(ChatId + 1, MessageId, null)]
    // An ephemeral message has its own ids inside the chat (#14): the same number is another message.
    [InlineData(ChatId, MessageId, ReceiverId)]
    public void Begin_TapOnAnotherMessage_BothAreLatest(long otherChatId, int otherMessageId, long? otherReceiverId)
    {
        // Arrange
        var other = new ScreenMessage(otherChatId, otherMessageId, otherReceiverId);
        var first = _versions.Begin(Message);

        // Act
        var otherVersion = _versions.Begin(other);

        // Assert
        _versions.IsLatest(Message, first).ShouldBeTrue();
        _versions.IsLatest(other, otherVersion).ShouldBeTrue();
    }

    [Fact]
    public void End_OlderTapEndsFirst_NewerStaysLatestAndTheMessageIsKept()
    {
        // Arrange
        var older = _versions.Begin(Message);
        var newer = _versions.Begin(Message);

        // Act
        _versions.End(Message, older);

        // Assert
        _versions.IsLatest(Message, newer).ShouldBeTrue();
        _versions.Count.ShouldBe(1);
    }

    [Fact]
    public void End_NewerTapEndsFirst_OlderIsNotLatestAndNothingIsKept()
    {
        // Arrange
        var older = _versions.Begin(Message);
        var newer = _versions.Begin(Message);

        // Act
        _versions.End(Message, newer);
        var olderIsLatest = _versions.IsLatest(Message, older);
        _versions.End(Message, older);

        // Assert
        olderIsLatest.ShouldBeFalse();
        _versions.Count.ShouldBe(0);
    }
}
