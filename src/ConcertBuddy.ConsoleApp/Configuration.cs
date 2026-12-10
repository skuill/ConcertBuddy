namespace ConcertBuddy.ConsoleApp;

public class Configuration
{
    /// <summary>
    /// Bot token is a key that required to authorize the bot and send requests to the Bot API.
    /// Documentation: https://telegrambots.github.io/book/1/quickstart.html
    /// </summary>
    public string? TelegramToken { get; set; }

    /// <summary>
    /// Setlist.fm API key from https://www.setlist.fm/settings/api (link for logged in users only) 
    /// If you're no registered user yet, then register first (it's free): https://www.setlist.fm/signup
    /// Documentation: https://api.setlist.fm/docs/1.0/index.html
    /// </summary>
    public string? SetlistFmApiKey { get; set; }

    /// <summary>
    /// Token of a ListenBrainz account for the top tracks of an artist; without it the card has no Top tracks button.
    /// Sign in at https://listenbrainz.org with a MusicBrainz account (free), the token is at https://listenbrainz.org/settings/
    /// </summary>
    public string? ListenBrainzToken { get; set; }

    /// <summary>
    /// To access Yandex API you need authorization. You can do it via OAuth token
    /// Documentation 1: https://yandexmusicapicsharp.readthedocs.io/ru/latest/client/root.html
    /// Documentation 2: https://yandex-music.readthedocs.io/en/main/
    /// </summary>
    public string? YandexToken { get; set; }

    /// <summary>
    /// Secret of the pseudonymous user key in the logs (HMAC of the Telegram user id). Without it the logs have no user key.
    /// Any long random string, for example from `openssl rand -hex 32`. Changing it starts the counting of users anew.
    /// </summary>
    public string? UserKeySecret { get; set; }

    public bool IsSetlistFmAvailable() => !string.IsNullOrWhiteSpace(SetlistFmApiKey);

    public bool IsListenBrainzAvailable() => !string.IsNullOrWhiteSpace(ListenBrainzToken);

    public bool IsYandexAvailable() => !string.IsNullOrEmpty(YandexToken);

    /// <summary>
    /// The music services for the start line of the log, with the setting a service misses:
    /// "MusicBrainz on, Wikipedia on, Setlist.fm on, ListenBrainz off (no ListenBrainzToken), Yandex Music on".
    /// </summary>
    public string DescribeMusicServices()
    {
        return string.Join(", ", new[]
        {
            "MusicBrainz on",
            "Wikipedia on",
            Describe("Setlist.fm", IsSetlistFmAvailable(), nameof(SetlistFmApiKey)),
            Describe("ListenBrainz", IsListenBrainzAvailable(), nameof(ListenBrainzToken)),
            Describe("Yandex Music", IsYandexAvailable(), nameof(YandexToken)),
        });

        static string Describe(string service, bool available, string setting) => available ? $"{service} on" : $"{service} off (no {setting})";
    }
}
