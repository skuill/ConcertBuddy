namespace MusicSearcher.MusicService.Wikipedia;

/// <summary>
/// The lead section of a Wikipedia article as plain text, paragraphs split by line breaks, and the link to the article.
/// </summary>
public sealed record WikipediaArticle(string Title, string Lead, Uri Url);
