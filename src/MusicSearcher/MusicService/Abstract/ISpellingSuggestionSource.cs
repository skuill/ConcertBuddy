namespace MusicSearcher.MusicService.Abstract;

/// <summary>
/// A corrected spelling of a search text: "metalika" → "metallica" (#49).
/// </summary>
public interface ISpellingSuggestionSource
{
    /// <summary>
    /// The suggested text, or null when the source has none.
    /// </summary>
    Task<string?> SuggestSpelling(string text);
}
