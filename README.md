<h1 align="center">ConcertBuddy</h1>
<p align="center">
Your personal Telegram bot for discovering artists, setlists, and lyrics. Perfect for music enthusiasts and concert-goers! 🎵
</p>
<p align="center">
<img src="https://github.com/skuill/ConcertBuddy/blob/master/resources/BotImage.png" align="center" width="40%" height="40%">
</p>
<p align="center">
  <a href="https://github.com/skuill/ConcertBuddy/actions/workflows/cicd.yml"><img src="https://github.com/skuill/ConcertBuddy/actions/workflows/cicd.yml/badge.svg" alt="CI/CD"/></a>
  <a href="https://www.codefactor.io/repository/github/skuill/concertbuddy"><img src="https://www.codefactor.io/repository/github/skuill/concertbuddy/badge" alt="CodeFactor"/></a>
  <a href="https://codecov.io/gh/skuill/ConcertBuddy"><img src="https://codecov.io/gh/skuill/ConcertBuddy/graph/badge.svg" alt="Codecov"/></a>
  <a href="https://hub.docker.com/r/skuill/concertbuddyconsoleapp"><img src="https://img.shields.io/docker/v/skuill/concertbuddyconsoleapp" alt="Docker Image Tag"/></a>
</p>
 
## Table of contents
- [General info](#general-info)
- [Features](#features)
- [Feedback](#feedback)
- [Technologies](#technologies)
- [Built with](#built-with)
- [Documentation](#documentation)
- [Roadmap](#roadmap)
- [Release Notes](#release-notes)
- [Support](#support)

## General info
Are you planning to go to a concert?
This Telegram bot will be your companion, like a good buddy! 😎

With ConcertBuddy, you can:
- Check out setlists from recent concerts and see the upcoming ones.
- Listen to the songs and read their lyrics.
- Explore artist and band biographies and top tracks.
- Share a setlist with your friends.
- Send an artist into any chat: type `@concert_buddy_bot` and the name.
- Ask in a group: add the bot and send `/search` with a name; only you see the search, the artist you choose is posted for everyone.

Everything happens in one message that changes as you go, with a way back from every screen.

Just write the artist/band name to the **[ConcertBuddy](https://t.me/concert_buddy_bot)** bot and enjoy!

## Features

A few of the things you can do with ConcertBuddy:
* ✅ Search artist / band by name
  * `MusicBrainz`, `Wikidata` when MusicBrainz is busy
  * An exact name opens the artist at once; a name typed in the wrong keyboard layout is understood
* ✅ Read artist / band biography, with the photo
  * `Wikipedia`
* ✅ View setlists from recent concerts, as a table with covers, guests and encores
  * `Setlist.fm`
* ✅ See upcoming concerts added by fans
  * `Setlist.fm`
* ✅ Listen to tracks of a setlist or of the top tracks
  * Directly from: `Yandex`
* ✅ Top tracks of an artist
  * `ListenBrainz`
* ✅ Read the lyrics of the tracks, under the player
  * Different lyric providers: `LRCLIB`, `AZLyrics`, `Genius`, `SongLyrics`, `KPopLyrics`, `LyricsFreak`
* ✅ Share a setlist: send it to any chat or share a link that opens it in the bot
* ✅ Search from any chat: `@concert_buddy_bot Metallica` lists the artists, the chosen one is sent as its card with the Wikipedia photo
* ✅ Groups: `/search Metallica` from the group menu shows the artists only to you; the chosen one is posted for everyone, and anyone else who taps it gets a copy of their own
* ✅ Ask in a chat without the bot: `@concert_buddy_bot Metallica` sent as a message gets the artist card in that chat (guest mode)

## Feedback

For bug reports, suggestions, or feature requests, please use the [issue tracker](https://github.com/skuill/ConcertBuddy/issues/new).

For direct feedback, reach out on [Telegram](https://t.me/skuill).

Feature requests are always welcome.

## Technologies
Project is created with:
* `.NET: 10`
* `Microsoft Visual Studio Community 2022`
* `docker`

## Built with
* [Telegram.Bot](https://github.com/TelegramBots/telegram.bot) - the most popular .NET Client for 🤖 Telegram Bot API
* [LyricsScraperNET](https://github.com/skuill/LyricsScraperNET) - 🎼 a library for .NET that provides an API to search for lyrics of a song from the web
* [MusicBrainzAPI](https://github.com/avatar29A/MusicBrainz) - Implementation of the MuzicBrainz API v2 
* [Serilog](https://serilog.net/) - simple .NET logging with fully-structured events
* [Yandex.Music API](https://github.com/K1llMan/Yandex.Music.Api) - unofficial wrapper for the Yandex.Music API
* [SetlistNet](https://github.com/MolinRE/SetlistNet) - C# library to interact with setlist.fm API.

## Documentation

#### Hosting
The bot is hosted on a [DigitalOcean droplet](https://www.digitalocean.com/products/droplets) and runs in a Docker container from the [Docker Hub repository](https://hub.docker.com/repository/docker/skuill/concertbuddyconsoleapp).

#### Deployment
1. A release builds the image from the [Dockerfile](src/ConcertBuddy.ConsoleApp/Dockerfile), pushes it to Docker Hub and restarts the bot on the server ([cicd.yml](.github/workflows/cicd.yml)); [deploy_manual_droplet.yml](.github/workflows/deploy_manual_droplet.yml) does the restart by hand.
2. The server's compose file and settings (with the keys) are kept in a separate server configuration repository and deployed from there; nothing is edited on the server by hand.
3. Locally: create `appsettings.json` from [appsettings.template.json](src/ConcertBuddy.ConsoleApp/appsettings.template.json) (settings: [Configuration.cs](src/ConcertBuddy.ConsoleApp/Configuration.cs)) and run the image with it: `docker run --rm -it -v "$PWD/appsettings.json:/app/appsettings.json" skuill/concertbuddyconsoleapp:latest`.

#### Environments
| Name            | Link               |
| --------------- |:------------------:|
| Development     | **[TestConcertBuddy](https://t.me/test_concert_buddy_bot)** |
| Production      | **[ConcertBuddy](https://t.me/concert_buddy_bot)** |

#### Logging
Event logging is managed by Serilog, with logs written to console, debug, and file. Log rotation is configured. Logging settings can be found in `appsettings.json`. Example: [appsettings.template.json](src/ConcertBuddy.ConsoleApp/appsettings.template.json)

## Roadmap
See the full roadmap on the [Github project page](https://github.com/users/skuill/projects/1) or [Issue board](https://github.com/skuill/ConcertBuddy/issues)

## Release Notes
All new releases with descriptions are available on the [releases page](https://github.com/skuill/ConcertBuddy/releases). 

To view the changes for older releases up to version **1.1.0**, see the file [CHANGELOG_OLD.md](https://github.com/skuill/ConcertBuddy/blob/master/CHANGELOG_OLD.md).

## Support
If you want to support this project or my work in general, you can donate via the links below. 

This is always optional! Thank you! 😉

 * [!["Buy Me A Coffee"](https://www.buymeacoffee.com/assets/img/custom_images/orange_img.png)](https://www.buymeacoffee.com/skuill)
 * [!["PayPal Donate Button"](https://www.paypalobjects.com/en_US/i/btn/btn_donateCC_LG.gif)](https://paypal.me/VitalyKvashin)
 * Crypto. Send only on the networks listed, a coin sent on another network may be lost:

| Network | Coins | Address |
|---|---|---|
| Bitcoin | BTC | `bc1q02d7p4qhjhjn5mnu99wdfc2j06d364jt8qeq0c` |
| Ethereum, Base, Arbitrum, Polygon, BNB Chain | ETH, USDT, USDC | `0xa56541B7DF6263ab84c3e1B69bD37f2a6d848412` |
| Solana | SOL, USDT, USDC | `BZcuV721p9XPsdreiKY9rsmxZDVf8qHNRk3EoPp25nrS` |
| Tron | USDT (TRC-20) | `TGyoTufYzVPU6igcQmFGwH1SFrNes9q3UP` |
