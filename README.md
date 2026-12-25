# [BL] Sanctum Bridge

Sends your RimWorld pawns to Sanctum as character cards, with a lorebook of what happened to them, so you can chat and roleplay with the people from your save. This repository holds both halves: a mod for RimWorld 1.7, and a plugin for Sanctum. Sanctum itself doesn't include either.

Open a pawn's **Bio** tab and click the card button at the top right, next to Banish. Sanctum gets a portrait of the pawn as the game draws it, on a clear background, and these fields:

| What | Field |
| --- | --- |
| Name, nickname, first and last name, age, sex, pronouns, race, appearance | Sanctum's own fields |
| Birthday, chronological age (when it isn't the same as the age) | `born`, `chronological_age` |
| Title given by you, what they are in another faction, prisoner or slave | `colony_title`, `kind`, `status` |
| Faction, other factions, royal titles, quests | `faction`, `other_factions`, `royal_titles`, `quests` |
| Ideoligion | `ideoligion`, `ideoligion_role`, `ideoligion_certainty` |
| Backstories, traits | `childhood`, `adulthood`, `traits` |
| Skills, passions, work they can't do | `medicine_skill` and so on, `passions`, `incapable_of` |
| Abilities, favorite color, unwavering loyalty | `abilities`, `favorite_color`, `unwaveringly_loyal` |
| Xenotype (nothing for baseliners), genes (without those that only set a color or build, which the appearance has) | `xenotype`, `genes` |
| `RimWorld`, the xenotype (`Human` for baseliners) and the gender | Tags |
| The Records tab of the info card | `records_time`, `records_misc` |
| With [RCP] Lovin': the lines of a pawn's Lovin' tab. Only for people who are 18 or older, both biologically and chronologically | `lovin_lovers` and so on |

Use any of them in Sanctum with a macro, such as `{{char::medicine_skill}}`.

Every field follows the same rules:

- Each fact is in one field only. **Description** and **personality** stay empty, for you to write or to draft in Sanctum.
- A field is text, or a number when it is only a number, such as a skill level.
- Several names are on one line, with commas: `Violent, Hauling`.
- Things that each have something to say get a line each, with a colon after the name: `Kind: Vera is an exceptionally kind person.`
- Everything starts with a capital letter: `Medicine: Burning passion`.
- Records and Lovin' lines with a zero are left out.

### What the model sees

By itself, a chat in Sanctum only gives the model the description, personality and scenario. So the card brings a context template of its own, which lists its fields for the model once. A field that you use in one of those three texts isn't listed again, and a field that you add is listed too. In chats, Records and Lovin' fields are left out until you put their macros in one of the texts.

You find the template in the card's editor, under **System overrides**, with a preview of the result. Change it as you like, or clear it to send only what you write.

- In a group chat, the template of whoever speaks also lists the other pawns, and your persona if it is a copy of a pawn.
- When a character that isn't a pawn speaks, Sanctum uses that one's template, so the model only gets the texts you wrote for the pawns. The same goes for all chats when Sanctum is set to ignore the templates of cards. Put what matters in the description then, with macros such as `{{char::traits}}`.
- In a field that the template lists, only `{{char}}` and `{{user}}` work. Other macros work in the three texts.
- A field titled `mood` isn't listed, because Sanctum's Emotions plugin makes one in chats. Use `{{char::mood}}` for it.
- Drafting in Sanctum has its own list of what to send, with every field on it. Untick the Records and Lovin' fields there if the draft shouldn't have them.

### The log

What the **Log** tab says about a pawn becomes a lorebook in Sanctum, linked to the pawn's card. Each interaction is an entry, and so is each battle, with the pawn's part in it.

- The order of an entry is the tick it happened on, and Sanctum sorts the entries of all books in a chat together. When the character and your persona are from the same save, their logs become one story, from the oldest event to the newest. An interaction between them is told once, and a battle from each side.
- The last events are always in the chat: up to 12, or fewer when they are long. Small talk, animals and hunts don't count for that. Older events come up when one of the last 4 messages has the name of someone else who was part of them. Of the small talk, only the last 10 can. The entries before that are switched off, or there would be room for nothing else.
- Those older events use up to 10% of the context, and the newest go first. That is the book's own budget, so you can change it in Sanctum.
- The first entry says what day it is in the game.

The game itself only remembers the last 150 interactions of the whole colony, and about 20 battles. The mod remembers up to 1000 events for each colonist, slave and prisoner, and 200 more of small talk and the like, in your save. When that is full, the oldest go, but what you sent before is still in Sanctum, up to 1500 events for each pawn. It starts when you first load a save with the mod, with what the game still knows by then.

Entries that you edit or delete in Sanctum stay that way. When you go back to an earlier save, the next update takes out what now never happened, except for entries you edited. When an event is in the logs of two people who talk to each other, the entry you edited is the one that is told, from the next update on. If you delete the whole lorebook, it isn't made again until you choose **Start a new log** on the plugin's page, which has that button after the next update.

All of this goes along for people of any age, also what mods add to the log. The one exception is romance and sex: romance attempts, proposals and breakups, everything from [RCP] Lovin', and what is about it going by its words, such as a hookup from another mod or an insult about someone's lovers. For the game's other languages, the mod knows the words that the game itself uses for these.

- It only goes along when everyone in it was 18 or older at the time, and still is, both biologically and chronologically. The rest of a child's log is complete, but for one thing: when a mod gives people private parts, a fight doesn't say that a child was hit there.
- When someone in it is under 18 in the game or on one of their cards, the next update takes it out of the lorebook, edited or not. That includes a card made with **Duplicate**, for as long as it uses the same lorebook. An age that isn't written as a number counts as under 18 here.
- What is about sex is never in every chat. It only comes up in a chat of two whose cards both say 18 or older. So it stays out of group chats, and of chats where your persona has no age. Around the text of such an entry is the condition that sees to this.

Don't want any of this? Turn off **Send what happens to people too** in the mod's settings. Then the mod remembers and sends nothing new.

### Updating a card

Send the same pawn again to update its card, portrait and log. Anything you changed or deleted in Sanctum stays that way, and the game tells you what it left alone. When a pawn no longer has something, such as a title, that field comes off the card. If you gave the field another title, or a macro on the card uses it, it stays and is empty.

**Tags.** The tags you add stay. When a pawn's xenotype or gender changes, only that tag does. A tag from the game that you delete or rewrite doesn't come back.

**Personas.** A persona that you make from a pawn's card with **Copy to persona** is updated along with it, and keeps being updated when you delete the character. It works the other way around too, with **Copy to character**. A card made with **Duplicate** is yours alone, and the game leaves it as it is. Only when nothing else is left of a pawn, the game asks if you want to go on with that one. Before the first update, only the name tells the two apart. So when you make both a persona and a duplicate right after sending someone, leave the persona its name until you have updated it once.

**Exported cards.** Sanctum puts the log in the file when you export a card. If you delete the card and import that file later on, the next update links it to the log in Sanctum's library again. Entries that you edited in the card stay, and what you deleted or switched off in there is gone or off in the library too. The game knows such a card by its name and the log in it.

**Pictures.** The card gets a new portrait on every update. If you gave the card a picture of your own, that one stays, and the portrait goes in an image set named **RimWorld** on the card. You can switch to it in a chat with Sanctum's Alternate images plugin. If you take that set off the card, it doesn't come back.

Cards from earlier versions change to this format when you update them. The old description, personality and doubled fields go, unless you edited them or your own texts use them. If such a card has a context template of your own, its old description and personality stay, because only they tell the model about the pawn. Clear that template and update again to change to the new one.

The Lovin' fields come off the card, edited or not, when someone is under 18 in the game or on the card, or when you wrote an age that isn't a number.

## Setup

1. In Sanctum, open **Plugins**, paste `https://github.com/boomersama/sanctum-rimworld-bridge`, choose **Install from git** and turn on **RimWorld Bridge**.
2. Get the mod: choose **Code > Download ZIP** on this page and put the `sanctum-rimworld-bridge-main` folder from it in RimWorld's `Mods` folder, or clone this repository there. `About` has to be directly inside that folder. To update the mod, replace the folder, or use `git pull`. The plugin has its own **Update** button in Sanctum.
3. In RimWorld, turn on **[BL] Sanctum Bridge** and [Harmony](https://steamcommunity.com/workshop/filedetails/?id=2009463077). If Sanctum doesn't use its usual port (3033), change it in **Options > Mod settings > [BL] Sanctum Bridge**. **Test connection** there tells you if everything is in place.

Sanctum and RimWorld have to run on the same computer.

The plugin has its own page in Sanctum's menu, **RimWorld**. It lists who you sent, with the latest from their log. **Unlink** someone there to get a new card and a new log the next time you send them.

Coming from version 0.4 or older? Update the plugin first. It asks for a permission it didn't have before, a place in the menu, and stays off until you allow that.

If **Characters** is already open in Sanctum, reload it to see new and updated cards. Also reload a card that's open in the editor before you save it. Otherwise the editor puts the old values back, until the next update from the game.

## Privacy and security

- The mod only talks to `127.0.0.1`, uses no proxy and follows no redirects. It sends something only when you click the button, and to test the connection when you press **Test connection**.
- The mod uses the same local address as Sanctum's own pages, which Sanctum opens to programs on your computer. There is no extra way in, and nothing changes for other devices and websites.
- Turn the plugin off, and the mod sends nothing.
- The plugin's only permission is a place in Sanctum's menu. It keeps a list of who was sent (name, colony, time, cards, lorebook and the titles of their last 5 log entries) and hashes of what was sent for each part of their card, to tell your edits from the game's.
- The card itself has the number of its last update, the id of its lorebook, and a random id that it shares with a persona made from it. An entry in a lorebook that is for adults only has a hash for each person in it. A card that you export brings its lorebook along, as Sanctum does with every linked lorebook. Take the lorebook off the card first if the log is not for others.
- Text from the game can't run as a macro or a template in Sanctum: curly braces are left out. The card's context template, and the condition around what is about sex, are always the same and have nothing from the game in them.
- A pawn, and each event in a log, is recognized by a hash. World seeds and save names are not sent. The colony's name and the in-game date are.

## Performance

Every 250 ticks (about 4 seconds at normal speed) the mod looks for new lines in the game's log, and turns only those into text. It changes nothing about the log or anything else in the game. The logs are packed in the save. While a Bio tab is open, there is one more button. Reading a pawn and taking its portrait happens once, on the click, and packing and sending it happens in the background.

## Building

Needs the .NET 10 SDK. The game's signatures come from NuGet, so you can build without the game:

```sh
dotnet build -c Release Source/SanctumBridge
```

The result goes to `1.7/Core/Assemblies`. These test everything that doesn't need the game:

```sh
dotnet test Source/SanctumBridge.Tests
```

You can take the mod out of a save. The game then says once that it doesn't know `SanctumBridge.PawnLogs`, and drops what the mod remembered.

`manifest.json` and `Plugin/` are the plugin for Sanctum. The rest is the mod.
