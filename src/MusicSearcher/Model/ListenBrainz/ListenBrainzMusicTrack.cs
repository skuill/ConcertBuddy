using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicService;

namespace MusicSearcher.Model.ListenBrainz;

/// <summary>
/// A popular recording of an artist on ListenBrainz (#100): only its name and artist, the bot plays it from Yandex Music.
/// </summary>
public class ListenBrainzMusicTrack : MusicTrackBase
{
    private readonly string _name;
    private readonly string? _artistName;

    public ListenBrainzMusicTrack(string name, string? artistName)
    {
        _name = name;
        _artistName = artistName;
    }

    public override MusicServiceType MusicServiceType => MusicServiceType.ListenBrainz;

    public override string? TrackName => _name;

    public override string? DownloadLink => default;

    public override string? TrackExternalLink => default;

    public override string? AlbumName => default;

    public override string? AlbumExternalLink => default;

    public override IEnumerable<string>? ArtistsNames => string.IsNullOrWhiteSpace(_artistName) ? default : new[] { _artistName };

    public override IEnumerable<KeyValuePair<string, string>>? ArtistsExternalLinks => default;

    public override TimeSpan? Duration => default;
}
