# Changelog

## 1.1.0 (2026-12-23)

- Needs ModdingToolkit 0.4.8 or later.
- The game's one-house check is now passed by setting the other houses aside while a house is added (they go back right after), instead of rewriting the game's code. The order of the list, the home and the limit work as before.
- Also builds for PC Game Pass (BepInEx 6, IL2CPP), from the same source. Not in the CWAN catalog for Game Pass yet.

## 1.0.2

- Needs ModdingToolkit 0.4.5 or later. The notices ("House limit reached", "New home") are now shown by the toolkit, and the "Make this my home" button is made by it. They should look and work as before. If a notice can't be shown as a prompt, it appears in the player's feed instead.
- Not retested online.

## 1.0.1

- Needs ModdingToolkit 0.4.0 or later. The toolkit now applies the mod's patches (all or nothing) and answers who has the mod online, instead of the mod's own code for both. Nothing should change in game: retested in single player by the automated in-game test; online play isn't tested yet.
- On a game version where it switches itself off, the This world page says so in the toolkit's words, then "Houses work as in the normal game."

## 1.0.0

- Each world gets a house limit, in pause > Mods > This world: 1 (the normal game), 2, 3, a fair share of each area's houses for 4, 3 or 2 players, or no limit. The limit counts per area, the island and Space separately, and a fair share is worked out per area: "4 players (5/2)" means 5 on the island and 2 in Space. Any number from 0 (no limit) to 100 from the console: `config cwan.multiplehouses Houses.Limit <number>` (-2 to -4 for the fair shares). Every world starts at 1.
- At the limit, a short notice says how many houses you own and how many the world allows, instead of the game's offer to sell your newest house. You sell a particular house at its own sign. The notice ("House limit reached") is in English; its OK button uses the game's own text.
- No money is taken for a house that can't be added.
- Home is where you start when the world loads and where your pet sleeps. Buying another house keeps your home, unless you switch "Make this my home" to Yes on its sign. An owned house's sign has a "Make this my home" button when you own two or more houses there.
- Online, the host's limit applies, and each player who wants extra houses needs the mod. A player without it stays at one house.
- For game 1.0 to 1.2. On other versions the mod switches itself off and houses work as in the normal game.
- Needs ModdingToolkit 0.3.0 or later.
- Tested in single player by an automated in-game test on 1.0.0.3 (Steam build) and on 1.1.0.0 and 1.2.0.0 (Steam and Crossplay builds), with ModdingToolkit 0.3.1: buying up to the limit, the notice, no charge over the limit, the home switch when buying, selling, choosing home and starting there after a reload, lowering the limit, a limit set from the console, and removing the mod. In Space on each version: Space's own share of its 10 houses, the notice, the home switch and button on Space's sign screen, and the island's houses untouched. It switches itself off on 0.9.6.5. Online play isn't tested yet.
