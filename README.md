# [BL] Sanctum Bridge

A RimWorld 1.7 mod that sends your pawns to Sanctum as character cards.

Open a pawn's **Bio** tab and click the card button at the top right, next to Banish. Sanctum gets:

- a portrait of the pawn as the game draws it, on a clear background
- name, age, sex, kind, xenotype, looks and what they wear
- backstories, traits, skills and passions, and what they are incapable of
- faction, ideoligion and role, royal titles, abilities, genes and favorite color
- the numbers from the info card's Stats tab

What Sanctum has a field for goes there. Everything else becomes a custom field, so you can use it in a card with a macro such as `{{char::shooting_skill}}` or `{{char::stats_combat}}`.

Send the same pawn again to update its card. Anything you changed in Sanctum stays as you wrote it, and the game tells you what it left alone.

## Setup

1. In Sanctum, open **Settings > Sanctum Bridge**, choose **Turn on** and copy the key.
2. In RimWorld, open **Options > Mod settings > [BL] Sanctum Bridge** and paste it. The mod tests the connection right away.

Sanctum and RimWorld have to run on the same computer. The mod needs [Harmony](https://steamcommunity.com/workshop/filedetails/?id=2009463077).

## Privacy

- The mod only talks to `127.0.0.1`, uses no proxy and follows no redirects. It sends something only when you click the button, and to test the connection when you paste the key or press **Test connection**.
- The key is kept in `SanctumBridge.key` in RimWorld's data folder, apart from your mod settings. It is never written to the log.
- A pawn is recognized by a hash. World seeds and save names are not sent. The colony's name and the in-game date are, in the card's notes.

## Performance

The mod does nothing per tick. The only thing it adds is one button while a Bio tab is open. Reading a pawn and taking its portrait happens once, on the click, and packing and sending it happens in the background.

## Building

Needs the .NET 10 SDK. The game's signatures come from NuGet, so you can build without the game:

```sh
dotnet build -c Release Source/SanctumBridge
```

The result goes to `1.7/Core/Assemblies`.
