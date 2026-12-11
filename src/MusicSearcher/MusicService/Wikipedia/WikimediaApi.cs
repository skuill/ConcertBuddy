using System.Globalization;
using System.Text.Json;

namespace MusicSearcher.MusicService.Wikipedia;

/// <summary>
/// The action APIs of Wikidata and Wikipedia over the shared Wikimedia HTTP client, which sends the User-Agent that the
/// Wikimedia policy asks for and keeps to its rate limit (<see cref="Http.MusicServiceHttpClients"/>).
/// </summary>
public sealed class WikimediaApi : IWikimediaApi
{
    /// <summary>
    /// The Wikipedias the bot reads, first choice first: the bot speaks English, and many Russian bands have an article
    /// only in the Russian Wikipedia.
    /// </summary>
    public static readonly IReadOnlyList<string> ArticleLanguages = new[] { "en", "ru" };

    /// <summary>
    /// The MusicBrainz artist ID property of Wikidata.
    /// </summary>
    public const string MusicBrainzArtistId = "P434";

    private const string WikidataApi = "https://www.wikidata.org/w/api.php";

    /// <summary>
    /// Names and descriptions, first choice first: English, the name of a person or a band in all languages ("mul"),
    /// Russian.
    /// </summary>
    private static readonly string[] LabelLanguages = { "en", "mul", "ru" };

    private readonly HttpClient _httpClient;

    public WikimediaApi(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<IReadOnlyList<string>> SearchEntitiesAsync(string query, int limit, int offset, CancellationToken cancellationToken)
    {
        var url = $"{WikidataApi}?action=query&format=json&formatversion=2&list=search&srprop=&srlimit={Number(limit)}&sroffset={Number(offset)}&srsearch={Uri.EscapeDataString(query)}";
        using var json = await GetJsonAsync(url, cancellationToken);
        return json.RootElement.GetProperty("query").GetProperty("search").EnumerateArray()
            .Select(result => result.GetProperty("title").GetString())
            .OfType<string>()
            .ToList();
    }

    public async Task<IReadOnlyList<WikidataEntity>> GetEntitiesAsync(IReadOnlyList<string> ids, bool withMbid, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return Array.Empty<WikidataEntity>();
        }

        var props = withMbid ? "labels|descriptions|sitelinks|claims" : "labels|descriptions|sitelinks";
        var sites = string.Join('|', ArticleLanguages.Select(language => language + "wiki"));
        var url = $"{WikidataApi}?action=wbgetentities&format=json&props={props}&languages={string.Join('|', LabelLanguages)}&sitefilter={sites}&ids={Uri.EscapeDataString(string.Join('|', ids))}";
        using var json = await GetJsonAsync(url, cancellationToken);
        var entities = json.RootElement.GetProperty("entities");

        var result = new List<WikidataEntity>();
        foreach (var id in ids)
        {
            if (!entities.TryGetProperty(id, out var entity) || entity.TryGetProperty("missing", out _))
            {
                continue;
            }

            result.Add(new WikidataEntity(id, FirstValue(entity, "labels"), FirstValue(entity, "descriptions"), withMbid ? Mbid(entity) : null, Articles(entity)));
        }
        return result;
    }

    public async Task<WikipediaArticle?> GetArticleAsync(string language, string title, CancellationToken cancellationToken)
    {
        // The host comes from the language: only the Wikipedias of the list.
        if (!ArticleLanguages.Contains(language))
        {
            throw new ArgumentOutOfRangeException(nameof(language), language, "Not a Wikipedia the bot reads.");
        }

        var url = $"https://{language}.wikipedia.org/w/api.php?action=query&format=json&formatversion=2&prop=extracts|info&exintro=1&explaintext=1&inprop=url&titles={Uri.EscapeDataString(title)}";
        using var json = await GetJsonAsync(url, cancellationToken);
        var page = json.RootElement.GetProperty("query").GetProperty("pages")[0];
        if (page.TryGetProperty("missing", out _) || !page.TryGetProperty("canonicalurl", out var pageUrl))
        {
            return null;
        }

        var lead = page.TryGetProperty("extract", out var extract) ? extract.GetString() : null;
        return new WikipediaArticle(page.GetProperty("title").GetString() ?? title, lead?.Trim() ?? string.Empty, new Uri(pageUrl.GetString()!));
    }

    public async Task<string?> SuggestSpellingAsync(string text, CancellationToken cancellationToken)
    {
        // The English Wikipedia knows the most band names; one result is enough, only the suggestion is read.
        var url = $"https://en.wikipedia.org/w/api.php?action=query&format=json&formatversion=2&list=search&srinfo=suggestion&srprop=&srlimit=1&srsearch={Uri.EscapeDataString(text)}";
        using var json = await GetJsonAsync(url, cancellationToken);
        return json.RootElement.GetProperty("query").TryGetProperty("searchinfo", out var info)
            && info.TryGetProperty("suggestion", out var suggestion)
            && suggestion.GetString() is { Length: > 0 } value
                ? value
                : null;
    }

    private async Task<JsonDocument> GetJsonAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        // The action API answers its errors with 200 and an "error" object.
        if (json.RootElement.TryGetProperty("error", out var error))
        {
            var message = $"Wikimedia answered the error [{error.GetProperty("code").GetString()}]: {error.GetProperty("info").GetString()}";
            json.Dispose();
            throw new HttpRequestException(message);
        }
        return json;
    }

    private static string? FirstValue(JsonElement entity, string property)
    {
        if (!entity.TryGetProperty(property, out var values))
        {
            return null;
        }

        foreach (var language in LabelLanguages)
        {
            if (values.TryGetProperty(language, out var value))
            {
                return value.GetProperty("value").GetString();
            }
        }
        return null;
    }

    /// <summary>
    /// The first MusicBrainz artist ID of the item that is not deprecated: merged MusicBrainz artists leave the old ID as
    /// a deprecated statement.
    /// </summary>
    private static string? Mbid(JsonElement entity)
    {
        if (!entity.TryGetProperty("claims", out var claims) || !claims.TryGetProperty(MusicBrainzArtistId, out var statements))
        {
            return null;
        }

        foreach (var statement in statements.EnumerateArray())
        {
            if (statement.TryGetProperty("rank", out var rank) && rank.GetString() == "deprecated")
            {
                continue;
            }
            if (statement.GetProperty("mainsnak").TryGetProperty("datavalue", out var value))
            {
                return value.GetProperty("value").GetString();
            }
        }
        return null;
    }

    private static IReadOnlyDictionary<string, string> Articles(JsonElement entity)
    {
        var result = new Dictionary<string, string>();
        if (!entity.TryGetProperty("sitelinks", out var sitelinks))
        {
            return result;
        }

        foreach (var language in ArticleLanguages)
        {
            if (sitelinks.TryGetProperty(language + "wiki", out var link) && link.GetProperty("title").GetString() is { } title)
            {
                result[language] = title;
            }
        }
        return result;
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
