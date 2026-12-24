# [BL] Sanctum Bridge

Sends your RimWorld pawns to Sanctum as character cards. This repository holds both halves: a mod for RimWorld 1.7, and a plugin for Sanctum. Sanctum itself doesn't include either.

Open a pawn's **Bio** tab and click the card button at the top right, next to Banish. Sanctum gets:

- a portrait of the pawn as the game draws it, on a clear background
- name, age, sex, kind, xenotype, looks and what they wear
- backstories, traits, skills and passions, and what they are incapable of
- faction, ideoligion and role, royal titles, abilities, genes and favorite color
- the records from the info card's Records tab, without the zeros
- with [RCP] Lovin' installed, every line of a pawn's Lovin' tab as a field of its own (`{{char::lovin_lovers}}`), without the zeros. Only for people who are 18 or older, both biologically and chronologically

What Sanctum has a field for goes there. Everything else becomes a custom field, so you can use it in a card with a macro such as `{{char::shooting_skill}}` or `{{char::records_misc}}`.

Send the same pawn again to update its card. Anything you changed or deleted in Sanctum stays that way, and the game tells you what it left alone. When a pawn no longer has something, such as a title, that custom field stays on the card and is empty.

Two kinds of fields are different. The Lovin' fields come off the card, edited or not, when someone is under 18 in the game or on the card. The stats that version 0.2 sent also come off, unless you edited them or use them elsewhere on the card.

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
- Text from the game can't run as a macro or a template in Sanctum. It shows as it is written.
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
