using System.Text;

namespace MusicSearcher.MusicBrainz;

/// <summary>
/// The text of the user as a MusicBrainz search query (#49). MusicBrainz parses the query with Lucene syntax: without a
/// field it looks in the name, the aliases and the sort name; the words are joined by OR, and uppercase AND, OR, NOT
/// and the characters <c>+ - &amp; | ! ( ) { } [ ] ^ " ~ * ? : \ /</c> are syntax
/// (https://musicbrainz.org/doc/Indexed_Search_Syntax).
/// </summary>
public static class SearchQuery
{
    private const string SpecialCharacters = "+-&|!(){}[]^\"~*?:\\/";

    private static readonly HashSet<string> Operators = new(StringComparer.Ordinal) { "AND", "OR", "NOT" };

    /// <summary>
    /// The words as they are, with the syntax escaped. Unlike a phrase in quotes, every word need not be there:
    /// "Metallica One" finds Metallica, and "sistem of a down" finds System of a Down. It finds the same as the plain
    /// search of the website (<c>dismax=true</c>, checked live on 15 texts in #49).
    /// </summary>
    public static string Plain(string text)
    {
        return string.Join(' ', Words(text).Select(Escape));
    }

    /// <summary>
    /// Every word must be there, each with one typo allowed (<c>~1</c>, an edit distance), except words of one or two
    /// letters: "metalika" finds Metallica, "Zemfirra" finds Земфира by its Latin alias Zemfira. Two typos found more
    /// wrong artists in the live check (#49), so one.
    /// </summary>
    public static string Similar(string text)
    {
        return string.Join(" AND ", Words(text).Select(word => word.Count(char.IsLetterOrDigit) > 2 ? Escape(word) + "~1" : Escape(word)));
    }

    private static IEnumerable<string> Words(string text)
    {
        return text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    }

    private static string Escape(string word)
    {
        // "Florence AND the Machine": the band, not an operator.
        if (Operators.Contains(word))
        {
            return word.ToLowerInvariant();
        }

        var result = new StringBuilder(word.Length);
        foreach (var c in word)
        {
            if (SpecialCharacters.Contains(c))
            {
                result.Append('\\');
            }
            result.Append(c);
        }
        return result.ToString();
    }
}
