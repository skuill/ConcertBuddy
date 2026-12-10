using Microsoft.Extensions.Internal;

namespace MusicSearcher.Caching;

/// <summary>
/// The clock of a <c>MemoryCache</c> from a time provider, so the entries expire by the time of the tests too.
/// </summary>
internal sealed class TimeProviderClock : ISystemClock
{
    private readonly TimeProvider _timeProvider;

    public TimeProviderClock(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public DateTimeOffset UtcNow => _timeProvider.GetUtcNow();
}
