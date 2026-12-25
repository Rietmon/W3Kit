# Warcraft III 1.27b map format

**English** | [Русский](ru/map-format.md)

A reference for editor development: which files a map contains, how they are built in 1.27b and where public specifications are wrong. The general document is [design.md](design.md).

Revision: 2026-12-23.

**Where the facts come from.** Field layouts come from public specifications (links at the end). Anything marked "verified" was also compared with real maps: 405 maps from the `Maps` folder of a 1.27b client (397 opened with a simple reader) and `CHS v7.2.w3x`. The client was not disassembled.

## 1. Target file versions

We write only these versions. 1.27b cannot read anything newer or reads it incorrectly.

| File | Contents | Version for 1.27b | Do not write (newer) |
|---|---|---|---|
| `war3map.w3i` | map settings, players, forces | 25 | 28 (1.31), 31+ (Reforged) |
| `war3map.w3e` | terrain and tiles | 11 | 12 |
| `war3map.wpm` | pathing | 0 | - |
| `war3map.shd` | shadows | no header | - |
| `war3map.doo` | doodads and destructables | 8.11 **without** `skinId` | 8.11 with `skinId` |
| `war3mapUnits.doo` | units, items, start locations | 8.11 **without** `skinId` | 8.11 with `skinId` |
| `war3map.w3u/w3t/w3a/w3b/w3d/w3q/w3h` | object data | 2 | 3 |
| `war3map.w3r` | regions | 5 | - |
| `war3map.w3c` | cameras | 0, 10 floats | 0 with 13 floats |
| `war3map.w3s` | sounds | 1 | 2, 3 |
| `war3map.wtg` | trigger tree | 7 | `0x80000004` |
| `war3map.wct` | trigger texts | 1 | `0x80000004` |
| `war3map.imp` | import list | 1 | - |
| `war3map.mmp` | minimap icons | 0 | - |
| `war3map.wts` | strings | UTF-8 text | - |
| `war3map.j` | JASS script | text | `war3map.lua` |

The numbers are verified: maps with `w3i` v25 use exactly these. The client also plays RoC maps (`w3i` 18, `wtg` 4, `wct` 0, `.doo` 7.x, objects v1): we read them and write them in their original version.

### The `skinId` trap
In maps with `w3i` v31+ both `.doo` files have 4 extra bytes of `skinId` after the scale, while the version number is still 8.11. The file itself does not reveal the format, only the `w3i` version does, or parsing to the end of the file. Verified: all v25 and v28 maps add up without the field, all v31 and v33 maps only with it. WC3MapSpecification lists `skinId` in `war3map.doo` as mandatory, which is wrong for 1.27b.

## 2. Container

`.w3m` (RoC) and `.w3x` (TFT) are MPQ v1 archives with a 512-byte prefix:

| Field | Type |
|---|---|
| `HM3W` | char[4] |
| unknown, 0 | int |
| map name | string |
| map flags (the same as in `w3i`) | int |
| maximum players | int |
| zeros up to 512 bytes | - |

- The archive starts at 0x200, a sector is usually 4096 bytes. Sector compression: zlib or PKWARE implode; sound is ADPCM + Huffman.
- Files are found by name hash, so the `(listfile)` name list is optional. 38 of 397 maps do not have it. Standard names are known anyway, names of imported files can then only be recovered from references in the data.
- **Map protection corrupts what the game does not check:** the version number and archive size in the MPQ header. Only the table offsets and sizes can be trusted. Fake `MPQ\x1A` headers before the real one do occur.
- Protected maps may have junk at the end of `w3i` and object files: 1 byte `FF` or 4 bytes. We keep it when writing.
- The script is either in `war3map.j` or in `scripts\war3map.j` (113 of 397 maps). Check both places.
- Protected maps corrupt the archive tables (negative offsets, junk entries). The simple reader could not open 8 of 405 maps.
- Any map file with the path of a game file overrides it. This is how models, icons and even `Scripts\Blizzard.j` are replaced.

## 3. Coordinates and units

