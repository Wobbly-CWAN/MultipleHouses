# Changelog

## 1.0.0

- Each world gets a house limit, in pause > Mods > This world: 1 (the normal game), a fair share of the area's houses for 4, 3 or 2 players (5, 7 or 11 on the island in game 1.2), or no limit. Any number from 0 (no limit) to 100 from the console: `config cwan.multiplehouses Houses.Limit <number>`. Every world starts at 1. The limit counts per area: the island and Space separately.
- At the limit, a short notice says how many houses you own and how many the world allows, instead of the game's offer to sell your newest house. You sell a particular house at its own sign. The notice is in English; its title and button use the game's own text.
- No money is taken for a house that can't be added.
- Home is where you start when the world loads and where your pet sleeps. Buying another house keeps your home, unless you switch "Make this my home" to Yes on its sign. An owned house's sign has a "Make this my home" button when you own two or more houses there.
- Online, the host's limit applies, and each player who wants extra houses needs the mod. A player without it stays at one house.
- For game 1.0 to 1.2. On other versions the mod switches itself off and houses work as in the normal game.
- Needs ModdingToolkit 0.3.0 or later.
- Tested in single player by an automated in-game test on 1.0.0.3 (Steam build) and on 1.1.0.0 and 1.2.0.0 (Steam and Crossplay builds), with ModdingToolkit 0.3.1: buying up to the limit, the notice, no charge over the limit, the home switch when buying, selling, choosing home and starting there after a reload, lowering the limit, a limit set from the console, and removing the mod. It switches itself off on 0.9.6.5. Online play isn't tested yet.
