using MusicSearcher.MusicBrainz;
using Shouldly;

namespace MusicSearcher.Tests.MusicBrainz;

public class SearchQueryTest
{
    [Theory]
    [InlineData("Metallica", "Metallica")]
    [InlineData("  Metallica   One ", "Metallica One")]
    [InlineData("AC/DC", @"AC\/DC")]
    [InlineData("Florence AND the Machine", "Florence and the Machine")]
    [InlineData("NOT OR And", "not or And")]
    [InlineData("!!!", @"\!\!\!")]
    [InlineData("Guns N' Roses", "Guns N' Roses")]
    [InlineData("+-&|(){}[]^\"~*?:\\/", @"\+\-\&\|\(\)\{\}\[\]\^\""\~\*\?\:\\\/")]
    [InlineData("Кино", "Кино")]
    [InlineData("", "")]
    public void Plain_Text_WordsWithTheSyntaxEscaped(string text, string expected)
    {
        SearchQuery.Plain(text).ShouldBe(expected);
    }

    [Theory]
    [InlineData("metalika", "metalika~1")]
    [InlineData("Zemfirra  Ramazanova", "Zemfirra~1 AND Ramazanova~1")]
    [InlineData("system of a down", "system~1 AND of AND a AND down~1")]
    [InlineData("AC/DC", @"AC\/DC~1")]
    [InlineData("U2", "U2")]
    [InlineData("Guns AND Roses", "Guns~1 AND and~1 AND Roses~1")]
    [InlineData("!!!", @"\!\!\!")]
    [InlineData("", "")]
    public void Similar_Text_EveryWordWithOneTypoExceptShortOnes(string text, string expected)
    {
        SearchQuery.Similar(text).ShouldBe(expected);
    }
}
