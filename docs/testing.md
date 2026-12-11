# Testing

xunit.v3 on Microsoft Testing Platform (`global.json`), FakeItEasy for fakes, Shouldly for asserts.

| Project | What | Network and keys | In CI |
|---|---|---|---|
| `src/ConcertBuddy.ConsoleApp.Tests` | Telegram helpers, screens, the host and user scenarios with a fake Telegram | none | yes |
| `src/MusicSearcher.Tests` | clients and converters, with fakes | none | yes |
| `src/MusicSearcher.ContractTests` | real MusicBrainz, Wikidata, Wikipedia and ListenBrainz | network, a ListenBrainz token | no |

## Unit tests

From the repository root, with coverage as in CI:

```
dotnet test src/ConcertBuddy.ConsoleApp.Tests -- --coverage --coverage-output-format cobertura
dotnet test src/MusicSearcher.Tests -- --coverage --coverage-output-format cobertura
```

## Contract tests

They call the real services, so run them by hand when a client library changes:

```
dotnet test src/MusicSearcher.ContractTests
```

The MusicBrainz, Wikidata and Wikipedia tests need no keys. The ListenBrainz test is skipped without a token.

`ArtistSearchContractTest` is the test set of the artist search (#49) against the real services: texts with typos, extra words, the other layout and a Cyrillic typo, each with the artist that must come first and the turn that found it. Run it after a change of `ArtistRanking` or `SearchQuery`. The ranking itself is checked without network in `ArtistRankingTest`, on the artists and listeners of the live check. Set it as a user secret:

```
dotnet user-secrets set ListenBrainzToken "<token>" --project src/MusicSearcher.ContractTests
```

or as the environment variable `CONCERTBUDDY_ListenBrainzToken`.

On Windows the ListenBrainz tests are skipped with a note even with the token: ListenBrainz shows .NET on Windows a browser check page instead of the API. The bot in its Linux image gets the data, so check the top tracks and the order of namesakes ("Nirvana", "Bush") on the dev bot in Docker. The dev settings may have no token: pass it to the container as `-e Configuration__ListenBrainzToken` from an environment variable, so it is not on the command line.

MusicBrainz allows about 1 request per second and may answer `503` when it is busy, so a single failed test can be a temporary problem of the service.

## Scenario tests

`src/ConcertBuddy.ConsoleApp.Tests/Scenarios/` runs the real host (`Host/BotHostTestBase.cs`) against `Host/FakeTelegram.cs`, which gives updates to the poller and records every Bot API request with its JSON body, and fake music services registered over the real ones. A test sends a message or presses a button (`CreateTextUpdate`, `CreateCallbackUpdate`, `FakeTelegram.AddUpdate` for the next step) and checks the requests: what was sent, which message was edited, that every button press was answered.

Screens are checked whole with `TelegramBot/Screens/ScreenDump.cs`: the text, every button with its data and style, the preview.

## The container

The bot runs in `mcr.microsoft.com/dotnet/runtime:10.0-alpine`, where .NET has no named cultures (invariant globalization). `InvariantGlobalization` is on for all projects in `src/Directory.Build.props`, so the tests and local runs behave the same; 1.6.0 broke on the droplet because a date was formatted with `en-US` (#89).

CI builds the image on every pull request and starts it once without settings: it must stop with "Configuration:TelegramToken is required.".

Before a change goes to review, run the image on the dev bot like the server does, from `src`:

```
docker build -t concertbuddy-check -f ConcertBuddy.ConsoleApp/Dockerfile .
docker run -d --name concertbuddy-check -e ASPNETCORE_ENVIRONMENT=Development -v "<full path>/appsettings.json:/app/appsettings.json:ro" -v "<full path>/appsettings.Development.json:/app/appsettings.Development.json:ro" concertbuddy-check
docker logs -f concertbuddy-check
```

Stop any other run of the dev bot first (one token, one poller), and remove the container and the image afterwards.

Inline mode is checked in any chat with `@<dev bot username> metallica`. It needs inline mode on for the dev bot in BotFather (the start line "Telegram modes" says whether Telegram has it), and inline feedback (`/setinlinefeedback`) for the sent card to get the Wikipedia lead and photo; without feedback the card stays light.

Groups (#14) are checked in a test group where the dev bot is a member but not an admin: `/search` from the group menu (the app may need a while, or the chat reopened, to show the new menu), a reply to the private hint with a name, an artist from the private list (the card is posted for everyone with "Asked by"), then a tap on that card. Someone else's tap needs a second account; without one, restart the container: the bot forgets who asked, so every tap on an older card gets a private copy.

## Rules for new tests

- Assert whole objects and verify the calls to external clients.
- Mutation check for every fix or new behavior: break it, run the tests, at least one must fail, restore.
- A test `TokenBucketRateLimiter` without auto replenishment takes a one-tick `ReplenishmentPeriod`: `TryReplenish` adds tokens for the time passed since the last refill, so with a longer period a fast run gets part of a token and the queued request waits forever.
