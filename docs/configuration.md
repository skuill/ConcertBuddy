# Configuration

The bot runs on the .NET Generic Host. Settings come, later ones win, from:

1. `appsettings.json`
2. `appsettings.<Environment>.json`, the environment name is taken from the variable `ASPNETCORE_ENVIRONMENT`
3. user secrets (only in the `Development` environment)
4. environment variables, with `__` instead of `:`, for example `Configuration__TelegramToken`
5. command line arguments, for example `--Configuration:TelegramToken=...`

Template with all settings: `src/ConcertBuddy.ConsoleApp/appsettings.template.json`.

## Section `Configuration`

| Setting | Required | Without it |
|---|---|---|
| `TelegramToken` | yes | the bot does not start and logs `Configuration:TelegramToken is required.` |
| `SetlistFmApiKey` | no | setlists are not found |
| `ListenBrainzToken` | no | no Top tracks button; the token of a free ListenBrainz account (sign in with MusicBrainz), on https://listenbrainz.org/settings/ |
| `YandexToken` | no | tracks are sent without audio |
| `UserKeySecret` | no | the log has no user key, so users cannot be counted ([logging](logging.md)) |

## Stopping

The bot stops cleanly on `SIGTERM` or Ctrl+C. It does not read the console, so a container needs neither `tty` nor `stdin_open`.