- The origin is usually in the center of the map, X points east, Y points north. The exact shift is `offset` in `w3e`.
- 1 tile = 128 units. A pathing cell = 32 units, that is 4x4 per tile. A shadow cell is also 32.
- The terrain grid stores **corners**, not tiles: `(W+1) x (H+1)`, rows from south to north.
- **Rotation angles in both `.doo` files are in radians** (verified on 265 unit files, the maximum is 6.24). WC3MapSpecification claims that only doodads use radians, which is wrong. JASS and cameras use degrees.
- A rawcode is 4 ASCII characters (`hfoo`). Files store it as is, in JASS it is the integer `'hfoo'`.
- Numbers are little-endian, strings are UTF-8 with a trailing zero. Any visible string may be a `TRIGSTR_NNN` reference into `wts`.

## 4. Terrain

### `war3map.w3e`
Header: `W3E!`, version 11, tileset (char), custom tileset flag (int, 1 if the list has tiles of another tileset), number of tiles + `char[4]` codes, number of cliffs + codes, `W+1`, `H+1`, `offsetX`, `offsetY` (float). Then 7 bytes per corner. The file size adds up on 393 of 393 maps.

| Bytes | Field | Decoding |
|---|---|---|
| 0-1 | ground height | ushort, 0x2000 = zero |
| 2-3 | water + map edge | water `& 0x3FFF`, edge `& 0x4000` |
| 4 | tile + flags | tile `& 0x0F`; `0x10` ramp, `0x20` blight, `0x40` water, `0x80` boundary |
| 5 | variations | **ground `& 0x1F`, cliff `>> 5`** |
| 6 | cliff + level | level `& 0x0F`, cliff type `>> 4` |

```
height = (ground - 0x2000 + (layer - 2) * 0x200) / 4
water  = (water  - 0x2000) / 4 - 89.6
```

- `-89.6` is the offset from `TerrainArt\Water.slk` (`height` = -0.7, times 128). Some tilesets have their own value, take it from the table.
- A palette holds at most 16 tiles: the index has 4 bits.
- **Adjacent corners differ by at most 2 cliff levels.** World Editor rewrites steeper ones on load. Verified on 116 maps from `Maps\FrozenThrone`: 4,989,632 pairs, 0 violations.
- The byte 5 masks in WC3MapSpecification (`0xF8` / `0x07`) are wrong. The correct ones are verified on the same maps: the low 5 bits almost always hold 0..17, the high 3 hold 0..2.

### `war3map.wpm`
`MP3W`, version 0, width and height in cells (`4W`, `4H`), then one byte per cell. Bits mean a ban:

| Bit | Meaning |
|---|---|
| `0x02` | no walking |
| `0x04` | no flying |
| `0x08` | no building |
| `0x20` | blight |
| `0x40` | not water |
| `0x80` | unknown, keep as is |

Typical values: `40` normal ground, `48` no building, `CA` cliff, `0A` deep water, `08` shallow water, `CE` map edge.

World Editor recalculates the file from the terrain and doodad footprints (`pathTex` in SLK). The editor does the same after terrain and doodad edits. The rules below were derived from 161 stock maps, the average difference is 1.6% of cells:
- A quarter of a tile (2x2 cells) takes the properties of the nearest corner: `walkable`, `flyable`, `buildable` from `Terrain.slk`.
- Corner depth = `(water - 0x2000) / 4 + tileset water height - ground height`. From 0 building is impossible, from 52 walking is impossible. The water height is `height * 128` from `Water.slk`, usually -89.6.
- Bit `0x40` is cleared when all four corners of the tile are under water.
- A tile with a level difference and no complete ramp is `CA`. The map edge and boundary are `CE`.
- Only doodad footprints are written to the file. The game adds trees and gates itself on load.
- The `pathTex` footprint is rotated by the doodad angle + 90. Channels: R no walking, G no flying, B no building.

### What a ramp looks like
Verified by the height of objects on ramps in 399 client maps: the median error is 0.
- A straight ramp tile: all four corners have the ramp flag, two sides are at different levels. The lower corners of such a tile are raised by half a level (64), so the slope is two tiles long.
- There is no rise at a ramp bend (one or three upper corners).
- Ramp sides are the models `Doodads\Terrain\CliffTrans` and `CityCliffTrans`, 1x2 tiles in size. The name is four corners (top-left, top-right, bottom-right, bottom-left) and a variant: `L`, `H`, `X` is a ramp corner 0, 1, 2 levels above the lowest one, `A`, `B`, `C` is an ordinary corner.
- Tiles, trees, cliffs and water of a tileset lie in nested archives `<letter>.mpq`, they take priority over common files.

