using System.Collections.Frozen;
using System.Text;

namespace MusicSearcher.Search;

/// <summary>
/// Letters with marks as the plain letters people type (#49): "ö" is "o", "ø" is "o", "æ" is "ae", "ё" is "е". The bot
/// runs with the invariant globalization (#89), where <see cref="string.Normalize()"/> leaves the text as it is, so the
/// letters come from this table: the lower-case letters of Latin-1, Latin Extended-A, -B and Additional, and Greek that
/// decompose (NFKD) to a letter and marks, and letters people type without their mark although they do not decompose
/// (ø, ł, đ, æ, œ, ß, þ, ё). Not й: it is a letter of its own in Russian. Generated with the Unicode data of Python
/// (<c>unicodedata.normalize("NFKD", letter)</c> without the combining marks); to add a letter, add it to both strings at
/// the same place.
/// </summary>
internal static class Diacritics
{
    private const string From = "àáâãäåçèéêëìíîïðñòóôõöøùúûüýÿāăąćĉċčďđēĕėęěĝğġģĥħĩīĭįıĵķĺļľŀłńņňōŏőŕŗřśŝşšţťŧũūŭůűųŵŷźżžſƀƚơưǎǐǒǔǖǘǚǜǟǡǧǩǫǭǯǰǵǹǻǿȁȃȅȇȉȋȍȏȑȓȕȗșțȟȧȩȫȭȯȱȳΐάέήίΰϊϋόύώϐϑϕϖϰϱϲϵёḁḃḅḇḉḋḍḏḑḓḕḗḙḛḝḟḡḣḥḧḩḫḭḯḱḳḵḷḹḻḽḿṁṃṅṇṉṋṍṏṑṓṕṗṙṛṝṟṡṣṥṧṩṫṭṯṱṳṵṷṹṻṽṿẁẃẅẇẉẋẍẏẑẓẕẖẗẘẙẛạảấầẩẫậắằẳẵặẹẻẽếềểễệỉịọỏốồổỗộớờởỡợụủứừửữựỳỵỷỹ";

    private const string To = "aaaaaaceeeeiiiidnoooooouuuuyyaaaccccddeeeeegggghhiiiiijklllllnnnooorrrsssstttuuuuuuwyzzzsblouaiouuuuuaagkooʒjgnaoaaeeiioorruusthaeooooyιαεηιυιυουωβθφπκρςεеabbbcdddddeeeeefghhhhhiikkkllllmmmnnnnoooopprrrrsssssttttuuuuuvvwwwwwxxyzzzhtwysaaaaaaaaaaaaeeeeeeeeiioooooooooooouuuuuuuyyyy";

    private static readonly FrozenDictionary<char, string> Letters = From
        .Zip(To, (letter, plain) => KeyValuePair.Create(letter, plain.ToString()))
        .Concat(new Dictionary<char, string> { ['ß'] = "ss", ['æ'] = "ae", ['þ'] = "th", ['ĳ'] = "ij", ['œ'] = "oe", ['ǆ'] = "dz", ['ǉ'] = "lj", ['ǌ'] = "nj", ['ǣ'] = "ae", ['ǳ'] = "dz", ['ǽ'] = "ae" })
        .ToFrozenDictionary();

    /// <summary>
    /// Appends the plain letters of a lower-case letter, or the letter itself when it has no marks.
    /// </summary>
    public static void Append(StringBuilder builder, char lower)
    {
        if (Letters.TryGetValue(lower, out var plain))
        {
            builder.Append(plain);
        }
        else
        {
            builder.Append(lower);
        }
    }
}
