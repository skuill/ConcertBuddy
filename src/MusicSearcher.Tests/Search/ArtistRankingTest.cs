using MusicSearcher.Search;
using Shouldly;

namespace MusicSearcher.Tests.Search;

public class ArtistRankingTest
{
    /// <summary>
    /// The test set of #49. The artists are in the order of MusicBrainz as checked live on 2026-12-11 (the first ones);
    /// the listeners of the well-known artists are ListenBrainz users of that day, rounded, the others are made up for
    /// the case. An artist is <c>Name[#tag][=alias...][:listeners]</c>: the tag tells namesakes apart, no listeners
    /// means ListenBrainz does not know the artist.
    /// </summary>
    [Theory]
    // Namesakes: the listened one first and opened at once (MusicBrainz put the British Nirvana second, but the French one last).
    [InlineData("Nirvana", "Nirvana#US:436672 | Nirvana#UK:10148 | Approaching Nirvana:4316 | Nirvana#FR:74", "Nirvana#US | Nirvana#UK | Nirvana#FR | Approaching Nirvana", "Nirvana#US")]
    [InlineData("Metallica", "Metallica:300000 | Metallica#namesake", "Metallica | Metallica#namesake", "Metallica")]
    [InlineData("Genesis", "Genesis:159341 | Tommy Genesis:4636 | Genesis Owusu:4110 | Génesis", "Genesis | Génesis | Tommy Genesis | Genesis Owusu", "Genesis")]
    // Namesakes listened to alike: the user chooses.
    [InlineData("Low", "Low#US:60000 | Low#UK:8000 | Lowlife:20000", "Low#US | Low#UK | Lowlife", "")]
    // The name before the listeners: Kate Bush has more, but the band is called Bush. The rest keeps the order of MusicBrainz.
    [InlineData("Bush", "Kate Bush:167684 | Bush:143715 | Stan Bush:5000 | Johnny Bush:8000", "Bush | Kate Bush | Stan Bush | Johnny Bush", "Bush")]
    [InlineData("Kate Bush", "Kate Bush:167684 | Bush:143715 | Kate Bush Tribute", "Kate Bush | Bush | Kate Bush Tribute", "Kate Bush")]
    [InlineData("Kino", "Кино=Kino:52000 | Kino#GB:1460 | Kino#FR | Kant Kino:2907", "Кино | Kino#GB | Kino#FR | Kant Kino", "Кино")]
    [InlineData("Splin", "Splin#PL:40 | Сплин=Splean=Splin:30000 | Peter Green Splinter Group", "Сплин | Splin#PL | Peter Green Splinter Group", "Сплин")]
    // Typos: a close name with many listeners before an obscure artist with exactly the typed name.
    [InlineData("Metalica", "Metallica:300000 | Metalica#parody:20 | La Naranja:900", "Metallica | Metalica#parody | La Naranja", "Metallica")]
    [InlineData("Rhianna", "Rhianna#singer:40 | Rihanna:500000", "Rihanna | Rhianna#singer", "Rihanna")]
    [InlineData("Rammstien", "Rammstein:150000 | Andreas Rammstein | RAMMSTEIN MEMBERS CLUB", "Rammstein | Andreas Rammstein | RAMMSTEIN MEMBERS CLUB", "Rammstein")]
    [InlineData("sistem of a down", "System of a Down:280000 | Sistem:15 | Various Artists", "System of a Down | Sistem | Various Artists", "System of a Down")]
    [InlineData("Zemfirra", "Земфира=Zemfira:25000 | Rachel Zeffira:3000", "Земфира | Rachel Zeffira", "Земфира")]
    // Known limit: a tribute band has the typed name, MusicBrainz does not give Nirvana for it.
    [InlineData("Nirvanna", "Nirvanna#tribute:3 | Nirvanna the Band:12 | Matt Johnson:900", "Nirvanna#tribute | Nirvanna the Band | Matt Johnson", "Nirvanna#tribute")]
    // Spellings: punctuation, accents, apostrophes.
    [InlineData("ACDC", "AC/DC:200000 | DJ AC-DC | AC/DC UK:30", "AC/DC | DJ AC-DC | AC/DC UK", "AC/DC")]
    [InlineData("guns n roses", "Guns N’ Roses:250000 | Machine Guns N Roses | Ultimate Guns 'n Roses Tribute", "Guns N’ Roses | Machine Guns N Roses | Ultimate Guns 'n Roses Tribute", "Guns N’ Roses")]
    [InlineData("Bjork", "Björk:120000 | Brant Bjork:8000 | Henrik Nordvargr Björkk", "Björk | Brant Bjork | Henrik Nordvargr Björkk", "Björk")]
    // A name and more words: the names the text starts or ends with first, listened first; never opened at once.
    [InlineData("Metallica One", "Metallica:300000 | One#tribute:5 | The Rolling Stones:250000", "Metallica | One#tribute | The Rolling Stones", "")]
    [InlineData("Queen Bohemian Rhapsody", "Bohemian Rhapsody#cover:5 | Queen:400000 | Bohemian Queen:2", "Queen | Bohemian Rhapsody#cover | Bohemian Queen", "")]
    [InlineData("A Perfect Circle Live", "A:100 | A Perfect Circle:90000", "A Perfect Circle | A", "")]
    // Without listeners (ListenBrainz did not answer): only one artist with the typed name and no other close one opens.
    [InlineData("Metallica", "Metallica | Artist", "Metallica | Artist", "Metallica")]
    [InlineData("Metallica", "Metallica | Metallica#namesake", "Metallica | Metallica#namesake", "")]
    [InlineData("Metalica", "Metallica | Metalica#parody", "Metalica#parody | Metallica", "")]
    [InlineData("Rammstien", "Rammstein | Andreas Rammstein", "Rammstein | Andreas Rammstein", "")]
    public void OrderAndConfident_TestSet(string text, string found, string expectedOrder, string expectedConfident)
    {
        // Arrange
        var (artists, listeners) = Parse(found);

        // Act
        var ordered = ArtistRanking.Order(text, artists, listeners);
        var confident = ArtistRanking.Confident(text, ordered, listeners);

        // Assert
        string.Join(" | ", ordered.Cast<SearchArtist>().Select(x => x.Label)).ShouldBe(expectedOrder);
        ((confident as SearchArtist)?.Label ?? string.Empty).ShouldBe(expectedConfident);
    }

