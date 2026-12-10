using MusicSearcher.Http;
using Shouldly;

namespace MusicSearcher.Tests.Http;

public class MusicServiceHttpOptionsTest
{
    [Fact]
    public void Defaults_RateLimiters_RequestsPerSecondTheServicesAllow()
    {
        // Arrange: MusicBrainz 1, our setlist.fm key 2, Wikimedia 200 a minute and 3 at once, ListenBrainz 1 by its API docs (#100).
        var options = new MusicServiceHttpOptions();

        // Act
        var permits = new[] { options.MusicBrainzRateLimiter, options.SetlistFmRateLimiter, options.WikimediaRateLimiter, options.ListenBrainzRateLimiter }
            .Select(limiter => limiter.GetStatistics()!.CurrentAvailablePermits);

        // Assert
        permits.ShouldBe(new long[] { 1, 2, 3, 1 });
    }
}
