# Dawn Arena

![Dawn Arena](../../docs/img/scene.jpg)

A survival map for 1-4 players. The obelisk stands on a plateau, enemies come from four gates.

- **Heroes:** Dawn Guardian, Ice Enchantress, Blade Master and Moon Huntress, each with an ability of its own.
- **Waves:** 15, their size grows with the number of players. Waves 5, 10 and 15 are led by a boss.
- **Gold:** for every enemy and every repelled wave. Two shops on the plateau sell 15 items.
- **Defeat:** the obelisk is destroyed. A fallen hero returns after a few seconds.

## Build
```powershell
node maps/survival/make.mjs
```
The map appears in `out/w3kit-survival.w3x`. Copy it to the `Maps` folder of the game.

## What is where
| File | Contents |
|---|---|
| [make.mjs](make.mjs) | the order of the build, start reading here |
| [data/terrain.mjs](data/terrain.mjs) | plateau, ramps, roads, ponds, forest, gates |
| [data/heroes.mjs](data/heroes.mjs) | heroes and their abilities |
| [data/enemies.mjs](data/enemies.mjs) | the enemy table: health, damage, speed, gold |
| [data/shops.mjs](data/shops.mjs) | the obelisk, shops and items |
| [data/setup.mjs](data/setup.mjs) | map settings, players, teams, script variables |
| [script/Waves.j](script/Waves.j) | who comes in which wave |
| [script/](script/) | the rest of the match: hero choice, scoreboard, rewards, ending |

To change the map, edit a number in `data/` or a wave in `script/Waves.j` and build again.
