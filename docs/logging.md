# Logging

The bot logs with Serilog, settings are in the `Serilog` section of `appsettings.json`. It writes to the console only: in a container Docker keeps the log (`docker logs CONCERT_BUDDY`) and rotates it by the `logging` options of the compose file. A local `appsettings.Development.json` may add the `File` sink.

## What the bot logs

At the start, after the line with the version, one line tells which music services are on and which setting an optional one misses:

```
Music services: MusicBrainz on, Wikipedia on, Setlist.fm on, ListenBrainz off (no ListenBrainzToken), Yandex Music on
```

At the `Information` level every update gets one line:

```
Handled update: Message /search in Private chat from user 3f9a1c0b7d2e4a51: Found in 812 ms
```

It holds the update type, the command (`/start`, `/help`, `/about`, `/search`, `unknown` for any other command, the screen of a button), the chat type, a pseudonymous user key, the result (`Found`, `NotFound`, `Error`, `Unavailable` when a music service did not answer, `Outdated` for a button the bot does not know, `Superseded` when a newer tap on the same message ended first and this screen was dropped, `Refused` for a tap on someone else's screen in a group that Telegram did not let the bot copy, or a ❌ on it) and the duration.

Inline mode (#14): `InlineQuery /search` is the search by name typed after `@bot` (`NotFound` also for fewer than 2 letters), `InlineQuery /share` the Send to a chat of a setlist. `ChosenInlineResult /artist` is a sent artist card being filled in (`NotFound` when there was nothing to add, `Unavailable` when the artist did not load and the light card stayed), `ChosenInlineResult none` another sent result, such as a setlist. A chosen result has no chat: `in no chat`. `Message /artist` is the Open in ConcertBuddy link of an artist card.

Guest mode (#14): `GuestMessage /search` is a mention of the bot in a chat it is not in, with the type of that chat. `NotFound` also for a mention without a name (the user got the hint), `Error` when the search failed (the one answer is "Something goes wrong", unless the card was sent already). One Warning without user data: "Telegram refused the edit of a guest answer, the light card stays". `GuestMessage none` is a guest message without a `guest_query_id`, nothing to answer.

Groups (#14): the chat type is `Group` or `Supergroup`. `Message none` is a reply to a bot message that everyone sees (talk under a card, not a search). Two Warnings without user data: "Telegram refused the ephemeral answer to a command, posting it to the group" (for example the 15 s after the command passed) and "Telegram refused the copy of a screen for the user who tapped it" (the user got "ask your own").

- What the user typed is not in this line. Search texts, artist names and song names are written at the `Debug` level only.
- The Telegram user id is never logged. The user key is the start of HMAC-SHA256 of the id with the secret `Configuration:UserKeySecret`: the same user always gets the same key, and without the secret the key cannot be traced back to the id. Without the secret the line shows `-`.
- Changing the secret gives every user a new key, so counting starts anew.

## Counting users

Unique users of the last day and of the last 30 days, on the server:

```
docker logs CONCERT_BUDDY --since 24h 2>&1 | grep -o 'from user [0-9a-f]*' | sort -u | wc -l
docker logs CONCERT_BUDDY --since 720h 2>&1 | grep -o 'from user [0-9a-f]*' | sort -u | wc -l
```

The count covers what Docker still keeps (the compose file keeps up to 20 files of 10 MB).

## Levels

| Source | Level |
|---|---|
| Default | `Information` |
| `Microsoft`, `System` | `Warning` |
| `Microsoft.Hosting.Lifetime` | `Information` |
| `LyricsScraperNET` | `Error` |
| `Polly` | `Warning`, set in the code: one line per retry |

## When MusicBrainz is busy

Every busy answer of MusicBrainz (`429`, `5xx`) gets a `Warning` line per attempt, next to the retry line of Polly, with the headers that say why and the time since the previous MusicBrainz request (`-` for the first one after the start):

```
MusicBrainz answered 503 to /ws/2/artist: zone search, who search-shed, Retry-After 1, seconds since the previous request 312.4
```

Only the path is logged: the query string holds what the user typed. To see how often MusicBrainz is busy and whether it is the first request after a pause:

```
docker logs CONCERT_BUDDY --since 24h 2>&1 | grep 'MusicBrainz answered'
```

When the search then comes from Wikidata or the card from Wikipedia, an `Information` line says so ("MusicBrainz is busy: 3 artists of the search from Wikidata", "... the artist [<mbid>] from Wikipedia"); when they do not answer either, a `Warning`. A busy Wikidata search answers `200` with the error `cirrussearch-too-busy-error`; the bot treats it as a `503`, so Polly logs its retry the same way.

When ListenBrainz does not answer the top tracks, a `Warning` says so ("ListenBrainz did not answer the top tracks of [<mbid>]") and the user gets "busy, try again", not "no top tracks".

## When Telegram is not available

The first failed attempt gets one line, `Warning` for a temporary problem and `Error` for any other. The next attempts are at the `Debug` level. When polling works again, one `Information` line says so. Between the attempts the bot waits `retry_after` if Telegram sent it, otherwise 1, 2, 4 and up to 60 seconds. An invalid token (`401`) stops the bot.

A request of a command that gets "Too Many Requests" (`429`, a flood in a group, fast taps) is sent again by the Telegram client after `retry_after` seconds, when that is at most 60 s, up to 3 sends in all (`ServiceCollectionExtensions.TelegramRetryThresholdSeconds`, `TelegramRetryCount`). Those retries are not logged; a longer wait or the third `429` fails the command (`Error`, the user gets "Something goes wrong").
