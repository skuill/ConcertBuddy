using MusicSearcher.Http;
using Shouldly;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace MusicSearcher.Tests.Http;

public class WikimediaBusyHandlerTest
{
    private const string Url = "https://www.wikidata.org/w/api.php?action=query&list=search";
    internal const string TooBusy = """{"error":{"code":"cirrussearch-too-busy-error","info":"Search is currently too busy. Please try again later."},"servedby":"mw-api-ext"}""";

    [Fact]
    public async Task Send_TooBusyWith200_ServiceUnavailableWithTheCode()
    {
        // Arrange
        var client = CreateClient(TooBusy);

        // Act
        using var response = await client.GetAsync(Url, TestContext.Current.CancellationToken);

        // Assert
        (response.StatusCode, response.ReasonPhrase, response.RequestMessage?.RequestUri?.ToString())
            .ShouldBe((HttpStatusCode.ServiceUnavailable, "Wikimedia: cirrussearch-too-busy-error", Url));
    }

    [Theory]
    [InlineData("""{"batchcomplete":true,"query":{"search":[{"title":"Q15920"}]}}""")]
    [InlineData("""{"error":{"code":"badvalue","info":"Unrecognized value."}}""")]
    [InlineData("""{"error":"cirrussearch-too-busy-error"}""")]
    [InlineData("""["cirrussearch-too-busy-error"]""")]
    [InlineData("not json")]
    public async Task Send_OtherAnswer_UnchangedAndTheBodyReadableFromTheStart(string body)
    {
        // Arrange: other errors stay for WikimediaApi, which throws them without retries.
        var client = CreateClient(body);

        // Act
        using var response = await client.GetAsync(Url, TestContext.Current.CancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken);
        using var reader = new StreamReader(stream);

        // Assert
        (response.StatusCode, await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).ShouldBe((HttpStatusCode.OK, body));
    }

    [Fact]
    public async Task Send_TooBusyWithAnErrorStatus_Unchanged()
    {
        // Arrange
        var inner = new FakeHttpMessageHandler(() => new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent(TooBusy) });
        var client = new HttpClient(new WikimediaBusyHandler { InnerHandler = inner });

        // Act
        using var response = await client.GetAsync(Url, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    /// <summary>
    /// The body is a stream that can be read once, like the one of the network.
    /// </summary>
    private static HttpClient CreateClient(string body)
    {
        var inner = new FakeHttpMessageHandler(() =>
        {
            var content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)));
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });
        return new HttpClient(new WikimediaBusyHandler { InnerHandler = inner }, disposeHandler: true);
    }
}
