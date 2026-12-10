using MusicSearcher.Model.Abstract;
using System.Globalization;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Screens;

/// <summary>
/// Pieces of screen text shared by the screens.
/// </summary>
public static class ScreenText
{
    /// <summary>
    /// Escapes only what Telegram HTML needs; WebUtility.HtmlEncode would also turn "·" and "ö" into numeric entities.
    /// </summary>
    public static string Html(string? text)
    {
        return (text ?? string.Empty).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
    }

    /// <summary>
    /// Cuts at a word boundary and adds "…", so a long text keeps the message under the Telegram limits.
    /// </summary>
    public static string Shorten(string text, int maxLength)
    {
        if (text.Length <= maxLength)
        {
            return text;
        }

        var cut = text[..maxLength];
        var lastSpace = cut.LastIndexOf(' ');
        return (lastSpace > maxLength / 2 ? cut[..lastSpace] : cut).TrimEnd() + "…";
    }

    /// <summary>
    /// The flag of a two-letter country code, a microphone for anything else.
    /// </summary>
    public static string Flag(string? country)
    {
        if (country is not { Length: 2 } || !country.All(char.IsAsciiLetter))
        {
            return "🎤";
        }

        return string.Concat(country.ToUpperInvariant().Select(letter => char.ConvertFromUtf32(0x1F1E6 + letter - 'A')));
    }

    /// <summary>
    /// "Group · United States · 1981 - ", what tells apart artists with the same name. Without them, when MusicBrainz is
    /// busy, the description of Wikidata: "American heavy metal band" (#100).
    /// </summary>
    public static string Describe(MusicArtistBase artist)
    {
        var years = artist.ActiveYears?.Trim(' ', '-');
        var parts = new[]
        {
            artist.Type,
            artist.Area,
            string.IsNullOrEmpty(years) ? null : artist.ActiveYears!.Trim(),
        }.Where(part => !string.IsNullOrWhiteSpace(part)).ToList();
        return parts.Count > 0 ? string.Join(" · ", parts) : artist.Description?.Trim() ?? string.Empty;
    }

    /// <summary>
    /// "31 Oct 2026" from the setlist.fm date "31-10-2026"; any other text stays as it is. The invariant culture has the
    /// English month names and exists in the container, where .NET has no named cultures (#89).
    /// </summary>
    public static string Date(string? date)
    {
        return DateTime.TryParseExact(date, "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed.ToString("d MMM yyyy", CultureInfo.InvariantCulture)
            : date ?? string.Empty;
    }
}