    [Theory]
    [InlineData("Metallica", "Metallica", NameMatch.Exact)]
    [InlineData("  METALLICA!", "Metallica", NameMatch.Exact)]
    [InlineData("Bjork", "Björk", NameMatch.Exact)]
    [InlineData("motley crue", "Mötley Crüe", NameMatch.Exact)]
    [InlineData("guns n roses", "Guns N’ Roses", NameMatch.Exact)]
    [InlineData("acdc", "AC/DC", NameMatch.Exact)]
    [InlineData("ＡＢＢＡ", "ABBA", NameMatch.Exact)]
    [InlineData("Елка", "Ёлка", NameMatch.Exact)]
    [InlineData("КИНО", "Кино", NameMatch.Exact)]
    [InlineData("Metalica", "Metallica", NameMatch.Near)]
    [InlineData("Rhianna", "Rihanna", NameMatch.Near)]
    [InlineData("Rammstien", "Rammstein", NameMatch.Near)]
    [InlineData("kino", "king", NameMatch.None)]
    [InlineData("Kino", "Кино", NameMatch.None)]
    [InlineData("Metallica One", "Metallica", NameMatch.Words)]
    [InlineData("Live Metallica", "Metallica", NameMatch.Words)]
    [InlineData("The Who Live", "The Who", NameMatch.Words)]
    [InlineData("Metallica Live One", "Live", NameMatch.None)]
    [InlineData("Metallica", "Metallica One", NameMatch.None)]
    [InlineData("A Perfect Circle Live", "A", NameMatch.None)]
    [InlineData("U2 Live", "U2", NameMatch.None)]
    [InlineData("", "Metallica", NameMatch.None)]
    [InlineData("!!!", "!!!", NameMatch.None)]
    public void Match_TextAndName_HowClose(string text, string name, NameMatch expected)
    {
        ArtistRanking.Match(text, name).ShouldBe(expected);
    }

    [Fact]
    public void Match_Artist_TheClosestOfTheNameAndTheAliases()
    {
        // Arrange
        var artist = SearchArtist.Numbered("Кино", 1, "Kinoo", "Kino");

        // Act, Assert
        ArtistRanking.Match("Kino", artist).ShouldBe(NameMatch.Exact);
        ArtistRanking.Match("Kin", artist).ShouldBe(NameMatch.None);
    }

