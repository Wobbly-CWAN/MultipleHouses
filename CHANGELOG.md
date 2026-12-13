# Changelog

## 1.0.0

- Each world gets a house limit, in pause > Mods > This world: 1 (the normal game), 2, 3, 5 or no limit. Every world starts at 1. The limit counts per area: the island and Space separately.
- At the limit, a short notice says how many houses you own and how many the world allows, instead of the game's offer to sell your newest house. You sell a particular house at its own sign. The notice is in English; its title and button use the game's own text.
- No money is taken for a house that can't be added.
- An owned house's sign gets a "Make this my home" button when you own two or more houses there. Home is where you start when the world loads and where your pet sleeps; by default it's the house you bought last, as in the normal game.
- Online, the host's limit applies, and each player who wants extra houses needs the mod. A player without it stays at one house.
- For game 1.0 to 1.2. On other versions the mod switches itself off and houses work as in the normal game.
- Needs ModdingToolkit 0.3.0 or later.
- Tested in single player by an automated in-game test on 1.0.0.3 (Steam build) and on 1.1.0.0 and 1.2.0.0 (Steam and Crossplay builds), with ModdingToolkit 0.3.1: buying up to the limit, the notice, no charge over the limit, selling, choosing home and starting there after a reload, lowering the limit, and removing the mod. It switches itself off on 0.9.6.5. Online play isn't tested yet.
