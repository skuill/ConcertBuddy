using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using Shouldly;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace ConcertBuddy.ConsoleApp.Tests.TelegramBot.Screens;

public class CommonScreensTest
{
    private static readonly User Asker = new() { Id = 1, FirstName = "<Vi>" };

    [Fact]
    public void AskedBy_PlainScreen_LineUnderTheTextNameEncoded()
    {
        // Arrange
        var screen = new Screen("🇺🇸 <b>Metallica</b>", InlineKeyboardMarkup.Empty(), PreviewUrl: "https://en.wikipedia.org/wiki/Metallica");

        // Act
        var asked = CommonScreens.AskedBy(screen, Asker);

        // Assert: only the text changes.
        asked.ShouldBe(screen with { Html = "🇺🇸 <b>Metallica</b>\n\n<i>Asked by &lt;Vi&gt;</i>" });
    }

    [Fact]
    public void AskedBy_RichScreenWithFooter_LineAboveTheFooter()
    {
        // Arrange: a setlist ends with its source.
        var screen = new Screen("<p>📍 Oslo</p><footer>Setlist from <a href=\"https://www.setlist.fm\">setlist.fm</a></footer>", InlineKeyboardMarkup.Empty(), IsRich: true);

        // Act
        var asked = CommonScreens.AskedBy(screen, Asker);

        // Assert
        asked.Html.ShouldBe("<p>📍 Oslo</p><p><i>Asked by &lt;Vi&gt;</i></p><footer>Setlist from <a href=\"https://www.setlist.fm\">setlist.fm</a></footer>");
    }

    [Fact]
    public void AskedBy_RichScreenWithoutFooter_LineAtTheEnd()
    {
        // Arrange
        var screen = new Screen("<h3>Metallica – One</h3>", InlineKeyboardMarkup.Empty(), IsRich: true);

        // Act
        var asked = CommonScreens.AskedBy(screen, Asker);

        // Assert
        asked.Html.ShouldBe("<h3>Metallica – One</h3><p><i>Asked by &lt;Vi&gt;</i></p>");
    }
}
