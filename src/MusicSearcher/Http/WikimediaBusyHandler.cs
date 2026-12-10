using System.Net;
using System.Text.Json;

namespace MusicSearcher.Http;

/// <summary>
/// A busy Wikidata search answers 200 with the error <c>cirrussearch-too-busy-error</c> and no data (seen in #100). This
/// handler makes such an answer a 503, so the resilience handler around it retries as for any busy service.
/// </summary>
internal sealed class WikimediaBusyHandler : DelegatingHandler
{
    public const string TooBusyError = "cirrussearch-too-busy-error";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK || !IsTooBusy(await ReadAsync(response, cancellationToken)))
        {
            return response;
        }

        response.Dispose();
        return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { RequestMessage = request, ReasonPhrase = $"Wikimedia: {TooBusyError}" };
    }

    /// <summary>
    /// ReadAsByteArrayAsync buffers the body, so the caller still reads it from the start.
    /// </summary>
    private static Task<byte[]> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        return response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    private static bool IsTooBusy(byte[] body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind == JsonValueKind.Object
                && json.RootElement.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.Object
                && error.TryGetProperty("code", out var code)
                && code.ValueKind == JsonValueKind.String
                && code.GetString() == TooBusyError;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
