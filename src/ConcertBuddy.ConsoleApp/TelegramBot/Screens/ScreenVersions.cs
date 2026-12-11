using System.Collections.Concurrent;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Screens;

/// <summary>
/// The latest tap on a message wins (#92). Updates run in parallel, and a tap that waits for MusicBrainz retries can end
/// seconds after a newer tap on the same message: every tap takes the next version of its message, and only the latest
/// version may still replace the screen. A message is kept here only while a tap on it is in progress.
/// </summary>
public sealed class ScreenVersions
{
    private readonly ConcurrentDictionary<ScreenMessage, long> _latest = new();
    private long _lastVersion;

    /// <summary>
    /// Messages with a tap in progress.
    /// </summary>
    internal int Count => _latest.Count;

    internal long Begin(ScreenMessage message)
    {
        var version = Interlocked.Increment(ref _lastVersion);
        _latest[message] = version;
        return version;
    }

    /// <summary>
    /// False also when the message is gone from here: a newer tap started and ended in the meantime.
    /// </summary>
    internal bool IsLatest(ScreenMessage message, long version)
    {
        return _latest.TryGetValue(message, out var latest) && latest == version;
    }

    internal void End(ScreenMessage message, long version)
    {
        // Only the latest tap removes the message: an older one ends while the newer one still works.
        _latest.TryRemove(new KeyValuePair<ScreenMessage, long>(message, version));
    }
}
