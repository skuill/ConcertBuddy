using ConcertBuddy.ConsoleApp.TelegramBot.Callback;
using ConcertBuddy.ConsoleApp.TelegramBot.Command.Abstract;
using ConcertBuddy.ConsoleApp.TelegramBot.Handler;
using Microsoft.Extensions.Options;
using MusicSearcher;
using MusicSearcher.Model;
using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicService;
using System.Globalization;
using System.Text;
using Telegram.Bot.Types.ReplyMarkups;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Screens;

/// <summary>
/// The artist card: name, what the artist is, a short biography, the Wikipedia article as the preview with the photo (#100).
/// </summary>
public sealed class ArtistScreens
{
    /// <summary>
    /// The card keeps a short biography; the full one has its own button.
    /// </summary>
    public const int MaxBiographyLength = 600;

    /// <summary>
    /// The start parameter of a link to an artist (<c>t.me/&lt;bot&gt;?start=a_&lt;mbid&gt;</c>) and the id prefix of the
    /// artists of the inline search (#14).
    /// </summary>
    public const string SharePrefix = "a_";

    private readonly IMusicSearcherClient _musicSearcher;
    private readonly CallbackCodec _codec;
    private readonly Configuration _configuration;
    private readonly BotIdentity _botIdentity;

    public ArtistScreens(IMusicSearcherClient musicSearcher, CallbackCodec codec, IOptions<Configuration> configuration, BotIdentity botIdentity)
    {
        _musicSearcher = musicSearcher;
        _codec = codec;
        _configuration = configuration.Value;
        _botIdentity = botIdentity;
    }

    /// <summary>
    /// A MusicBrainz id as MusicBrainz writes it; a start parameter or a result id from outside is checked with it.
    /// </summary>
    public static bool IsMbid(string text)
    {
        return Guid.TryParseExact(text, "D", out _);
    }

    /// <summary>
    /// The card of the artist; the search text and offset lead back to the results (an empty text: no search, no button).
    /// A card that a confident match opened at once (#94) calls that button "Not this artist?".
    /// </summary>
    public Task<ScreenResult> CardAsync(string mbid, int searchOffset, string searchText, bool confidentMatch = false)
    {
        return CardAsync(mbid, searchOffset, searchText, confidentMatch, posted: false);
    }

    /// <summary>
    /// The card posted to a group for the artist chosen from the private search list (#14): without the way back to the
    /// search, which only the one who asked saw. When the artist does not load, the private list shows it, and its Try
    /// again chooses the artist again, so the card is still posted.
    /// </summary>
    public Task<ScreenResult> PostedCardAsync(string mbid, int searchOffset, string searchText)
    {
        return CardAsync(mbid, searchOffset, searchText, confidentMatch: false, posted: true);
    }

    private async Task<ScreenResult> CardAsync(string mbid, int searchOffset, string searchText, bool confidentMatch, bool posted)
    {
        MusicArtist artist;
        try
        {
            artist = (MusicArtist)await _musicSearcher.SearchArtistByMBID(mbid);
        }
        catch (MusicServiceUnavailableException exception)
        {
            var action = posted ? CallbackActions.Choose : CallbackActions.Artist;
            var retry = _codec.Encode(action, mbid, searchOffset.ToString(CultureInfo.InvariantCulture), searchText);
            return CommonScreens.Unavailable(exception.Service, retry);
        }

        if (string.IsNullOrEmpty(artist.Name))
        {
            var html = "🤷 MusicBrainz does not have this artist any more. Try the search again.";
            return new ScreenResult(new Screen(html, new InlineKeyboardMarkup(new[] { LastRow(searchOffset, searchText) })), CommandResult.NotFound);
        }

        return posted
            ? new ScreenResult(Card(artist, mbid, 0, string.Empty, confidentMatch: false), CommandResult.Found)
            : new ScreenResult(Card(artist, mbid, searchOffset, searchText, confidentMatch), CommandResult.Found);
    }

