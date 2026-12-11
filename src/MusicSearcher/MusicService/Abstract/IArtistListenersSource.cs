namespace MusicSearcher.MusicService.Abstract;

/// <summary>
/// How many people listen to an artist: orders artists with the same name in the search (#49).
/// </summary>
public interface IArtistListenersSource
{
    /// <summary>
    /// The listeners of each artist the source knows, by MBID; an artist it does not know is left out.
    /// <paramref name="cachedOnly"/> asks no service and gives only what is in the cache.
    /// </summary>
    Task<IReadOnlyDictionary<string, long>> GetArtistListeners(IReadOnlyCollection<string> mbids, bool cachedOnly, CancellationToken cancellationToken = default);
}
