namespace MusicSearcher.MusicService.Wikipedia;

/// <summary>
/// The Wikidata and Wikipedia calls used by <see cref="WikipediaServiceClient"/>.
/// </summary>
public interface IWikimediaApi
{
    /// <summary>
    /// Ids of the Wikidata items ("Q15920") that the search query finds, best first.
    /// </summary>
    Task<IReadOnlyList<string>> SearchEntitiesAsync(string query, int limit, int offset, CancellationToken cancellationToken);

    /// <summary>
    /// The items in the order of the ids; missing ones are left out. <paramref name="withMbid"/> also reads the
    /// statements of the items for the MusicBrainz artist ID, which makes the answer much bigger.
    /// </summary>
    Task<IReadOnlyList<WikidataEntity>> GetEntitiesAsync(IReadOnlyList<string> ids, bool withMbid, CancellationToken cancellationToken);

    /// <summary>
    /// The lead of the article in the Wikipedia of the language; null when there is no such article.
    /// </summary>
    Task<WikipediaArticle?> GetArticleAsync(string language, string title, CancellationToken cancellationToken);

    /// <summary>
    /// The "Did you mean" of the English Wikipedia search for the text ("metalika" → "metallica"); null when it has none.
    /// </summary>
    Task<string?> SuggestSpellingAsync(string text, CancellationToken cancellationToken);
}
