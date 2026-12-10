using FakeItEasy;
using Microsoft.Extensions.DependencyInjection;
using MusicSearcher.Http;
using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicService.ListenBrainz;
using Shouldly;

namespace MusicSearcher.ContractTests;

/// <summary>
/// Calls the real ListenBrainz through the HTTP client of the bot (#100). Skipped when the token is not set.
/// </summary>
public class ListenBrainzContractTest
{
    [Fact]
    public async Task SearchTopTracks_KnownMbid_TenTracks()
    {
        // Arrange
        using var client = CreateClient();
        var metallica = A.Fake<MusicArtistBase>();
        A.CallTo(() => metallica.MBID).Returns("65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab");

        // Act
        List<MusicTrackBase> result;
        try
        {
            result = await client.SearchTopTracks(metallica);
        }
        catch (HttpRequestException exception) when (exception.Message.Contains("browser check page"))
        {
            Assert.Skip("ListenBrainz showed its browser check page, as it does for .NET on Windows (#100); the bot on Linux gets the data.");
            return;
        }

        // Assert
        result.Count.ShouldBe(10);
        result.Select(x => x.TrackName).ShouldContain("Enter Sandman");
    }

    private static ListenBrainzServiceClient CreateClient()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(ContractTestContext.ListenBrainzToken), "ListenBrainz token is not set");

        var provider = new ServiceCollection().AddMusicServiceHttpClients().BuildServiceProvider();
        var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient(MusicServiceHttpClients.ListenBrainzClientName);
        return new ListenBrainzServiceClient(httpClient, ContractTestContext.ListenBrainzToken!);
    }
}
