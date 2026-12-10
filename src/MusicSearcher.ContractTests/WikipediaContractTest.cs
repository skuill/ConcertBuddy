using MusicSearcher.Http;
using MusicSearcher.Model.Wikipedia;
using MusicSearcher.MusicService.Wikipedia;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace MusicSearcher.ContractTests;

/// <summary>
/// Calls the real Wikidata and Wikipedia through the HTTP client of the bot (User-Agent, retries, rate limit), no keys
/// needed (#100).
/// </summary>
public class WikipediaContractTest
{
    private const string MetallicaMbid = "65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab";

    [Fact]
    public async Task GetArtistByMBID_KnownMbid_EnglishArticle()
    {
        // Arrange
        using var client = CreateClient();

        // Act
        var result = (WikipediaMusicArtist?)await client.GetArtistByMBID(MetallicaMbid);

        // Assert
        result.ShouldNotBeNull();
        (result.Name, result.MBID, result.Description, result.ExternalUrl)
            .ShouldBe(("Metallica", MetallicaMbid, "American heavy metal band", new Uri("https://en.wikipedia.org/wiki/Metallica")));
        result.Biography.ShouldNotBeNull().ShouldStartWith("Metallica is an American heavy metal band.");
    }

    [Fact]
    public async Task GetArtistByMBID_ArtistWithoutEnglishArticle_RussianArticle()
    {
        // Arrange: Pyrokinesis has an article only in the Russian Wikipedia (Wikidata Q110254196, checked 2026-12-10).
        using var client = CreateClient();

        // Act
        var result = await client.GetArtistByMBID("a6eb7cf4-e0e0-4cae-83f8-a42991cf998f");

        // Assert
        result.ShouldNotBeNull().ExternalUrl.ShouldNotBeNull().Host.ShouldBe("ru.wikipedia.org");
    }

    [Fact]
    public async Task SearchArtistsByName_KnownArtist_FirstWithMbidAndDescription()
    {
        // Arrange
        using var client = CreateClient();

        // Act
        var result = await client.SearchArtistsByName("Parkway Drive", 5, 0);

        // Assert
        (result[0].Name, result[0].MBID, result[0].Description)
            .ShouldBe(("Parkway Drive", "a436dd02-0549-4c91-b608-df451217fdeb", "Australian metalcore band"));
    }

    private static WikipediaServiceClient CreateClient()
    {
        var provider = new ServiceCollection().AddMusicServiceHttpClients().BuildServiceProvider();
        var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient(MusicServiceHttpClients.WikimediaClientName);
        return new WikipediaServiceClient(new WikimediaApi(httpClient));
    }
}
