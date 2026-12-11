using MusicSearcher.Model.Abstract;
using System.Globalization;
using System.Text;

namespace MusicSearcher.Search;

/// <summary>
/// How close a found artist is to the typed text. From the closest: the same name, a name one or two typos away, a
/// name the text starts or ends with ("Metallica One").
/// </summary>
public enum NameMatch
{
    None = 0,
    Words = 1,
    Near = 2,
    Exact = 3,
}

/// <summary>
/// The order of the artist search (#49): the score of MusicBrainz alone put a parody "Metalica" or the British Nirvana
/// next to the bands people mean. The names come first: artists whose name or alias is the text or close to it, then
/// artists the text starts or ends with, then the rest in the order of MusicBrainz. Within the first two groups the
/// listeners of ListenBrainz decide, and the same name counts ten times its listeners, so an obscure artist with
/// exactly the typed name stays first unless a close name is much more listened to. The thresholds come from the
/// test set of #49 (<c>ArtistRankingTest</c>).
/// </summary>
public static class ArtistRanking
{
    /// <summary>
    /// Names this similar are one typo apart for names of five letters or more: "metalica" and "metallica" are 0.89,
    /// "kino" and "king" 0.75.
    /// </summary>
    public const double NearSimilarity = 0.8;

    /// <summary>
    /// The listeners of an artist with exactly the typed name count this many times.
    /// </summary>
    public const long ExactWeight = 10;

    /// <summary>
    /// The first artist opens at once when it has this many times the (weighted) listeners of the next close one.
    /// </summary>
    public const long ConfidenceRatio = 10;

    /// <summary>
    /// A name the text starts or ends with must have this many letters: not "A" in "A Perfect Circle Live".
    /// </summary>
    private const int MinWordsLetters = 3;

    /// <summary>
    /// The closest of the name and the aliases of the artist.
    /// </summary>
    public static NameMatch Match(string text, MusicArtistBase artist)
    {
        var best = NameMatch.None;
        foreach (var name in Names(artist))
        {
            var match = Match(text, name);
            if (match > best)
            {
                best = match;
            }
        }
        return best;
    }

    public static NameMatch Match(string text, string name)
    {
        var typed = Normalize(text);
        var named = Normalize(name);
        if (typed.Length == 0 || named.Length == 0)
        {
            return NameMatch.None;
        }
        if (typed == named)
        {
            return NameMatch.Exact;
        }
        if (Similarity(typed, named) >= NearSimilarity)
        {
            return NameMatch.Near;
        }

        var typedWords = Words(text);
        var nameWords = Words(name);
        return named.Length >= MinWordsLetters && nameWords.Count < typedWords.Count
            && (typedWords.Take(nameWords.Count).SequenceEqual(nameWords) || typedWords.TakeLast(nameWords.Count).SequenceEqual(nameWords))
            ? NameMatch.Words
            : NameMatch.None;
    }

    /// <summary>
    /// No artist is even close to the text: worth trying another spelling of it.
    /// </summary>
    public static bool IsWeak(string text, IEnumerable<MusicArtistBase> artists)
    {
        return artists.All(artist => Match(text, artist) == NameMatch.None);
    }

    /// <summary>
    /// The artists in the order to show; <paramref name="listeners"/> by MBID, a missing one counts as none.
    /// </summary>
    public static IReadOnlyList<MusicArtistBase> Order(string text, IReadOnlyList<MusicArtistBase> artists, IReadOnlyDictionary<string, long> listeners)
    {
        return artists
            .Select((artist, index) => (Artist: artist, Index: index, Match: Match(text, artist)))
            .OrderByDescending(x => Group(x.Match))
            .ThenByDescending(x => Group(x.Match) == 0 ? 0 : Weighted(x.Artist, x.Match, listeners))
            .ThenByDescending(x => x.Match)
            .ThenBy(x => x.Index)
            .Select(x => x.Artist)
            .ToList();
    }

