using Shouldly;

namespace ConcertBuddy.ConsoleApp.Tests;

public class ConfigurationTest
{
    [Fact]
    public void DescribeMusicServices_AllKeys_AllOn()
    {
        // Arrange
        var configuration = new Configuration { SetlistFmApiKey = "key", ListenBrainzToken = "token", YandexToken = "token" };

        // Act & Assert
        configuration.DescribeMusicServices().ShouldBe("MusicBrainz on, Wikipedia on, Setlist.fm on, ListenBrainz on, Yandex Music on");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void DescribeMusicServices_NoKeys_KeyServicesOffWithTheMissingSetting(string? value)
    {
        // Arrange
        var configuration = new Configuration { SetlistFmApiKey = value, ListenBrainzToken = value, YandexToken = value };

        // Act & Assert
        configuration.DescribeMusicServices().ShouldBe(
            "MusicBrainz on, Wikipedia on, Setlist.fm off (no SetlistFmApiKey), ListenBrainz off (no ListenBrainzToken), Yandex Music off (no YandexToken)");
    }
}
