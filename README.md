# [BL] Sanctum Bridge

Sends your RimWorld pawns to Sanctum as character cards. This repository holds both halves: a mod for RimWorld 1.7, and a plugin for Sanctum. Sanctum itself doesn't include either.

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

### Updating a card

Send the same pawn again to update its card. Anything you changed or deleted in Sanctum stays that way, and the game tells you what it left alone. When a pawn no longer has something, such as a title, that field comes off the card. If you gave the field another title, or a macro on the card uses it, it stays and is empty.

Cards from earlier versions change to this format when you update them. The old description, personality and doubled fields go, unless you edited them or your own texts use them. If such a card has a context template of your own, its old description and personality stay, because only they tell the model about the pawn. Clear that template and update again to change to the new one.

The Lovin' fields come off the card, edited or not, when someone is under 18 in the game or on the card.

## Setup

1. In Sanctum, open **Plugins**, paste `https://github.com/boomersama/BL-Sanctum-Bridge`, choose **Install from git** and turn on **Sanctum Bridge**.
2. Get the mod: choose **Code > Download ZIP** on this page and put the `BL-Sanctum-Bridge-main` folder from it in RimWorld's `Mods` folder, or clone this repository there. `About` has to be directly inside that folder. To update the mod, replace the folder, or use `git pull`. The plugin has its own **Update** button in Sanctum.
3. In RimWorld, turn on **[BL] Sanctum Bridge** and [Harmony](https://steamcommunity.com/workshop/filedetails/?id=2009463077). If Sanctum doesn't use its usual port (3033), change it in **Options > Mod settings > [BL] Sanctum Bridge**. **Test connection** there tells you if everything is in place.

Sanctum and RimWorld have to run on the same computer.

The plugin's page in Sanctum lists who you sent. **Unlink** someone there to get a new card the next time you send them.

If **Characters** is already open in Sanctum, reload it to see new and updated cards. Also reload a card that's open in the editor before you save it. Otherwise the editor puts the old values back, until the next update from the game.

## Privacy and security

- The mod only talks to `127.0.0.1`, uses no proxy and follows no redirects. It sends something only when you click the button, and to test the connection when you press **Test connection**.
- The mod uses the same local address as Sanctum's own pages, which Sanctum opens to programs on your computer. There is no extra way in, and nothing changes for other devices and websites.
- Turn the plugin off, and the mod sends nothing.
- The plugin asks for no permissions. It keeps a list of who was sent (name, colony, time and card) and hashes of what was sent for each part of their card, to tell your edits from the game's. The card itself has the number of its last update.
- Text from the game can't run as a macro or a template in Sanctum: curly braces are left out. The card's context template is always the same and has nothing from the game in it.
- A pawn is recognized by a hash. World seeds and save names are not sent. The colony's name and the in-game date are.

## Performance

The mod does nothing per tick. The only thing it adds is one button while a Bio tab is open. Reading a pawn and taking its portrait happens once, on the click, and packing and sending it happens in the background.

## Building

Needs the .NET 10 SDK. The game's signatures come from NuGet, so you can build without the game:

```sh
dotnet build -c Release Source/SanctumBridge
```

The result goes to `1.7/Core/Assemblies`. These test everything that doesn't need the game:

```sh
dotnet test Source/SanctumBridge.Tests
```

`manifest.json` and `Plugin/` are the plugin for Sanctum. The rest is the mod.