    [Fact]
    public void IsWeak_NoArtistCloseToTheText_True()
    {
        ArtistRanking.IsWeak("Metalica", Array.Empty<SearchArtist>()).ShouldBeTrue();
        ArtistRanking.IsWeak("Metalica", new[] { SearchArtist.Numbered("La Naranja", 1) }).ShouldBeTrue();
        ArtistRanking.IsWeak("Metalica", new[] { SearchArtist.Numbered("La Naranja", 1), SearchArtist.Numbered("Metallica", 2) }).ShouldBeFalse();
        ArtistRanking.IsWeak("Metallica One", new[] { SearchArtist.Numbered("Metallica", 1) }).ShouldBeFalse();
    }

    [Fact]
    public void Confident_ArtistWithoutMbid_NeverOpened()
    {
        // Arrange: the card goes by MBID.
        var artists = new[] { new SearchArtist("Metallica", string.Empty) };

        // Act, Assert
        ArtistRanking.Confident("Metallica", artists, new Dictionary<string, long>()).ShouldBeNull();
    }

    [Theory]
    [InlineData(300_000, 30_000, "Metallica")]
    [InlineData(300_000, 30_001, "")]
    [InlineData(1, 0, "Metallica")]
    [InlineData(0, 0, "")]
    public void Confident_TwoNamesakes_TenTimesTheListenersOfTheNext(long first, long second, string expected)
    {
        // Arrange
        var artists = new[] { SearchArtist.Numbered("Metallica", 1), SearchArtist.Numbered("Metallica#namesake", 2) };
        var listeners = new Dictionary<string, long> { [artists[0].MBID!] = first, [artists[1].MBID!] = second };

        // Act
        var confident = ArtistRanking.Confident("Metallica", artists, listeners) as SearchArtist;

        // Assert
        (confident?.Label ?? string.Empty).ShouldBe(expected);
    }

    [Theory]
    [InlineData("Guns N’ Roses", "gunsnroses")]
    [InlineData("Mötley Crüe", "motleycrue")]
    [InlineData("Ёлка", "елка")]
    [InlineData("ＡＢＢＡ", "abba")]
    [InlineData("Røyksopp", "royksopp")]
    [InlineData("Sigur Rós", "sigurros")]
    [InlineData("Die Ärzte Straße", "diearztestrasse")]
    [InlineData("Motörhead", "motorhead")]
    [InlineData("Beyonce\u0301", "beyonce")]
    [InlineData("Ελευθερία", "ελευθερια")]
    [InlineData("Мой Йод", "моййод")]
    [InlineData("", "")]
    public void Normalize_Text_LettersAndDigitsInLowerCaseWithoutAccents(string text, string expected)
    {
        ArtistRanking.Normalize(text).ShouldBe(expected);
    }

    [Fact]
    public void Normalize_InvalidSurrogate_TheLettersWithoutAnError()
    {
        ArtistRanking.Normalize("\uD800abc").ShouldBe("abc");
    }

    [Theory]
    [InlineData("metalica", "metallica", 0.889)]
    [InlineData("rhianna", "rihanna", 0.857)]
    [InlineData("kino", "king", 0.75)]
    [InlineData("abc", "abc", 1.0)]
    [InlineData("", "", 1.0)]
    public void Similarity_TwoNames_OneMinusTheEditsOverTheLongerLength(string a, string b, double expected)
    {
        ArtistRanking.Similarity(a, b).ShouldBe(expected, tolerance: 0.001);
    }

    private static (IReadOnlyList<SearchArtist> Artists, IReadOnlyDictionary<string, long> Listeners) Parse(string found)
    {
        var artists = new List<SearchArtist>();
        var listeners = new Dictionary<string, long>();
        foreach (var item in found.Split(" | "))
        {
            var parts = item.Split(':');
            var names = parts[0].Split('=');
            var artist = SearchArtist.Numbered(names[0], artists.Count + 1, names[1..]);
            artists.Add(artist);
            if (parts.Length > 1)
            {
                listeners[artist.MBID!] = long.Parse(parts[1]);
            }
        }
        return (artists, listeners);
    }
}
