using MusicSearcher.MusicService.Wikipedia;
using MusicSearcher.Tests.Http;
using Shouldly;
using System.Net;
using System.Text;

namespace MusicSearcher.Tests.MusicService.Wikipedia;

/// <summary>
/// The answers below are shortened copies of real ones (2026-12-10).
/// </summary>
public class WikimediaApiTest
{
    private const string MetallicaMbid = "65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab";

    [Fact]
    public async Task SearchEntitiesAsync_Answer_IdsBestFirstAndTheQueryInTheRequest()
    {
        // Arrange
        var handler = Answer("""{"batchcomplete":true,"query":{"searchinfo":{"totalhits":14},"search":[{"ns":0,"title":"Q39070668","pageid":40429264},{"ns":0,"title":"Q1416624","pageid":1355433}]}}""");

        // Act
        var result = await CreateApi(handler).SearchEntitiesAsync("Idles haswbstatement:P434", 5, 10, CancellationToken.None);

        // Assert
        result.ShouldBe(new[] { "Q39070668", "Q1416624" });
        Url(handler).ShouldBe(
            "https://www.wikidata.org/w/api.php?action=query&format=json&formatversion=2&list=search&srprop=&srlimit=5&sroffset=10&srsearch=Idles haswbstatement:P434");
    }

    [Fact]
    public async Task GetEntitiesAsync_WithMbid_NameDescriptionMbidAndArticlesInTheOrderOfTheIds()
    {
        // Arrange: Q2 has only the name in all languages and a Russian description, its first MBID is deprecated and
        // the second has no value; Q3 has the old MBID deprecated and no articles.
        var handler = Answer("""
            {"entities":{
              "Q3":{"id":"Q3","labels":{"ru":{"language":"ru","value":"Кино"}},"descriptions":{},"sitelinks":{},
                "claims":{"P434":[{"mainsnak":{"snaktype":"value","property":"P434","datavalue":{"value":"11111111-1111-1111-1111-111111111111","type":"string"}},"rank":"deprecated"},
                                  {"mainsnak":{"snaktype":"value","property":"P434","datavalue":{"value":"33333333-3333-3333-3333-333333333333","type":"string"}},"rank":"normal"}]}},
              "Q15920":{"id":"Q15920","labels":{"en":{"language":"en","value":"Metallica"},"ru":{"language":"ru","value":"Metallica"}},
                "descriptions":{"en":{"language":"en","value":"American heavy metal band"},"ru":{"language":"ru","value":"американская метал-группа"}},
                "sitelinks":{"enwiki":{"site":"enwiki","title":"Metallica","badges":[]},"ruwiki":{"site":"ruwiki","title":"Metallica","badges":[]}},
                "claims":{"P434":[{"mainsnak":{"snaktype":"value","property":"P434","datavalue":{"value":"65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab","type":"string"}},"rank":"normal"}]}},
              "Q2":{"id":"Q2","labels":{"mul":{"language":"mul","value":"Pyrokinesis"},"ru":{"language":"ru","value":"Пирокинезис"}},
                "descriptions":{"ru":{"language":"ru","value":"российский рэп-исполнитель"}},
                "sitelinks":{"ruwiki":{"site":"ruwiki","title":"Pyrokinesis","badges":[]}},
                "claims":{"P434":[{"mainsnak":{"snaktype":"somevalue","property":"P434"},"rank":"normal"}]}}
            }}
            """);

        // Act
        var result = await CreateApi(handler).GetEntitiesAsync(new[] { "Q15920", "Q2", "Q3" }, withMbid: true, CancellationToken.None);

        // Assert
        result.ShouldBeEquivalentTo(new List<WikidataEntity>
        {
            new("Q15920", "Metallica", "American heavy metal band", MetallicaMbid, new Dictionary<string, string> { ["en"] = "Metallica", ["ru"] = "Metallica" }),
            new("Q2", "Pyrokinesis", "российский рэп-исполнитель", null, new Dictionary<string, string> { ["ru"] = "Pyrokinesis" }),
            new("Q3", "Кино", null, "33333333-3333-3333-3333-333333333333", new Dictionary<string, string>()),
        });
        Url(handler).ShouldBe(
            "https://www.wikidata.org/w/api.php?action=wbgetentities&format=json&props=labels|descriptions|sitelinks|claims&languages=en|mul|ru&sitefilter=enwiki|ruwiki&ids=Q15920|Q2|Q3");
    }

