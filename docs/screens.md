# Screens and buttons

How the bot shows its answers. Code: `src/ConcertBuddy.ConsoleApp/TelegramBot/Screens/` and `TelegramBot/Callback/`.

## One message per flow

A flow keeps one message and replaces what it shows: a `Screen` is the HTML text, the buttons and an optional link preview above the text. A rich screen (`IsRich`) is a rich message: headings, paragraphs, tables, buttons inside the text, a footer, but no link preview. `ScreenSender` sends a screen as a new message or edits an existing one, also from plain to rich and back; "message is not modified" (the same screen again) is not an error.

| Screen | Opens from | What happens to the message |
|---|---|---|
| Start | `/start`, Menu | a new message on `/start`, edited from Menu: greeting, example artists, Help, About |
| Help | `/help`, an unknown command, Start, About | what the bot can do, Menu, About |
| About | `/about`, Start, Help | version, data sources, code, support links, Menu, Help |
| Searching | a text message, `/search <name>`, an example, Try again | a text message sends it, a button edits it |
| Artist list | the search, ⬅️ ➡️, Results (or Not this artist?) of the card | edited in place, page turns without "Searching…"; when no artist is close to the text, the list of another spelling with "Did you mean …?" or of close names (see The artist search) |
| Nothing found | the search | tips and example artists, when no other spelling finds anything either |
| Service unavailable | the search, the artist card, the top tracks | "busy, try again", Try again repeats the same button; when MusicBrainz does not answer, the list comes from Wikidata and the card from Wikipedia, with the Wikidata description and a note in italics (`docs/external-services.md`) |
| Artist card | the list, a new search where one artist is clearly the one (see The artist search), Artist of the next screens | edited in place, the Wikipedia article as the preview (its photo), the start of the article (up to 600 characters), Setlists, Upcoming, Full biography (only for a longer article start), Top tracks (only with a ListenBrainz token), Results back to the list ("Not this artist?" when the search opened it at once) |
| Full biography | the card | rich, the paragraphs of the article start, the Wikipedia link and its license (CC BY-SA 4.0), Artist |
| Setlists | the card, Setlists of a setlist | ten per screen (setlist.fm gives twenty per request), 🔜 upcoming, 📭 no songs yet, disabled arrows and the page counter, Artist |
| Upcoming | the card, Upcoming of a setlist | the next ten concerts, soonest first, from the first setlist.fm page (its newest twenty; an artist with more concerts ahead may miss the soonest, All on setlist.fm shows them, #50 brings a real source), a note that fans add them and no tickets are sold, Artist |
| Setlist | the setlists, the upcoming concerts, a share link | rich: a table of songs with notes, sets and encores, a summary, the info of the fans and the setlist.fm link (its terms ask for it); Copy setlist, Send to a chat, Share link, Setlists (or Upcoming) |
| Shared setlist card | Send to a chat, in any chat | sent by the user through inline mode: the same table with the song names as text, Open in ConcertBuddy |
| Shared artist card | `@bot <name>` in any chat | sent by the user through inline mode: the flag, the name and what the artist is at once; the start of the Wikipedia article and its preview added right after it was sent; Open in ConcertBuddy |
| Top tracks | the card | edited in place, the ListenBrainz top 10 as buttons, Artist; "busy, try again" when ListenBrainz fails, "no top tracks yet" only when it has none |
| Track | a song of a setlist or of the top tracks | a **new** rich message, so the setlist stays: the audio player, Lyrics, Copy name, ❌ |
| Track lyrics | Lyrics, Hide lyrics of the track | the same message: the lyrics under the player, or without them |

A track message holds the audio itself: the bot downloads it and uploads it as "Artist - Song.mp3" (a link given to Telegram would keep the file name of the service). Lyrics and Hide lyrics rebuild the message with the file id and the performer of the audio block that comes with the button press, so they work after a restart without any memory. Without audio the message says "No audio" and still has the lyrics. When MusicBrainz is busy, Play sends a busy message with Try again, and the busy message is deleted when the track is sent.

Limits found on the dev bot: the text of a copy button is at most 256 UTF-8 bytes, not characters (`BUTTON_DATA_INVALID` otherwise), so the setlist copy keeps whole lines and ends with "…".

## Button data

Telegram allows 64 bytes of callback data. `CallbackCodec` writes `action|arg|arg`:

- A payload of up to 64 bytes (UTF-8) goes into the button itself, so the button still works after a restart or a release. An MBID is 36 bytes and fits.
- A longer payload (a long search text) stays in memory for a day and the button holds `~` and a number. After a restart such a button is outdated.
- Only the last argument may contain `|`; put free text last.

| Action | Arguments | Command |
|---|---|---|
| `s` | offset, text | `SearchCallbackCommand`, a page of the search |
| `n` | offset, text | `SearchCallbackCommand`, a new search with "Searching…" first |
| `a` | MBID, offset, text of the search (empty without a search) | `ArtistCommand`, the card; also the way back to it |
| `c` | MBID, offset, text of the search | `ArtistCommand`, an artist chosen from the list: like `a`, but from the private list in a group the card is posted for everyone (see Groups) |
| `b` | MBID | `BiographyCommand` |
| `l` | MBID, screen from 1 | `SetlistsCommand` |
| `t` | setlist id, MBID, screen of the setlists to go back to (0: back to the upcoming concerts) | `SetlistCommand` |
| `u` | MBID | `UpcomingCommand` |
| `k` | setlist id | `SharedSetlistCallbackCommand`, Try again of a share link |
| `o` | MBID | `TopTracksCommand` |
| `p` | MBID, song | `PlayCommand`, a new track message |
| `q` | MBID, song | `PlayCommand` from the busy message, which it deletes |
| `y`, `h` | MBID, song | `LyricsCommand`, show or hide the lyrics |
| `m`, `w`, `i` | none | `InfoCallbackCommand`: Start (menu), Help, About |

Data that starts with `/` belongs to the old commands; only `/delete` is left (the ❌ button). A button the bot does not know (any other old command, a stored id that is gone, wrong arguments) answers "This button is outdated" as an alert.

## Sharing a setlist

- **Send to a chat** is a `switch_inline_query` button with `s_<setlist id>`: Telegram asks for a chat and types `@bot s_<id>` there, the bot answers the inline query (`ShareCommand`) with one article, the setlist card. The song names are text: a callback button in someone else's chat would come back without a message the bot can edit. The card has Open in ConcertBuddy, a link to the bot. Any other inline query is a search by name (below).
- **Share link** opens Telegram's share dialog with `https://t.me/<bot>?start=s_<setlist id>` and a caption. The bot username comes from `getMe` on start (`BotIdentity`): the test and the production bot differ.
- **Opening a link** sends `/start s_<setlist id>`: the bot answers "Opening the shared setlist…" and edits it into the setlist with all its buttons (`SharedSetlistCommand`); Setlists leads to the first screen of the artist's setlists.
- Inline mode must be on in BotFather (`/setinline`) for each bot, otherwise Telegram does not send the inline queries. The bot asks for inline queries and chosen inline results in every `getUpdates` (`allowed_updates`), because Telegram keeps the list of the last request that set one.

## Inline search by name (#14)

`@bot metallica` in any chat lists the artists; the user sends one of them into that chat as a card. Telegram may send a query while the user types, and the bot shares MusicBrainz (1 request per second) and Wikimedia (3 per second) with every user, so the card comes in two steps:

- **The query** (`InlineSearchCommand`): at least 2 letters or digits (U2), otherwise no results and no search. One artist search with the usual turns (MusicBrainz, then Wikidata), in the order of the bot search with the listeners from its cache only and without other spellings (it runs on every typed letter), up to 5 articles with the id `a_<mbid>`: the title is the flag and the name, the description what the artist is. The message of each one is the light card from the search alone (flag, name, description, no preview) with Open in ConcertBuddy. Telegram may give the same answer to the same query from anyone for 300 s; when the services are busy, no results and no cache.
- **The sent card** (`InlineCardCommand`): Telegram reports the sent result (`chosen_inline_result`) only when inline feedback is on in BotFather (`/setinlinefeedback`). The bot loads the artist (cached for a day) and edits the message through `inline_message_id`: the start of the Wikipedia article (up to 600 characters, as on the card) and the article as the preview with the photo. Telegram gives `inline_message_id` only for a message with an inline keyboard, so the Open button is needed for this too. The message is edited only to add something; when the artist does not load, the light card stays, still a correct message. Sent setlists are reported too and ignored.
- **Open in ConcertBuddy** is `https://t.me/<bot>?start=a_<mbid>`: the bot answers "Opening the artist…" and edits it into the artist card without the way back to a search (`SharedArtistCommand`). `a_` followed by anything but an MBID in its usual form (with dashes) opens the start menu.
- The help shows `@<bot username> Metallica` once the bot knows its username.

## Groups (#14)

In a group everyone sees one message and may press its buttons, and the bot gets only commands and replies to its messages (privacy mode). So the search is private and the result is for everyone. Code: `ScreenSender` (`ReplyAsync`, `PostAsync`, `MessageOfTapAsync`), `ScreenOwners`, `ScreenMessage`.

- **The group menu** has the same commands as private chats, set as ephemeral (`BotCommand.IsEphemeral`): the command and the bot's answer are seen only by the sender ("Only visible to you"). The app picks up the menu with a delay; once it knows it, a command typed by hand is ephemeral too. A command that comes as a normal message (typed before that) gets its answer for everyone, owned by the sender.
- **The ephemeral answer** replies to the command's `ephemeral_message_id`. A bot that is not an admin may send it only within 15 s of the command, so the first screen ("Searching…", the hint) goes out at once and the result is put into it with `editEphemeralMessageText` (5.6 s later worked on the dev bot). When Telegram refuses it, the answer goes to everyone (a Warning in the log).
- **`/search` from the menu** is sent at once, without a name. The private hint asks to reply to it: a reply to the bot's ephemeral message is ephemeral too, and the bot gets it. Any other plain text in a group is a reply to a message for everyone (talk under a card) and is ignored. Start, Help and the hint say `/search` in a group instead of "send a name".
- **The artist list** is private, its pages turn in place. In a group the card never opens at once on an exact name: the user chooses.
- **The chosen artist** (button `c`) is posted for everyone as the card without the way back to the search, with "Asked by <first name>", and the private list is deleted. When the artist does not load, the busy screen stays in the private list and its Try again chooses again; nothing is posted.
- **The owner:** `ScreenOwners` keeps who asked for a message posted to a group, in memory for a day after the last tap. The owner's taps change the message for everyone, and each of its screens keeps "Asked by". A track played in a group is posted the same way, owned by the one who tapped.
- **Someone else's tap** on an owned message, or on any message for everyone after a restart: the bot sends that user an ephemeral copy in place of the message (`callback_query_id` with `replace_callback_query_message`, Bot API 10.4), and their screens go into the copy. When Telegram refuses the copy, they get the alert "Someone else asked for this. Ask your own" (`Refused`). ❌ on someone else's screen answers "Only the one who asked can remove this."; ❌ on a private message deletes it for its receiver.
- Ephemeral messages may disappear after some time or an app restart, and Telegram does not promise the delivery of them and of their edits.

What Telegram does, as seen on the dev bot, and the API facts: the comments of #14 of 2026-12-11.

## Commands and the bot profile

A message that starts with `/` is a command: `/start`, `/help`, `/about`, `/search <name>` (also as `/search@bot` in groups); `/search` without a name gets a hint, any other command the help. Any other text is an artist search.

On every start `BotProfile` sets the command menu (for private chats, and the same commands as ephemeral ones for all groups, see Groups) and the descriptions ("What can this bot do?" and the short one of the profile) from code, so they always match what the bot can do. What is set in BotFather by hand is overwritten; BotFather keeps the name, the photo and inline mode. If Telegram rejects them, one Warning is logged and the bot works on.

## The latest tap wins

Updates are handled in parallel, and a tap that waits for MusicBrainz retries can end seconds after a newer tap on the same message. So a screen command takes the next version of its message (`ScreenVersions`, by `ScreenMessage`: chat and message id, or for an ephemeral message its own id and receiver) before it does anything, and edits the message only while that version is still the latest: an older tap that ends later drops its screen, and the message keeps the newer one (#92). A message is kept in `ScreenVersions` only while a tap on it is in progress. New messages (a search, a track) and other messages are not affected.

The older tap still does its work (the music services have no cancellation here); only its screen is dropped.

## The artist search

`ArtistSearch` (MusicSearcher, #49, #94) does the search of the list and the inline search:

- **The query:** the words of the text with the search syntax of MusicBrainz escaped (`SearchQuery.Plain`), not a phrase in quotes: "Metallica One", "sistem of a down" and "Metallica Stockholm" find the band. MusicBrainz looks in the names, aliases and sort names.
- **One request, ranked:** the first 25 artists (five pages), ordered by `ArtistRanking`: first the artists whose name or alias is the text or one or two typos away ("Metalica" for Metallica), then those the text starts or ends with ("Metallica" in "Metallica One"), then the rest in the order of MusicBrainz. Within the first two groups the listeners of ListenBrainz decide (`POST /1/popularity/artist`), and exactly the typed name counts ten times its listeners: "Nirvana" puts the American band before the British one, "Bush" the band before Kate Bush. Names are compared as letters and digits in lower case without marks ("Björk" and "Bjork", `Diacritics`). The pages of the list are cut from these 25; later pages come from MusicBrainz in its order. Without ListenBrainz (no token, no answer within 2 s) the names still come first.
- **Confident match** (a new search, not in a group, where the user always chooses): the card opens at once in the search message when one close artist is the only one, or has ten times the weighted listeners of the next ("Nirvana", "Metalica" for Metallica). Without listeners: only the one artist with exactly the typed name and no other close one ("metallica", "METALLICA!"). Its last button is "🔄 Not this artist?", which shows the list. Namesakes listened to alike keep the list.
- **Other spellings:** when no artist of the 25 is close to the text, the search tries in turn and takes the first that finds a close artist: the other keyboard layout (`KeyboardLayout`: "ьуефддшсф" is "metallica", "rbyj" is "кино"), the spelling suggestion of Wikipedia ("metalika" is "metallica"), the names with one typo per word (`SearchQuery.Similar`: "Земфирра" finds Земфира). The list then says "🤔 No artist named X. Did you mean Y?" and its buttons go on with Y, or "🤔 No artist named X. Close names:" on one page. No card opens at once, because the user did not type that name. When no turn helps, the list shows what the text found, or the usual "Nothing found".
- A page turn and the way back from a card (Results, Not this artist?) run the same search without the card at once; all answers are cached for a day, so it costs no new requests. The inline search runs on every typed letter: it asks no other spellings and takes the listeners only from the cache.
- Known limits: an obscure artist with exactly the typed name keeps the typo from being fixed ("Nirvanna" is a tribute band); a song title finds no artist yet (#49).

## Loading

A screen command that is not ready within a second (`ScreenEdit.LoadingDelay`) puts "⏳ Loading…" without buttons into the message, then the screen. A fast screen (the cache, a page turn) does not blink, and without buttons a waiting user does not tap again. The lyrics of a track are the exception: the message keeps its player and the toast says that the lyrics are being looked for.

## Answering buttons

Every button press is answered, otherwise the button keeps spinning. Screen commands answer at once, before the music services are asked, and set `AnsweredCallback`; slow ones (a track, the lyrics) answer with a toast ("⏳ Loading One…") and the track also sends the "sending a file" chat action; for the other commands `BotHandlers` answers after the command, also when it failed.

## Results

A screen command reports `Found`, `NotFound`, `Unavailable`, `Outdated`, `Superseded` (a newer tap on the message took over, see above) or `Refused` (someone else's screen in a group, see Groups) for the log line of the update (`docs/logging.md`). A music service that did not answer is `Unavailable`, never "nothing found".
