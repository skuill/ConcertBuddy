using MusicSearcher.Model;
using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicBrainz;

namespace MusicSearcher;

public interface IMusicSearcherClient : IDisposable
{
    /// <summary>
    /// The artist from MusicBrainz with what the other services know about it; an empty artist (no name) when MusicBrainz has none.
    /// When MusicBrainz does not answer: what Wikipedia knows by the MBID, without MusicBrainz in it (see <c>IsMusicArtistExist</c>).
    /// </summary>
    /// <exception cref="MusicServiceUnavailableException">MusicBrainz did not answer, and Wikipedia did not either.</exception>
    Task<MusicArtistBase> SearchArtistByMBID(string artistMBID);

    Task<MusicArtistBase> SearchArtistByName(string name, ScoreType scoreType = ScoreType.MusicBrainz);

    /// <summary>
    /// Artists of MusicBrainz for the name, best first; empty when nothing is found.
    /// When MusicBrainz does not answer: the artists of Wikidata that have an MBID.
    /// </summary>
    /// <exception cref="MusicServiceUnavailableException">MusicBrainz did not answer, and Wikidata did not either.</exception>
    Task<IEnumerable<MusicArtistBase>> SearchArtistsByName(string name, ScoreType scoreType = ScoreType.MusicBrainz, int limit = 5, int offset = 0);

    /// <summary>
    /// Artists of MusicBrainz whose names are close to the text, one typo per word allowed ("metalika" → Metallica), best
    /// first: the last turn of a search that found no close artist (#49). Empty when nothing is found or MusicBrainz does
    /// not answer (logged as a warning): the user then sees what the first search found.
    /// </summary>
    Task<IReadOnlyList<MusicArtistBase>> SearchArtistsBySimilarName(string name, int limit);

    /// <summary>
    /// Listeners of the artists by MBID from ListenBrainz (#49); an artist it does not know is left out. Empty without
    /// ListenBrainz in the settings. When ListenBrainz does not answer in time: what is in its cache, and a warning.
    /// <paramref name="cachedOnly"/> asks no service: for the inline search, which runs on every typed letter.
    /// </summary>
    Task<IReadOnlyDictionary<string, long>> GetArtistListeners(IReadOnlyCollection<string> mbids, bool cachedOnly = false);

    /// <summary>
    /// The corrected spelling of the text from the Wikipedia search ("metalika" → "metallica", #49); null when there is
    /// none or Wikipedia does not answer (logged as a warning).
    /// </summary>
    Task<string?> SuggestSpelling(string text);

    Task<MusicTrackBase> SearchTrack(string artistName, string trackName);

    /// <summary>
    /// Return TOP tracks from available music services (ListenBrainz since #100)
    /// </summary>
    /// <exception cref="MusicServiceUnavailableException">MusicBrainz did not answer for the artist, or a service of top tracks failed and none gave any.</exception>
    Task<IEnumerable<MusicTrackBase>> SearchTopTracks(string artistMBID);

    Task<MusicLyric> SearchLyric(string artistName, string songName);

    Task<MusicRecording?> SearchRecordByName(string artistMBID, string recordingName);

    /// <summary>
    /// Null when setlist.fm has nothing (it answers 404).
    /// </summary>
    /// <exception cref="MusicServiceUnavailableException">setlist.fm did not answer.</exception>
    Task<MusicSetlists?> SearchArtistSetlists(string artistMBID, int page = 1);

    /// <summary>
    /// Null when setlist.fm has nothing (it answers 404).
    /// </summary>
    /// <exception cref="MusicServiceUnavailableException">setlist.fm did not answer.</exception>
    Task<MusicSetlist?> SearchSetlist(string setlistId);
}
