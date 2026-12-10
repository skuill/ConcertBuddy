namespace ConcertBuddy.ConsoleApp.TelegramBot.Command;

/// <summary>
/// The MusicBrainz id of an artist sent through inline mode (#14): from its link (t.me/&lt;bot&gt;?start=a_&lt;mbid&gt;)
/// or from the result Telegram reports as sent.
/// </summary>
public sealed record SharedArtistId(string Mbid);