    [Fact]
    public async Task GetEntitiesAsync_WithoutMbid_NoStatementsAskedOrRead()
    {
        // Arrange
        var handler = Answer("""
            {"entities":{"Q15920":{"id":"Q15920","labels":{"en":{"language":"en","value":"Metallica"}},"descriptions":{},"sitelinks":{},
              "claims":{"P434":[{"mainsnak":{"snaktype":"value","property":"P434","datavalue":{"value":"65f4f0c5-ef9e-490c-aee3-909e7ae6b2ab","type":"string"}},"rank":"normal"}]}}}}
            """);

        // Act
        var result = await CreateApi(handler).GetEntitiesAsync(new[] { "Q15920" }, withMbid: false, CancellationToken.None);

        // Assert
        result.ShouldBeEquivalentTo(new List<WikidataEntity> { new("Q15920", "Metallica", null, null, new Dictionary<string, string>()) });
        Url(handler).ShouldContain("&props=labels|descriptions|sitelinks&");
    }

    [Fact]
    public async Task GetEntitiesAsync_MissingItem_LeftOut()
    {
        // Arrange
        var handler = Answer("""{"entities":{"Q15920":{"id":"Q15920","missing":""}}}""");

        // Act
        var result = await CreateApi(handler).GetEntitiesAsync(new[] { "Q15920" }, withMbid: true, CancellationToken.None);

        // Assert
        result.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetEntitiesAsync_NoIds_EmptyWithoutRequest()
    {
        // Arrange
        var handler = Answer("{}");

        // Act
        var result = await CreateApi(handler).GetEntitiesAsync(Array.Empty<string>(), withMbid: true, CancellationToken.None);

        // Assert
        result.ShouldBeEmpty();
        handler.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task GetArticleAsync_Article_TrimmedLeadAndTheCanonicalLink()
    {
        // Arrange
        var handler = Answer("""
            {"batchcomplete":true,"query":{"pages":[{"pageid":54499515,"ns":0,"title":"Idles",
              "extract":"IDLES are a British post-punk band formed in Bristol in 2009.\nTheir debut album, Brutalism, came out in 2017.\n\n",
              "contentmodel":"wikitext","pagelanguage":"en","fullurl":"https://en.wikipedia.org/wiki/Idles","canonicalurl":"https://en.wikipedia.org/wiki/Idles"}]}}
            """);

        // Act
        var result = await CreateApi(handler).GetArticleAsync("en", "Idles", CancellationToken.None);

        // Assert
        result.ShouldBe(new WikipediaArticle(
            "Idles",
            "IDLES are a British post-punk band formed in Bristol in 2009.\nTheir debut album, Brutalism, came out in 2017.",
            new Uri("https://en.wikipedia.org/wiki/Idles")));
        Url(handler).ShouldBe(
            "https://en.wikipedia.org/w/api.php?action=query&format=json&formatversion=2&prop=extracts|info&exintro=1&explaintext=1&inprop=url&titles=Idles");
    }

    [Fact]
    public async Task GetArticleAsync_RussianTitle_RussianWikipediaAndTheTitleEscaped()
    {
        // Arrange
        var handler = Answer("""{"batchcomplete":true,"query":{"pages":[{"pageid":1,"ns":0,"title":"Кино (группа)","extract":"«Кино» — советская рок-группа.","canonicalurl":"https://ru.wikipedia.org/wiki/%D0%9A%D0%B8%D0%BD%D0%BE_(%D0%B3%D1%80%D1%83%D0%BF%D0%BF%D0%B0)"}]}}""");

        // Act
        var result = await CreateApi(handler).GetArticleAsync("ru", "Кино (группа)", CancellationToken.None);

        // Assert
        result.ShouldNotBeNull().Url.Host.ShouldBe("ru.wikipedia.org");
        Url(handler).ShouldEndWith("&titles=Кино (группа)");
    }

    [Fact]
    public async Task GetArticleAsync_NoSuchArticle_Null()
    {
        // Arrange
        var handler = Answer("""{"batchcomplete":true,"query":{"pages":[{"ns":0,"title":"NoSuchBandXyz123","missing":true,"contentmodel":"wikitext","canonicalurl":"https://en.wikipedia.org/wiki/NoSuchBandXyz123"}]}}""");

        // Act
        var result = await CreateApi(handler).GetArticleAsync("en", "NoSuchBandXyz123", CancellationToken.None);

        // Assert
        result.ShouldBeNull();
    }

    [Fact]
    public async Task GetArticleAsync_AnotherLanguage_ThrowsWithoutRequest()
    {
        // Arrange
        var handler = Answer("{}");

        // Act, Assert
        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => CreateApi(handler).GetArticleAsync("evil.example.com/x?", "Metallica", CancellationToken.None));
        handler.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task SearchEntitiesAsync_ErrorInTheAnswer_ThrowsWithItsCode()
    {
        // Arrange: the search of Wikidata answers 200 with an error when it is overloaded (seen 2026-12-10).
        var handler = Answer("""{"error":{"code":"cirrussearch-too-busy-error","info":"Search is currently too busy. Please try again later."},"servedby":"mw-api-ext"}""");

        // Act
        var exception = await Should.ThrowAsync<HttpRequestException>(() => CreateApi(handler).SearchEntitiesAsync("Metallica", 5, 0, CancellationToken.None));

        // Assert
        exception.Message.ShouldBe("Wikimedia answered the error [cirrussearch-too-busy-error]: Search is currently too busy. Please try again later.");
    }

    [Fact]
    public async Task SearchEntitiesAsync_TooManyRequests_Throws()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(() => new HttpResponseMessage(HttpStatusCode.TooManyRequests));

        // Act, Assert
        (await Should.ThrowAsync<HttpRequestException>(() => CreateApi(handler).SearchEntitiesAsync("Metallica", 5, 0, CancellationToken.None)))
            .StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task SuggestSpellingAsync_Suggestion_TheSuggestionAndTheTextInTheRequest()
    {
        // Arrange: a real answer (2026-12-11).
        var handler = Answer("""{"batchcomplete":true,"continue":{"sroffset":1,"continue":"-||"},"query":{"searchinfo":{"suggestion":"metallica","suggestionsnippet":"metallica"},"search":[{"ns":0,"title":"Rey Misterio","pageid":1927529}]}}""");

        // Act
        var result = await CreateApi(handler).SuggestSpellingAsync("metalika & co", CancellationToken.None);

        // Assert
        result.ShouldBe("metallica");
        Url(handler).ShouldBe(
            "https://en.wikipedia.org/w/api.php?action=query&format=json&formatversion=2&list=search&srinfo=suggestion&srprop=&srlimit=1&srsearch=metalika & co");
        handler.LastRequest!.RequestUri!.Query.ShouldEndWith("srsearch=metalika%20%26%20co");
    }

    [Theory]
    [InlineData("""{"batchcomplete":true,"query":{"search":[{"ns":0,"title":"Nirvana (band)","pageid":21231}]}}""")]
    [InlineData("""{"batchcomplete":true,"query":{"searchinfo":{"suggestion":""},"search":[]}}""")]
    public async Task SuggestSpellingAsync_NoSuggestion_Null(string json)
    {
        // Act
        var result = await CreateApi(Answer(json)).SuggestSpellingAsync("Nirvana", CancellationToken.None);

        // Assert
        result.ShouldBeNull();
    }

    private static FakeHttpMessageHandler Answer(string json)
    {
        return new FakeHttpMessageHandler(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }

    private static WikimediaApi CreateApi(HttpMessageHandler handler) => new(new HttpClient(handler));

    /// <summary>
    /// The URL of the last request, unescaped: .NET decides itself which characters of a query stay escaped.
    /// </summary>
    private static string Url(FakeHttpMessageHandler handler) => Uri.UnescapeDataString(handler.LastRequest!.RequestUri!.AbsoluteUri);
}
