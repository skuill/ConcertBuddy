using FakeItEasy;
using Hqub.MusicBrainz;
using LyricsScraperNET;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MusicSearcher.Http;
using MusicSearcher.MusicService.Abstract;
using MusicSearcher.MusicService.ListenBrainz;
using MusicSearcher.MusicService.SetlistFm;
using MusicSearcher.MusicService.Wikipedia;
using MusicSearcher.Search;
using Shouldly;

namespace MusicSearcher.ContractTests;

/// <summary>
/// The search of the bot (#49) against the real MusicBrainz and Wikipedia, through the HTTP clients of the bot with their
/// limits and retries. The listeners of ListenBrainz only with its token and not on Windows (its browser check page,
/// #100): the cases below hold without them, the ones that need them are skipped.
/// </summary>
public class ArtistSearchContractTest
{
    private const string MetallicaMbid = "65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab";
    private const string NirvanaMbid = "5b11f4ce-a62d-471e-81fc-a69a8278c7da";

    private static readonly IServiceProvider Services = new ServiceCollection().AddMusicServiceHttpClients().BuildServiceProvider();

    private readonly MusicSearcherClient _music = CreateClient();
    private readonly ArtistSearch _search;

    public ArtistSearchContractTest()
    {
        _search = new ArtistSearch(_music);
    }

    [Theory]
    // The typed name.
    [InlineData("Metallica", "Metallica", ArtistSearchKind.Typed)]
    [InlineData("guns n roses", "Guns N' Roses", ArtistSearchKind.Typed)]
    [InlineData("Bjork", "Björk", ArtistSearchKind.Typed)]
    [InlineData("ACDC", "AC/DC", ArtistSearchKind.Typed)]
    // A typo MusicBrainz finds with the plain words.
    [InlineData("Rammstien", "Rammstein", ArtistSearchKind.Typed)]
    [InlineData("sistem of a down", "System of a Down", ArtistSearchKind.Typed)]
    [InlineData("red hot chilli peppers", "Red Hot Chili Peppers", ArtistSearchKind.Typed)]
    // The name and more words: a phrase in quotes found nothing for these.
    [InlineData("Metallica One", "Metallica", ArtistSearchKind.Typed)]
    [InlineData("Metallica Stockholm", "Metallica", ArtistSearchKind.Typed)]
    // The turns.
    [InlineData("ьуефддшсф", "Metallica", ArtistSearchKind.OtherLayout)]
    [InlineData("metalika", "Metallica", ArtistSearchKind.Spelling)]
    [InlineData("Zemfirra", "Zemfira", ArtistSearchKind.Spelling)]
    [InlineData("Земфирра", "Земфира", ArtistSearchKind.Similar)]
    public async Task SearchAsync_TestSet_TheArtistFirst(string text, string expected, ArtistSearchKind kind)
    {
        // Act
        var result = await _search.SearchAsync(text, 0, 5, ArtistSearchMode.NewSearch);

        // Assert: the name or an alias of the first artist, as the ranking compares them; MusicBrainz edits the
        // spelling of names ("Guns N’ Roses" became "Guns N' Roses").
        var first = result.Artists.FirstOrDefault();
        first.ShouldNotBeNull();
        (ArtistRanking.Match(expected, first), result.Kind).ShouldBe((NameMatch.Exact, kind), $"the first artist is {first.Name}");
    }

    [Fact]
    public async Task SearchAsync_NamesakesWithListeners_TheListenedOneOpensAtOnce()
    {
        // Arrange
        var listeners = await _music.GetArtistListeners(new[] { NirvanaMbid, MetallicaMbid });
        Assert.SkipWhen(listeners.Count == 0, "No listeners: the ListenBrainz token is not set or ListenBrainz showed its browser check page (#100)");

        // Act
        var result = await _search.SearchAsync("Nirvana", 0, 5, ArtistSearchMode.NewSearch);

        // Assert
        result.Confident?.MBID.ShouldBe(NirvanaMbid);
    }

    private static MusicSearcherClient CreateClient()
    {
        var services = new List<IMusicServiceClient>
        {
            new WikipediaServiceClient(new WikimediaApi(HttpClient(MusicServiceHttpClients.WikimediaClientName))),
        };
        if (!string.IsNullOrWhiteSpace(ContractTestContext.ListenBrainzToken))
        {
            services.Add(new ListenBrainzServiceClient(HttpClient(MusicServiceHttpClients.ListenBrainzClientName), ContractTestContext.ListenBrainzToken));
        }

        return new MusicSearcherClient(
            A.Fake<ILyricsScraperClient>(),
            A.Fake<ISetlistFmServiceClient>(),
            services,
            new MusicBrainzClient(HttpClient(MusicServiceHttpClients.MusicBrainzClientName)),
            NullLogger<MusicSearcherClient>.Instance);
    }

    private static HttpClient HttpClient(string name)
    {
        return Services.GetRequiredService<IHttpClientFactory>().CreateClient(name);
    }
}
