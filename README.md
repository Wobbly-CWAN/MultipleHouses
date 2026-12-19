# Multiple Houses

<img src="icon.png" align="right" width="128" alt="Multiple Houses icon">

A Wobbly Life mod that lets you own more than one house.

In the normal game you can own one house at a time: buying another one offers to sell the one you have. With this mod, each world gets a house limit. Raise it, and you can buy houses up to that limit and keep all of them.

Home is where you start when the world loads, and where your pet sleeps. Your first house is home. When you buy another one, its sign has a **Make this my home** switch: leave it at No and your home stays where it is, or switch it to Yes to move in. To change your mind later, open the sign of any house you own and press **Make this my home**.

## Screenshots

<a href="screenshots/01-buy-with-home-switch.jpg"><img src="screenshots/01-buy-with-home-switch.jpg" width="270" alt="Buying a second house: the Make this my home switch" title="Buying a second house: the Make this my home switch"></a>
<a href="screenshots/02-choose-home-later.jpg"><img src="screenshots/02-choose-home-later.jpg" width="270" alt="An owned house's sign: Make this my home" title="An owned house's sign: Make this my home"></a>
<a href="screenshots/03-house-limit-reached.jpg"><img src="screenshots/03-house-limit-reached.jpg" width="270" alt="The notice at the limit" title="The notice at the limit"></a>
<a href="screenshots/04-this-world-settings.jpg"><img src="screenshots/04-this-world-settings.jpg" width="270" alt="The limit on the This world page" title="The limit on the This world page"></a>

## Install

Install it with [CWAN](https://github.com/Wobbly-CWAN/CWAN), the Wobbly Life mod manager. It brings BepInEx and [ModdingToolkit](https://github.com/Wobbly-CWAN/ModdingToolkit) along.

By hand: install BepInEx 5 and ModdingToolkit 0.5.0 or later, then unzip the release so you get `BepInEx/plugins/MultipleHouses/MultipleHouses.dll`.

## Settings

Each world has its own limit, set in the world under pause > Mods > This world (player 1 on the host's PC):

| Setting | Default | Choices |
|---|---|---|
| Houses each player can own | 1 (normal game) | 1, 2, 3, a fair share for 4, 3 or 2 players, no limit |

The limit counts per area: the island and Space separately. A plain number applies in each area, so 2 means two houses on the island and two in Space.

A fair share splits each area's houses between that many players (4 at most in one world), rounded down. The island has 23 houses and Space has 10, so the shares read:

| Choice | On the island | In Space |
|---|---|---|
| 4 players (5/2) | 5 | 2 |
| 3 players (7/3) | 7 | 3 |
| 2 players (11/5) | 11 | 5 |

For any other number, open the console (F6) and type `config cwan.multiplehouses Houses.Limit 8`, with any number from 0 (no limit) to 100. -2, -3 and -4 are the fair shares for 2, 3 and 4 players. The setting page then shows a number that isn't one of its choices first.

Every world starts at 1, so nothing changes until you raise it. Lowering it never takes a house away; you just can't buy more until you've sold enough.

At the limit, a short notice tells you how many houses you own and how many the world allows. To make room, sell a house at its own sign, as in the normal game.

## Online

Tested on two PCs across all host/guest combinations (both modded, host-only, guest-only, vanilla host/guest, split-screen, and mixed versions). The host's limit applies to everyone. Each player who wants more than one house needs the mod too: a player without it stays at one house, as in the normal game, and receives a feed notice if a purchase is refused. Home-order changes sync to the host automatically. In a game hosted by someone without the mod, everyone stays at one house.

## Removing the mod

Your houses stay yours, and so does the home you picked: the mod uses the game's own list of houses. Its only file is the world's limit, in the world's save folder, which the game ignores. Without the mod, buying another house goes back to the game's offer to sell your newest one. With several houses, its Yes sells your home (the last one in the list) and buys nothing, and each new try sells the next one, so sell the houses you don't want at their own signs instead.

## Limits

- For game 1.0 to 1.2. On other versions, 0.9.x included, the mod switches itself off and houses work as in the normal game.
- The notice and the home switch and button are in English. The notice's OK button uses the game's own text.
- A new home applies the next time the world loads. On 1.0.0.3 the game skips a save within 10 seconds of the last one, so a home chosen right after a save is written by the next one (the 5-minute autosave, or leaving the world).
- Tested in single player by an automated in-game test on 1.0.0.3, 1.1.0.0 and 1.2.0.0 (both the Steam and the Crossplay builds where the version has them), on the island and in Space, and in two-PC online multiplayer on 1.2.0.0.

## Build

```
dotnet build MultipleHouses/MultipleHouses.csproj -c Release
```

It compiles against the `WobblyLife.GameLibs` package. To use your own game install instead, add `-p:WobblyLifeDir="<game folder>"`, and `-p:DeployToGame=true` to copy the build into it.

Releases are built by CI: pushing a tag like `v1.0.0` publishes `MultipleHouses-1.0.0.zip`.

## License

[LGPL-3.0](LICENSE).
