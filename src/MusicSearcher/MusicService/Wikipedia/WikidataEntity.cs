namespace MusicSearcher.MusicService.Wikipedia;

/// <summary>
/// A Wikidata item of an artist: its name, the short description ("American heavy metal band"), the MusicBrainz artist
/// ID (property P434) and the titles of its Wikipedia articles by language ("en" → "Metallica").
/// </summary>
public sealed record WikidataEntity(string Id, string? Label, string? Description, string? Mbid, IReadOnlyDictionary<string, string> Articles);
