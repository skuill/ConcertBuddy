# External services

How the bot calls the music services. Settings: `src/MusicSearcher/Http/` (`MusicServiceHttpOptions`).

| Service | Limit of the service | What the bot does |
|---|---|---|
| MusicBrainz | about 1 request per second, `503` over the limit, needs an application User-Agent | 1 request per second, own User-Agent, 3 attempts in up to 4 seconds per turn, answers cached in memory for a day |
| Setlist.fm | our key: 2 requests per second and 1,440 per day | 2 requests per second, retries, 10 seconds at most, a `404` means "no data" |
| Lyrics sites (LyricsScraperNET) | | 10 seconds per provider (`ProviderTimeout` of the library) |
| Wikidata and Wikipedia | 200 requests a minute with a User-Agent that names the client and a contact, at most 3 at once | own User-Agent, 3 requests per second, one retry, 5 seconds for the whole artist (three calls); the biography, the article link and the second turn of the artist search and card |
| ListenBrainz | needs a token; its [API docs](https://listenbrainz.readthedocs.io/en/latest/users/api/index.html) ask for at most 1 call per second and a User-Agent with the version and a contact; may show a browser check page instead of the API | 1 request per second, own User-Agent, one retry, the top tracks and the listeners of artists cached for a day, 2 seconds for the listeners of a search |
| Yandex Music | | the client library takes no `HttpClient`: no retries, no timeout of ours |

## Retries and timeouts

Retries come after `408`, `429`, `5xx`, network errors and a timed out attempt. Every call has two timeouts: one attempt, and the whole call with its retries and the time in the queue of the rate limiter (#91).

| Service | Retries | One attempt | The whole call |
|---|---|---|---|
| MusicBrainz | up to 2, 1 second apart | 3 seconds | 4 seconds |
| Setlist.fm | up to 2, after 2 and 4 seconds | 5 seconds | 10 seconds |
| Wikidata, Wikipedia | 1, after 1 second | 3 seconds | 4 seconds |
| ListenBrainz | 1, after 1 second | 3 seconds | 4 seconds |

How the numbers were chosen: MusicBrainz answers in 0.05 to 0.6 seconds, about 1.4 on a new connection (TLS), a `503` in 0.05 to 0.6 seconds (measured 2026-11-21); Setlist.fm took 0.8 seconds for the setlists screen on the dev bot; Wikidata and Wikipedia answered in 0.1 to 1.2 seconds per call and ListenBrainz in 0.2 to 0.4 (measured 2026-12-10, #100). An attempt gets two to three times the slowest answer. The whole call is what a user still waits for in a chat; the default of `AddStandardResilienceHandler` (10 seconds per attempt, 30 in total) is meant for calls between services and is too long here. No hedging: a second request in parallel breaks the 1 request per second rule.

The delays are always ours: a busy MusicBrainz sends `Retry-After: 0` or `1`, and following it made all retries come at once and fail too.

### A busy MusicBrainz

When MusicBrainz is overloaded (often in the European evening), it sheds requests of all clients, not ours for our rate: `503` with `X-RateLimit-Zone: global` and `X-RateLimit-Who: global`, or `X-RateLimit-Zone: search` and `X-RateLimit-Who: search-shed`, always with `Retry-After: 1`. Measured on 2026-11-21 (#93): 35 of 60 searches 1.1 seconds apart got `503`, mixed with successes and at most 5 in a row; a new connection or a pause before the request made no difference. Each request is shed on its own, so attempts one second apart work better than a few with long delays: three attempts all fail with a chance of about 20% at that rate, and then Wikipedia answers (below).

`MusicBrainzBusyLogger` logs every busy answer with these headers and the time since the previous request (`docs/logging.md`).

Requests over the limit wait in a queue of up to 20 requests; when the queue is full, the request fails.

## Cache

The MusicBrainz client asks `MemoryRequestCache` before every request, by the request URL: the artist search, the artist by MBID and the recording search of a track come from memory for a day, within 16 MB. An error answer is not cached. `WikipediaServiceClient` keeps the artist of an MBID for a day, also "Wikidata has no such artist" (up to 1,024 artists); a timeout or an error is not cached. `ListenBrainzServiceClient` keeps the top tracks of an MBID and the listeners of an artist for a day (up to 10,000 artists, also "ListenBrainz does not know it"). `WikipediaServiceClient` keeps the spelling suggestion of a search text for a day. On top of it `MusicSearcherClient` keeps the full artist (with what the other services know) for 10 minutes. All of them live as long as the bot runs; a restart starts empty.

## In turn: MusicBrainz, Wikipedia, MusicBrainz

The artist search and the card ask the services in turn (#91): MusicBrainz (one call, up to 3 attempts in about 2 seconds, 4 at most), then Wikidata and Wikipedia (up to 5 seconds), then MusicBrainz once more, and only then "busy, try again". Nothing is remembered between the searches: every search starts with MusicBrainz, which has the country, type and years. When MusicBrainz is down, the user gets Wikipedia in about 3 to 4 seconds; the longest wait, when all three turns hang, is about 13 seconds.

No circuit breaker: a breaker opens on a share of failures within a sampling window and a minimum number of requests (the standard handler: 10% of at least 100 requests in 30 seconds). The bot makes a few requests an hour, so such a breaker would never open, and one that opens after a single failure would leave a working MusicBrainz unused.

What Wikidata and Wikipedia give (#100):

- **Search:** the Wikidata search `<name> haswbstatement:P434`, which finds only items with a MusicBrainz artist ID (property P434), the same page and offset. The list has names and the short Wikidata description, for example "American heavy metal band" (Wikidata has no country, type or years in this form).
- **Card:** the Wikidata item with `haswbstatement:P434=<mbid>`, its name and description, and the lead of its Wikipedia article: English, otherwise Russian, otherwise none. Such a card is not cached by `MusicSearcherClient`, so the next tap shows the full card again once MusicBrainz answers.
- Both screens say in italics that MusicBrainz is busy and the data comes from Wikidata (the list) or Wikipedia (the card).
- When Wikidata does not answer or has no artist with an MBID for the search, MusicBrainz gets its second turn.
- A busy Wikidata search answers `200` with the error `cirrussearch-too-busy-error` and no data. `WikimediaBusyHandler` makes it a `503`, so the search gets its one retry a second later like any busy answer (#100).

The other screens that need the artist (setlists, upcoming, top tracks, biography) get the same Wikipedia card, so they work while MusicBrainz is busy. Playing a track still needs MusicBrainz for the recording search.

## The artist search (#49)

`ArtistSearch` (`docs/screens.md`) asks three services:

- **MusicBrainz**, the artist search with the words of the text, escaped (`SearchQuery.Plain`). It finds the same as the plain search of the website (`dismax=true`, checked on 15 texts) and goes through the same cache, retries and turns as before. A search that finds no close artist may ask once more for names with one typo per word (`SearchQuery.Similar`, `word~1`; two typos found more wrong artists). That call has no Wikidata turn: when it fails, a `Warning` and the user sees what the first search found.
- **ListenBrainz**, `POST /1/popularity/artist` with up to 25 MBIDs and the token: `total_user_count` of every artist it knows, `null` for the others. The body goes with its length: ListenBrainz answers a chunked body (what `JsonContent` of .NET sends) with `400`. Asked only for the MBIDs not in the cache, within 2 seconds; when it does not answer, the search goes on with what is cached (a `Warning`). The inline search reads only the cache. Live on 2026-12-11: Nirvana (US) 436,672 users, Nirvana (UK) 10,148; Kate Bush 167,684, the band Bush 143,715, which is why the name decides before the listeners.
- **Wikipedia**, the spelling suggestion of the English Wikipedia search (`list=search&srinfo=suggestion`): "metalika" is "metallica", "sistem of a down" is "system of a down". It fixes typos, not other scripts, and it suggests changes to correct names too ("rammstein" to "ramstein"), so the search takes it only when the typed text found no close artist and the suggestion does. Within the usual 5 seconds of Wikipedia; when it does not answer, a `Warning` and the next turn.

## Wikipedia and ListenBrainz on every card

When MusicBrainz answers, the card still asks Wikipedia by the MBID for the lead (the biography) and the article link; the Wikidata description shows only when MusicBrainz gives no type, area or years. The article link is the preview of the card, so Telegram shows the photo of the article; the bot copies no pictures. The text of Wikipedia is under CC BY-SA 4.0: the full biography screen links the article and names the license. A lead of up to 600 characters fits the card as a whole, so the Full biography button shows only for a longer one.

The Top tracks button asks ListenBrainz for the most listened recordings of the MBID (`/1/popularity/top-recordings-for-artist/<mbid>`, with the token): the first 10 names, each name once (the same song often has several recordings). Against scrapers ListenBrainz may answer `200` with a "Verifying your browser" HTML page: it did so for every .NET request from Windows, whatever the headers, while the same request from the Linux image got the data (checked 2026-12-10, #100). The client throws on any answer that is not JSON, so the screen says "busy, try again". A `404` means no data; any other failure makes the screen say "busy, try again" instead of "no top tracks". Without `ListenBrainzToken` the client is not registered and the card has no Top tracks button.

Last.fm was used for all of this until its read API began to require a paid subscription on 2026-12-01 (#100).

## Errors

When neither MusicBrainz in both turns nor Wikipedia answers, `MusicSearcherClient` throws `MusicServiceUnavailableException` for the artist search and the artist by MBID, and the bot shows "busy, try again" instead of "nothing found". A `400` or `404` for an MBID means "no such artist" (an empty artist), and Wikipedia is not asked then.

SetlistNet does not check the status code, so `EnsureSuccessHandler` turns an error answer into an exception. `SetlistFmServiceClient` returns no data for a `404` (setlist.fm has nothing, logged at the Information level) and throws `MusicServiceUnavailableException` for anything else (a `Warning`), so the bot shows "busy, try again".
