using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicService;

namespace MusicSearcher.Tests.Search;

/// <summary>
/// An artist of a search result with a name, aliases and a label that tells namesakes apart in a test.
/// </summary>
internal sealed class SearchArtist : MusicArtistBase
{
    private readonly string[] _aliases;

    public SearchArtist(string label, string mbid, params string[] aliases)
    {
        Label = label;
        Name = label.Split('#')[0];
        MBID = mbid;
        _aliases = aliases;
    }

    /// <summary>
    /// The name with a tag after <c>#</c> for namesakes: "Nirvana#UK".
    /// </summary>
    public string Label { get; }

    public override string? Name { get; }

    public override string? MBID { get; }

    public override IReadOnlyList<string> Aliases => _aliases;

    public override MusicServiceType MusicServiceType => MusicServiceType.MusicBrainz;

    public override int? Score => null;

    public override string? Biography => null;

    public override string? Area => null;

    public override string? ActiveYears => null;

    public override string? Type => null;

    public override string? Country => null;

    public override Uri? ExternalUrl => null;

    public override string ToString() => Label;

    /// <summary>
    /// Artist number <paramref name="number"/>, each with its own MBID.
    /// </summary>
    public static SearchArtist Numbered(string label, int number, params string[] aliases)
    {
        return new SearchArtist(label, $"00000000-0000-0000-0000-{number:D12}", aliases);
    }
}
