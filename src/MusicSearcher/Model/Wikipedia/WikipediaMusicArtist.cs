using MusicSearcher.Model.Abstract;
using MusicSearcher.MusicService;
using MusicSearcher.MusicService.Wikipedia;

namespace MusicSearcher.Model.Wikipedia;

/// <summary>
/// An artist as Wikidata and Wikipedia know it (#100): the name and the short description of the Wikidata item, the
/// lead of the Wikipedia article as the biography and the article link, which Telegram shows as a preview with the photo.
/// </summary>
public class WikipediaMusicArtist : MusicArtistBase
{
    private readonly string _mbid;
    private readonly WikidataEntity _entity;
    private readonly WikipediaArticle? _article;

    public WikipediaMusicArtist(string mbid, WikidataEntity entity, WikipediaArticle? article)
    {
        _mbid = mbid;
        _entity = entity;
        _article = article;
    }

    public override MusicServiceType MusicServiceType => MusicServiceType.Wikipedia;
    public override string? Name => _entity.Label ?? _article?.Title;
    public override string? MBID => _mbid;
    public override int? Score => default;
    public override string? Biography => string.IsNullOrWhiteSpace(_article?.Lead) ? null : _article.Lead;
    public override string? Description => _entity.Description;
    public override string? Area => default;
    public override string? ActiveYears => default;
    public override string? Type => default;
    public override string? Country => default;
    public override Uri? ExternalUrl => _article?.Url;
}