### Ramp
Flag `0x10` on three rows of corners: the upper one, the lower one and one more further down the slope. The step is exactly 1 level, a row has at least 3 corners. These corners carry a cliff type as at a cliff (7902 of 8079 tiles), not 15.

### Water level
The usual value is `0x2000 + (bank level - 2) * 512`. A bottom one level below the bank is shallow, two levels below is deep.

### `war3map.shd`
`16 * W * H` bytes without a header, `00` or `FF`. Purely visual.

### `war3map.mmp` and `war3mapMap.blp`
`mmp`: version 0, number of icons, 16 bytes each: type (0 gold mine, 1 neutral building, 2 start), X, Y (0-255 over a square around the playing field without edge margins, center 128), BGRA color. Neutral buildings are those with `nbmmIcon` = 1 in `UnitUI.slk`. `war3mapMap.blp` is the minimap picture, BLP1. `war3mapPreview.tga` is an optional preview in the map list.

## 5. Placement

### `war3map.doo`
`W3do`, 8, 11, number of records. A record: code `char[4]`, variation int, X Y Z, angle, scale X Y Z (float), flags byte (0 invisible, 1 visible without collision, 2 normal, +4 own Z height), life % byte, item table int (-1 none), number of sets + sets `(count, [code, chance])`, number int.

After the list there is a block of "special" doodads: version 0, count, 16 bytes each (code, Z, X, Y in cells).

The game reads doodads directly from this file.

### `war3mapUnits.doo`
A record starts the same way up to the flags. Then: owner int, 2 unknown bytes, HP int and mana int (-1 = default), item table and sets, gold mine amount int, acquisition range float (-1 normal, -2 camp), hero level, strength, agility, intelligence, inventory `[slot, code]`, abilities `[code, autocast, level]`, random unit block (0, 1 or 2, different lengths), color int, waygate int, number int.

Codes: `sloc` is a start location, `uDNR` and `iDNR` are a random unit and a random item.

**The game does not create units from this file.** World Editor needs it, while in the game units are created by code such as `CreateAllUnits` in `war3map.j`. An edit of the file without rebuilding the script is not visible in the game.

## 6. Object data

`w3u` units, `w3t` items, `w3a` abilities, `w3b` destructables, `w3d` doodads, `w3q` upgrades, `w3h` buffs.

```
int version = 2
table 1: changed standard objects
table 2: custom objects
  int number of objects
    char[4] base code
    char[4] new code            (zeros in table 1)
    int number of changes
      char[4] field code
      int type                  0 int, 1 real, 2 unreal, 3 string
      int level, int column     only in w3a, w3d, w3q
      value
      char[4] end
```

- Only differences from the base are stored. The full field value = the base from the client's SLK and TXT + the map's changes.
- Field codes, types, allowed values and SLK columns are described in the client's `*MetaData.slk`. This is the source of truth for the schema, we do not maintain it by hand.
- `unreal` is a number from 0 to 1. For doodads the "level" field means the variation.
- A hero code starts with a capital letter (`H000`), an ordinary unit code with a lowercase one.
- A new code must not differ from an existing one only in letter case. The game counts list values (animations, tips, requirements) ignoring case but reads them by the exact code. A map with its own `ADEV` crashes at the end of loading: the count is found for the stock `Adev`, the string is not.
- A text value takes at most 1023 bytes in UTF-8, so about 500 Cyrillic letters. After a longer one the game loses the rest of the file: later objects exist in the map, but abilities do not appear on items and heroes. World Editor cuts texts at the same length.
- Verified: all five files of `CHS v7.2` parse with this layout to the last byte.

## 7. Regions, cameras, sounds, imports, strings

