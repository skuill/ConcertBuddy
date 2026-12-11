namespace MusicSearcher.Tests.Http;

/// <summary>
/// Answers with the given responses in order and remembers the requests. The last response repeats.
/// </summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpResponseMessage>[] _responses;
    private int _calls;

    public FakeHttpMessageHandler(params Func<HttpResponseMessage>[] responses)
    {
        _responses = responses;
    }

    public int Calls => _calls;

    public HttpRequestMessage? LastRequest { get; private set; }

    /// <summary>
    /// The body of the last request, read before the caller disposes it.
    /// </summary>
    public string? LastBody { get; private set; }

    /// <summary>
    /// The Content-Length of the last request as sent, before the body is read: null for a body streamed chunked.
    /// </summary>
    public long? LastContentLength { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        LastContentLength = request.Content?.Headers.ContentLength;
        LastBody = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var index = Math.Min(Interlocked.Increment(ref _calls), _responses.Length) - 1;
        return _responses[index]();
    }
}