    /// <summary>
    /// The artist to open at once, or null when the user should choose (#94, #49). Among the artists with the typed name
    /// or a close one: the only one, or the first when it has <see cref="ConfidenceRatio"/> times the weighted listeners of
    /// the next. Without their listeners (ListenBrainz did not answer or does not know them): only the one artist with
    /// the typed name and no other close one, so "Metalica" does not open the parody band of that name.
    /// </summary>
    public static MusicArtistBase? Confident(string text, IReadOnlyList<MusicArtistBase> ordered, IReadOnlyDictionary<string, long> listeners)
    {
        var close = ordered
            .Where(artist => !string.IsNullOrEmpty(artist.MBID))
            .Select(artist => (Artist: artist, Match: Match(text, artist)))
            .Where(x => x.Match >= NameMatch.Near)
            .ToList();
        if (close.Count == 0)
        {
            return null;
        }

        if (!close.Any(x => listeners.ContainsKey(x.Artist.MBID!)))
        {
            return close.Count == 1 && close[0].Match == NameMatch.Exact ? close[0].Artist : null;
        }

        if (close.Count == 1)
        {
            return close[0].Artist;
        }

        var first = Weighted(close[0].Artist, close[0].Match, listeners);
        var second = Weighted(close[1].Artist, close[1].Match, listeners);
        return first >= ConfidenceRatio * Math.Max(1, second) ? close[0].Artist : null;
    }

    /// <summary>
    /// Letters and digits in lower case, without marks (<see cref="Diacritics"/>): "Guns N’ Roses" and "guns n roses"
    /// are the same, so are "Björk" and "Bjork", "Røyksopp" and "Royksopp", "ＡＢＢＡ" and "ABBA".
    /// </summary>
    public static string Normalize(string text)
    {
        return string.Concat(Words(text));
    }

    /// <summary>
    /// One minus the edit distance (a swap of two letters is one edit) over the longer length.
    /// </summary>
    public static double Similarity(string a, string b)
    {
        var length = Math.Max(a.Length, b.Length);
        return length == 0 ? 1 : 1 - (double)Distance(a, b) / length;
    }

    private static IEnumerable<string> Names(MusicArtistBase artist)
    {
        if (!string.IsNullOrEmpty(artist.Name))
        {
            yield return artist.Name;
        }
        foreach (var alias in artist.Aliases)
        {
            yield return alias;
        }
    }

    private static int Group(NameMatch match) => match switch
    {
        NameMatch.Exact or NameMatch.Near => 2,
        NameMatch.Words => 1,
        _ => 0,
    };

    private static long Weighted(MusicArtistBase artist, NameMatch match, IReadOnlyDictionary<string, long> listeners)
    {
        var count = artist.MBID != null && listeners.TryGetValue(artist.MBID, out var value) ? value : 0;
        return match == NameMatch.Exact ? count * ExactWeight : count;
    }

    private static List<string> Words(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var c in text)
        {
            // A mark typed as a character of its own: "e" and U+0301 is "é".
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }
            if (char.IsLetterOrDigit(c))
            {
                Diacritics.Append(word, char.ToLowerInvariant(Halfwidth(c)));
            }
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }
        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }
        return words;
    }

    /// <summary>
    /// The fullwidth forms of ASCII (East Asian keyboards) as ASCII: "Ａ" is "A".
    /// </summary>
    private static char Halfwidth(char c)
    {
        return c is >= '\uFF01' and <= '\uFF5E' ? (char)(c - 0xFEE0) : c;
    }

    /// <summary>
    /// The optimal string alignment distance: insertions, deletions, substitutions and swaps of two neighbours.
    /// </summary>
    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
        {
            d[i, 0] = i;
        }
        for (var j = 0; j <= b.Length; j++)
        {
            d[0, j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }
        }
        return d[a.Length, b.Length];
    }
}
