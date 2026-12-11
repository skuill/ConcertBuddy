using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using Shouldly;

namespace ConcertBuddy.ConsoleApp.Tests.TelegramBot.Screens;

public class GuestScreensTest
{
    [Theory]
    [InlineData("@test_bot metallica", "metallica")]
    [InlineData("  @test_bot   Iron Maiden ", "Iron Maiden")]
    [InlineData("@other_bot @test_bot Кино", "Кино")]
    [InlineData("Guns N' Roses @test_bot", "Guns N' Roses")]
    [InlineData("AC/DC", "AC/DC")]
    [InlineData("mail@home band", "mail@home band")]
    [InlineData("@test_bot", "")]
    public void Name_GuestMessage_TextWithoutMentions(string text, string expected)
    {
        // Act
        var name = GuestScreens.Name(text);

        // Assert
        name.ShouldBe(expected);
    }

    [Fact]
    public void Hint_UsernameKnown_TheMentionToCopy()
    {
        // Act
        var hint = GuestScreens.Hint("test_bot");

        // Assert
        hint.ShouldBe("🎸 Write an artist name after @test_bot, for example: <code>@test_bot Metallica</code>");
    }

    [Fact]
    public void Hint_UsernameNotKnownYet_NoExample()
    {
        // Act
        var hint = GuestScreens.Hint(null);

        // Assert
        hint.ShouldBe("🎸 Write an artist name after the mention of the bot.");
    }

    [Fact]
    public void NothingFound_Text_EncodedInBold()
    {
        // Act
        var html = GuestScreens.NothingFound("<b>x");

        // Assert
        html.ShouldBe("🤷 Nothing found for <b>&lt;b&gt;x</b>. Check the spelling, or send the name of the band, not of a song.");
    }
}