- **`w3r`**: version 5, count. A record: `left, bottom, right, top` (float), name, number, weather `char[4]`, sound, BGR color, byte. The coordinate order is verified. The W3X Files Format article gives a different one.
- **`w3c`**: version 0, count. A record: X, Y, Z offset, rotation, angle of attack, distance, roll, FOV, far and near planes, name. Exactly 10 floats (verified on 80 of 80). The `local pitch/yaw/roll` fields appeared later without a version change.
- **`w3s`**: version 1. Variable name `gg_snd_*`, path, EAX, flags, fades, volume, pitch, channel, distances. "Not set" for a float is `0x4F800000`.
- **`imp`**: version 1, records `(byte type, string path)`: 5 and 8 imply the `war3mapImported\` prefix, 10 and 13 mean a full path.
- **`wts`**: blocks `STRING n { ... }`. About two thirds of maps have a BOM, read both variants. Saving in World Editor changes the numbers.

## 8. `war3map.w3i`, version 25

In order: version, number of saves, editor version (6059 for 1.24-1.28.5), name, author, description, recommended players, `float[8]` camera bounds, `int[4]` unplayable margins, playable width and height, flags, tileset, loading screen number, custom screen path, text, title, subtitle, data set, path and three prologue texts, fog (type, start, end, density, RGBA), weather, sound environment, light, water color RGBA, players, forces, upgrade availability, tech availability, random unit groups, item tables.

- Full map width = left margin + playable area + right margin. It must match `w3e`.
- Important flags: `0x04` melee, `0x20` fixed player settings, `0x40` custom forces, `0x2000` fog, `0x4000` TFT required.
- Data set: 0 default (depends on the melee flag), 1 Custom, 2 Melee. Base numbers depend on it, see section 10.
- A player: number, type (1 human, 2 computer, 3 neutral, 4 rescuable), race (0 random, 1 human, 2 orc, 3 undead, 4 night elf), fixed start, name, X, Y, ally priorities (2 masks).
- A force: flags (`1` allied, `2` allied victory, `8` shared vision, `0x10` control, `0x20` full control), player mask, name.
- **A map cannot have a single slot:** the 1.27b lobby answers `NEED_MORE_THAN_ONE` (you cannot start the game until you find an opponent), custom forces do not help. Single-player maps of the client always have a computer player in another force.
- Confirm the layout with a read-write round trip: some fields are marked as unclear in the specification.

## 9. Triggers and script

### `wtg` and `wct`
- `wtg` v7: categories, variables, triggers. A trigger: name, description, comment, enabled, is text, initially off, run at start, category, a tree of events, conditions and actions.
- **The number of function parameters is not stored in the file.** It comes from `UI\TriggerData.txt`, of version 1.27b. Maps from JNGP, YDWE and newer editors contain functions outside this list, for them the number of parameters has to be inferred.
- A comment is an `int`, not a flag: campaign maps contain arbitrary numbers, nonzero means a comment.
- In v4 (RoC) a function parameter has no array flag: a nested call is followed by a single `int`.
- `wct` v1: the map header code and trigger texts in `wtg` order.
- All 161 stock maps of the client have `wtg`, 129 of 236 downloaded ones do not: protection and optimizers remove it. Such maps can only be edited through `war3map.j`.

### `war3map.j`
The game runs only this file. World Editor **rebuilds it** from the others on every save. Hence the rules:

- an edit made only in `war3map.j` is lost when the map is saved again in World Editor;
- an edit made only in `wtg`, `wct`, `w3i`, `w3r` or `war3mapUnits.doo` does not reach the game without rebuilding the script.

`config()` sets the name, players, forces and start locations for the lobby. `main()` sets the camera bounds, light and sound, creates regions and units, calls `InitBlizzard`, `InitGlobals`, `InitCustomTriggers`, `RunInitializationTriggers`.

### Language in 1.27b
- JASS2 only. Lua appeared in 1.31.
- `common.j`: 1160 natives, not a single `Blz*` (verified). Any code from the internet with `BlzSetUnit...`, `BlzFrame...` will not compile here.
- An array has 8192 elements, hash tables exist, there are 12 players + 4 neutral ones.
- vJass is an extension, JassHelper compiles it before the game.

## 10. Client data

`game.dll` 1.27.1.7085. The facts were collected on a client with the Russian locale. Read-only.

File lookup order, the first one found wins:

1. map files
2. `War3Patch.mpq`
3. `war3xlocal.mpq`
4. `war3x.mpq`
5. `war3.mpq`

- **Nested tileset archives.** `war3x.mpq` and `war3.mpq` contain `A.mpq`...`Z.mpq` with texture variants for a tileset. Textures of a map with tileset `L` are first looked up in `L.mpq`.
- **Data sets.** Besides `Units\UnitBalance.slk` there are `Custom_V1\Units\...` and `Melee_V0\Units\...`. `V0` is Reign of Chaos (`w3i` v18), `V1` is The Frozen Throne (v25). The set field in `w3i`: 1 is a custom map, 2 is melee, otherwise the melee flag decides. There is no `Melee_V1` folder: a TFT melee game uses the common `Units` folder.
- English unit names are in the `name` column of `Units\unitUI.slk`, localized ones are in `*Strings.txt`. Search must understand both.

| Needed | Where |
|---|---|
| units | `Units\UnitData, UnitBalance, UnitWeapons, UnitAbilities, unitUI.slk` |
| items, abilities, buffs, upgrades | `Units\ItemData, AbilityData, AbilityBuffData, UpgradeData.slk` |
| field schemas | `Units\*MetaData.slk`, `Doodads\DoodadMetaData.slk` |
| texts and icons | `Units\*Strings.txt`, `Units\*Func.txt` |
| terrain | `TerrainArt\Terrain, CliffTypes, Water, Weather.slk` |
| doodads | `Doodads\Doodads.slk`, `Units\DestructableData.slk` |
| script | `Scripts\common.j`, `Scripts\Blizzard.j` |
| triggers | `UI\TriggerData.txt`, `UI\TriggerStrings.txt` |
| gameplay constants | `Units\MiscData.txt`, `Units\MiscMetaData.slk`; in a map - `war3mapMisc.txt` |

Graphics: MDX v800 models, BLP1 and TGA textures. DDS and models 900+ are Reforged and do not work in 1.27b.

## 11. Limits

| Limit | Value | Confidence |
|---|---|---|
| map file size | 128 MB since 1.27b, 8 MB before | community wiki; not mentioned in the client's `Patch.txt` |
| map side | up to 256 tiles | forums; 480 is for editor 1.29+. The client folder has v25 maps with sides up to 480, whether they work in 1.27b was not checked |
| players | 12 | the client's `Blizzard.j` |
| tiles in a palette | 16 | the format |
| JASS array | 8192 | the client's `common.j` |

## 12. Where sources disagree

| Question | Correct for 1.27b | Who is wrong |
|---|---|---|
| `skinId` in `.doo` | absent | WC3MapSpecification |
| unit angles | radians | WC3MapSpecification |
| variations in `w3e` | `& 0x1F` and `>> 5` | WC3MapSpecification |
| water mask | `& 0x3FFF` | WC3MapSpecification (`0x7FFF`) |
| order in `w3r` | left, bottom, right, top | W3X Files Format |
| writing `w3e` | own code | the `save` function of a terrain corner in `mdx-m3-viewer` packs the bits incorrectly, only reading is usable |

## Sources

- [WC3MapSpecification](https://github.com/ChiefOfGxBxL/WC3MapSpecification) - layouts by version, the most complete for `w3i`
- [W3X Files Format](https://867380699.github.io/blog/2019/05/09/W3X_Files_Format) - a single document, including `wpm`, `shd`, `mmp`, `wtg`, `wct`
- [Hive: the wtg format](https://www.hiveworkshop.com/threads/warcraft-3-trigger-format-specification-wtg.294491/) - the site does not serve the page to automated tools, open it by hand
- [War3Net](https://github.com/Drake53/War3Net) - working code that reads and writes all files
- [mdx-m3-viewer: w3e/corner.ts](https://github.com/flowtsohg/mdx-m3-viewer/blob/master/src/parsers/w3x/w3e/corner.ts) - decoding of terrain bits
- [wc3-mcp](https://github.com/BenqsXd/wc3-mcp) - measured rules for cliffs and water
- [Patch 1.27b](https://warcraft.wiki.gg/wiki/Warcraft_III/Patch_1.27b)
- [List of patches and editor versions](https://www.hiveworkshop.com/threads/list-of-official-patches-for-warcraft-3.322919)