    /// <summary>
    /// An artist of the inline search (#14), from the search data alone, so a query costs one search however many
    /// artists it finds. The Open in ConcertBuddy button also makes Telegram report the sent message, which
    /// <see cref="SharedFullCardAsync"/> then fills in. A guest answer (#14) with <paramref name="otherArtists"/> also
    /// gets "Other artists": the inline search of that text in the same chat.
    /// </summary>
    public SharedArtistCard SharedCard(MusicArtistBase artist, string? otherArtists = null)
    {
        var mbid = artist.MBID ?? string.Empty;
        return new SharedArtistCard(
            $"{ScreenText.Flag(artist.Country)} {artist.Name}".Trim(),
            ScreenText.Describe(artist),
            Head(artist),
            PreviewUrl: null,
            SharedKeyboard(mbid, otherArtists));
    }

    /// <summary>
    /// The card that replaces <see cref="SharedCard"/> once the artist was sent (#14): the short Wikipedia lead and
    /// the article as the preview with the photo. Null when the artist is gone or has nothing beyond the light card,
    /// so the sent message is edited only to add something.
    /// </summary>
    /// <exception cref="MusicServiceUnavailableException">MusicBrainz and Wikipedia did not answer.</exception>
    public async Task<SharedArtistCard?> SharedFullCardAsync(string mbid, string? otherArtists = null)
    {
        var artist = (MusicArtist)await _musicSearcher.SearchArtistByMBID(mbid);
        var biography = ShortBiography(artist);
        var previewUrl = artist[MusicServiceType.Wikipedia]?.ExternalUrl?.ToString();
        if (string.IsNullOrEmpty(artist.Name) || (biography.Length == 0 && previewUrl == null))
        {
            return null;
        }

        return new SharedArtistCard(
            $"{ScreenText.Flag(artist.Country)} {artist.Name}".Trim(),
            ScreenText.Describe(artist),
            Head(artist) + biography,
            previewUrl,
            SharedKeyboard(mbid, otherArtists));
    }

    /// <summary>
    /// Open in ConcertBuddy (once the bot knows its username) and, for a guest answer, Other artists; null when neither.
    /// </summary>
    private InlineKeyboardMarkup? SharedKeyboard(string mbid, string? otherArtists)
    {
        var rows = new List<InlineKeyboardButton[]>();
        var link = _botIdentity.StartLink(SharePrefix + mbid);
        if (link != null)
        {
            rows.Add(new[] { InlineKeyboardButton.WithUrl("🎸 Open in ConcertBuddy", link) });
        }
        if (otherArtists != null)
        {
            rows.Add(new[] { InlineKeyboardButton.WithSwitchInlineQueryCurrentChat("🔎 Other artists", otherArtists) });
        }
        return rows.Count == 0 ? null : new InlineKeyboardMarkup(rows);
    }

    /// <summary>
    /// The flag, the name and what the artist is: the top of every card.
    /// </summary>
    private static string Head(MusicArtistBase artist)
    {
        var html = $"{ScreenText.Flag(artist.Country)} <b>{ScreenText.Html(artist.Name)}</b>";
        var description = ScreenText.Describe(artist);
        return description.Length > 0 ? $"{html}\n{ScreenText.Html(description)}" : html;
    }

    /// <summary>
    /// The start of the biography in an expandable quote on a new line, or nothing.
    /// </summary>
    private static string ShortBiography(MusicArtist artist)
    {
        var biography = artist.Biography?.Trim() ?? string.Empty;
        return biography.Length > 0
            ? $"\n<blockquote expandable>{ScreenText.Html(ScreenText.Shorten(biography, MaxBiographyLength))}</blockquote>"
            : string.Empty;
    }

    private Screen Card(MusicArtist artist, string mbid, int searchOffset, string searchText, bool confidentMatch)
    {
        var html = Head(artist);

        // MusicBrainz did not answer and the card came from Wikipedia (#91, #100).
        if (!artist.IsMusicArtistExist(MusicServiceType.MusicBrainz))
        {
            html += $"\n<i>{SearchScreens.WikipediaNote}</i>";
        }

        html += ShortBiography(artist);
        var biography = artist.Biography?.Trim() ?? string.Empty;

        var setlists = InlineKeyboardButton.WithCallbackData("📝 Setlists", _codec.Encode(CallbackActions.Setlists, mbid, "1"));
        setlists.Style = KeyboardButtonStyle.Primary;
        var more = new List<InlineKeyboardButton>();
        // A short lead fits the card as a whole: no button for the same text.
        if (biography.Length > MaxBiographyLength)
        {
            more.Add(InlineKeyboardButton.WithCallbackData("📖 Full biography", _codec.Encode(CallbackActions.Biography, mbid)));
        }
        if (HasTopTracks())
        {
            more.Add(InlineKeyboardButton.WithCallbackData("📻 Top tracks", _codec.Encode(CallbackActions.TopTracks, mbid)));
        }
        var rows = new List<InlineKeyboardButton[]>
        {
            new[] { setlists, InlineKeyboardButton.WithCallbackData("📅 Upcoming", _codec.Encode(CallbackActions.Upcoming, mbid)) },
        };
        if (more.Count > 0)
        {
            rows.Add(more.ToArray());
        }
        rows.Add(LastRow(searchOffset, searchText, confidentMatch));
        return new Screen(html, new InlineKeyboardMarkup(rows), artist[MusicServiceType.Wikipedia]?.ExternalUrl?.ToString());
    }

    /// <summary>
    /// The lead of the Wikipedia article as a rich message, credited to Wikipedia as its license asks (#100).
    /// </summary>
    public async Task<ScreenResult> BiographyAsync(string mbid)
    {
        MusicArtist artist;
        try
        {
            artist = (MusicArtist)await _musicSearcher.SearchArtistByMBID(mbid);
        }
        catch (MusicServiceUnavailableException exception)
        {
            return CommonScreens.Unavailable(exception.Service, _codec.Encode(CallbackActions.Biography, mbid));
        }

        var back = new[] { new[] { InlineKeyboardButton.WithCallbackData("⬅️ Artist", _codec.Encode(CallbackActions.Artist, mbid, "0", string.Empty)) } };
        var biography = artist.Biography?.Trim() ?? string.Empty;
        if (biography.Length == 0)
        {
            var html = $"📖 Wikipedia has no article about <b>{ScreenText.Html(artist.Name)}</b> yet.";
            return new ScreenResult(new Screen(html, new InlineKeyboardMarkup(back)), CommandResult.NotFound);
        }

        var rich = new StringBuilder($"<h3>📖 {ScreenText.Html(artist.Name)}</h3>");
        foreach (var paragraph in biography.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            rich.Append($"<p>{ScreenText.Html(paragraph)}</p>");
        }
        var articleUrl = artist[MusicServiceType.Wikipedia]?.ExternalUrl;
        if (articleUrl != null)
        {
            rich.Append($"<footer>The start of the <a href=\"{ScreenText.Html(articleUrl.ToString())}\">Wikipedia article</a>, text under CC BY-SA 4.0</footer>");
        }
        return new ScreenResult(new Screen(rich.ToString(), new InlineKeyboardMarkup(back), IsRich: true), CommandResult.Found);
    }

    private bool HasTopTracks() => _configuration.IsListenBrainzAvailable();

    private InlineKeyboardButton[] LastRow(int searchOffset, string searchText, bool confidentMatch = false)
    {
        return searchText.Length == 0
            ? new[] { CommonScreens.DeleteButton() }
            : new[] { InlineKeyboardButton.WithCallbackData(confidentMatch ? "🔄 Not this artist?" : "⬅️ Results", SearchScreens.SearchData(_codec, searchText, searchOffset)), CommonScreens.DeleteButton() };
    }
}
