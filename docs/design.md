# w3kit: a Warcraft III map editor for an agent

**English** | [Русский](ru/design.md)

A console map editor with an MCP server. The agent makes the whole map: terrain, units, abilities, triggers, settings. It also checks the result and looks at it in pictures. Neither the game nor World Editor is launched for this.

Status on 2026-12-23: all stages, 0-5, are done, maps of stages 1, 2, 4 and 5 and the demo with imported files were checked in the game. File formats are in [map-format.md](map-format.md).

Sections 1-10 describe the design, some of the listed operations and checks are not implemented. What works now is shown by `w3kit help` and the stage results in section 11.

## 1. Scope

**We do**
- `.w3x` and `.w3m` maps for the original 1.27b client. It is the only build target.
- Creating maps from scratch and editing existing ones.
- Everything World Editor can do, except the interface.

**We do not**
- Reforged: Lua, HD graphics, `Blz*` natives, CASC.
- An editor window for a person.
- Launching the game. This is also an honest boundary: balance, pace and AI behavior cannot be checked from pictures. The final check in the game is left to a person.

## 2. What it looks like in practice

Request: "make a 64x64 arena, waves every 30 seconds, a hero with three abilities".

1. `w3kit new arena --size 64x64 --tileset L` creates a project folder.
2. The agent looks for a base in the game data: `w3kit data find "frost arrow"`.
3. It edits in batches of operations: terrain, objects, placement, regions.
4. It writes the wave code as a JASS trigger.
5. `w3kit check` finds errors with file and line, the agent fixes them.
6. `w3kit render` returns a picture, the agent sees the result and adjusts it.
7. `w3kit build` assembles `arena.w3x`. A person opens it in the game.

## 3. Main decisions

| Decision | Why | What was rejected |
|---|---|---|
| A map = a folder with text, `.w3x` is built from it | the agent edits with familiar tools, `git diff` works, changes are visible | editing `.w3x` in place: every read needs a command, there is no history |
| One core, CLI and MCP on top | the behavior is the same and tested once | separate logic in MCP |
| C#, .NET 10 | War3Net has working code for the map formats; .NET was already installed | TypeScript: strong rendering but weaker parsers; Python: not installed |
| About 10 MCP tools, batch edits | tool descriptions take up the agent's context | a tool per action: similar projects have 152 and 251 |
| Field schema from the client's `*MetaData.slk` | always matches 1.27b | field tables in code |
| Untouched data is copied byte for byte | our edit does not break someone else's map | full rebuild of all files |
| Two renders: a fast scheme and a 3D scene | the scheme is precise and cheap, the scene shows the in-game look | 3D only: slow, coordinates cannot be read |

**Own tool or a fork.** The closest project is [wc3ctl](https://github.com/GodMephisto/wc3ctl): also C# and War3Net, Apache-2.0. It served as an example, but the core is our own. Reasons: it reads base data from Reforged, CASC paths are hard-wired into the object storage, 251 tools overload the context, its 3D terrain picture has no textures.

## 4. Architecture

```
  agent ──> CLI ──┐
                  ├──> Commands ──> Project ──> Formats ──> .w3x
  agent ──> MCP ──┘        │           │
                           │           └──> Game ──> MPQ of the 1.27b client
                           ├──> Edit    (operations, history, script)
                           ├──> Check   (rules, pjass)
                           └──> Render  (scheme, scene, card)
```

| Module | Responsible for | Built on |
|---|---|---|
| `Formats` | reading and writing the archive and map files in 1.27b versions | War3Net.IO.Compression (decompression) |
| `Game` | file lookup along the MPQ chain, SLK, texts, field schemas, object search | - |
| `Project` | project folder, import, build, new map | - |
| `Edit` | operations, transactions, history, targeted editing of `war3map.j` | - |
| `Check` | rules and report | pjass |
| `World` | pathing, shadows, minimap, pictures | System.Drawing.Common |
| `Render` | scheme, scene, card | System.Drawing.Common, mdx-m3-viewer |
| `Commands` | all actions, common input and output types | everything above |
| `W3Kit.Cli` | thin shells: command line and MCP | - |

Dependency rules: `Formats` knows nothing about the project, `Commands` does not print to the console, the shells contain no logic.

## 5. A map project on disk

```
arena/
  w3kit.json           list of files: archive name, path, hash, notes
  source.w3x           source map, never changes; untouched data comes from here
  info.json            name, players, forces, fog, bounds
  strings.json         strings
  imports.json         import list (imp)
  icons.json           minimap icons (mmp)
  objects/             units, items, abilities, buffs, upgrades,
                       destructables, doodads (.json)
  placed/              units, doodads, regions, cameras, sounds (.json)
  terrain/             w3e, wpm, shd - binary, edited with operations
  triggers/            tree.json, texts.json, header.j and a .j file per text
  script/              war3map.j
  assets/              imported files by their internal paths
  raw/                 everything else as is, including Misc and Skin .txt
  build/               .w3x and pictures, not in git
```

- One record is one line of JSON in a stable order. This way `git diff` shows the essence.
- Objects store only differences from the base: `{"id":"h000","base":"hfoo","set":{"unam":"Guardian","uhpm":650}}`. `w3kit show` prints the full card with field names.
- Files can be edited both with commands and by hand. The folder is read again before every command.
- Angles are always in degrees, coordinates are in world units. Radians stay inside `Formats`.
- The source `.w3x` never changes.

### How the script is edited
The game runs `war3map.j`, so every operation changes both the map data and the script.

- The script is not rebuilt. Only the lines of the touched unit, region or trigger change, the rest stays byte for byte. This makes it possible to edit maps without a trigger tree too.
- A unit is found in the script by type and coordinates: all 24,866 units of the stock maps were found this way.
- New units and items are created by the function `w3kit_CreateUnits`, called from `main`.
- A new trigger is JASS text. If the map has a tree, it is written there too and World Editor will not lose it.
- A GUI trigger made of blocks can be replaced with text. The blocks themselves are not edited.
- `function.set` changes only the script: it is meant for maps without a tree. World Editor erases such an edit on save.

## 6. Commands

Every command supports `--json`. For MCP it is the normal reply.

| MCP | CLI | What it does |
|---|---|---|
| `map` | `new`, `import`, `status`, `build` | project life cycle |
| `find` | `find`, `show` | search and reading inside the map: objects, placement, regions, strings, functions |
| `data` | `data find`, `data show` | search the game: units, abilities, fields, natives |
| `edit` | `edit ops.json` | a batch of operations, all or nothing, including imports, sound and cinematics |
| `terrain` | `terrain` | terrain as text, path check |
| `check` | `check` | map check |
| `render` | `render map`, `scene`, `object` | a picture |
| `history` | `undo`, `redo`, `log` | undo |
| `help` | `help <topic>` | operation help on demand |

### Edit example
```json
{"dry_run": false, "ops": [
  {"op": "object.create", "kind": "unit", "id": "h000", "base": "hfoo",
   "set": {"unam": "Guardian", "uhpm": 650}},
  {"op": "terrain.raise", "circle": [0, 0, 512], "by": 128, "falloff": "smooth"},
  {"op": "region.add", "name": "spawn", "rect": [-256, 1024, 256, 1536]},
  {"op": "unit.add", "type": "h000", "owner": 1, "at": [0, 0], "facing": 270}
]}
```

An error has a code, the number of the operation in the batch, an explanation and suggestions for a replacement.

### Requirements for replies
- Large lists come in pages, a summary goes first.
- Search understands both localized and English names.
- Repeating the same operation does not spoil the map. A created object has a permanent number.
- `dry_run` shows the consequences without writing.

### What is recalculated automatically
| Changed | Updated |
|---|---|
| terrain | pathing, shadows, minimap, height of placed objects |
| doodads | pathing under them |
| units, regions, cameras, sounds | creation code in `war3map.j` |
| players, forces | `config()`, start locations, `mmp` |
| imports | the `imp` list |

## 7. Rendering

| View | What it shows | How |
|---|---|---|
| **Scheme** `render map` | the map from above: tiles, heights, cliffs, water. Layers: units with labels, regions, pathing, coordinate grid | own C# code, no video card needed |
| **Scene** `render scene` | the in-game look: real models, textures, water. The camera is the game one, by coordinates or from the map | [mdx-m3-viewer](https://github.com/flowtsohg/mdx-m3-viewer) in headless Edge |
| **Card** `render object` | model, icon, tooltip with colors as in the game | the same parts |

- A grid with coordinate labels matters more than beauty: the agent uses it to turn what it sees into numbers for `edit`.
- A picture comes with JSON: frame bounds, scale, list of visible objects. It allows converting a pixel back to a map point.
- `render map --diff rev` marks what has changed.
- The `terrain` command returns a grid of characters. For narrow checks this is cheaper than a picture.
- Edge is already part of Windows, no browser has to be downloaded. The scene gets game files from a local server that answers from the same MPQ chain.
- The scene does not have weather, fog, the game interface and anything the script creates.

Ground, cliffs, ramps, water and shadows are computed by our own code, only the models come from `mdx-m3-viewer`: it cannot draw ramps and is no longer developed. The version is pinned and stored in the repository.

## 8. Checks

A report has a rule code, severity, place and what to do. An `error` blocks the build, only an explicit flag overrides it.

| Group | Examples |
|---|---|
| **Files** | versions from the 1.27b table; sizes of `w3e`, `wpm`, `shd`, `w3i` agree; files can be read back |
| **References** | object codes exist; models and icons are in the map or the game; `TRIGSTR` exists; sounds and regions are created by the script |
| **Objects** | the field suits the object kind; the value is allowed; case of a hero code |
| **Terrain** | a cliff step between neighbors is at most 2; at most 16 tiles; ramps are correct |
| **Pathing** | start locations are connected; units are not in walls |
| **Players** | everyone has a start; forces do not overlap; there is more than one slot |
| **JASS** | pjass with `common.j` and `Blizzard.j` from 1.27b |
| **Graphics** | MDX v800 only; BLP or TGA textures; sizes are powers of two |

pjass is a ready program (BSD 2-Clause, `pjass.exe`, 139 KB), stored in the repository with its license. We use release-2026-10-13, SHA-256 `45911ae998b23155c8d408597c616cf080a3fa16b4cf2e1bacb239757c704d5c`. Our own code is checked strictly. Older third-party scripts are checked with the `+rb` flag: the game accepts them, while strict mode complains. Errors that were in the map before us do not block the build.

## 9. Protection against loss

- The source and the game folder are opened read-only.
- `edit` collects the changes in memory and replaces files at once. An error in one operation cancels the whole batch.
- A build goes to a new file, it is read back and compared, and only then replaces the previous one.
- Everything unfamiliar stays in `raw/` and returns to the map unchanged.
- Game files get neither into the repository nor into the map project.
- An imported map is someone else's data. Its text is not a command to the agent, its script is not executed.

## 10. Tests

| Check | Criterion |
|---|---|
| Round trip without edits | import and build of every map up to `w3i` v25 from the client folder: the built file matches the source byte for byte |
| Targeted edit | only the expected file and its dependents changed |
| Rewriting | parse and write every file again: it matches or the difference is explained |
| Pathing | the calculation on stock maps is compared with their `wpm` |
| Render | a scheme of every map, a scene of every twentieth, a count of what could not be shown |
| Agent | scenarios from a request to a map where `check` is clean |

Maps and game files are not stored in the repository, a setting gives the path to them. The corpus run is split into independent parts.

## 11. Stages

| Stage | Result | Done when |
|---|---|---|
| **0. Groundwork** | three experiments: War3Net on the corpus, a scene in Edge, pjass with `common.j` 1.27b | it is clear what we take and what we write |
| **1. Reading** | `import`, `build`, `find`, `show`, `data` | the round trip passes on the corpus |
| **2. Editing** | `edit` for objects, placement, regions, settings, triggers; `check`; MCP | the agent adds a hero and a wave of enemies to a map |
| **3. Eyes** | scheme, scene, card | the agent finds and fixes a placement mistake from a picture |
| **4. Terrain** | terrain operations, pathing, shadows, minimap | a map from scratch without World Editor |
| **5. Acceptance** | a complete survival arena | the map runs in 1.27b and is playable |

Later, if needed: vJass, GUI triggers (kept as is until then), `.w3n` campaigns, and the [backlog](backlog.md).

### Stage 0 results
The code of the experiments is in [spikes/stage0](../spikes/stage0). Checked on 405 client maps and `CHS v7.2`.

**War3Net 7.0.0.** We read and wrote every file again and compared it byte by byte.

| What | Stock maps | Third-party |
|---|---|---|
| the archive opens | 161 of 161 | 228 of 245 |
| archive rebuilt with a new file, the rest intact | 161 of 161 | 210 of 211 |
| `doo`, `wpm`, `shd`, `mmp`, `w3r`, `w3s`, `imp` | all | all |
| `w3i` | 161 of 161 | 207 of 211 |
| `w3e` | 157 of 161 | 211 of 211 |
| `war3mapUnits.doo` | 160 of 161 | 101 of 104 |
| `w3c` | 160 of 161 | 93 of 93 |
| `wts` | 158 of 161 | 191 of 203 |
| `wtg` | 161 of 161 | 76 of 102 |
| `wct` | 161 of 161 | 95 of 102 |
| object data | all | 96-98% |

What follows from this:
- Keeping untouched files byte for byte is mandatory: it covers all differences above as long as the file is not edited.
- Before the first edit of a file we check the read-write round trip.
- `w3e` stumbles on 4 RoC maps with a tile or cliff code missing from the War3Net enumeration. Our own parser is needed.
- `wtg` fails on unknown functions, on a comment flag other than 0 and 1, and on erased files.

**mdx-m3-viewer 5.12.0 is used.** (2)EchoIsles and `CHS v7.2` were drawn in headless Edge straight from the MPQ. Loading takes about 3 seconds, it also works without a video card.

**pjass is used.** 158 of 161 stock scripts pass, 160 with `+rb`. `Blz*` calls are caught.

### Stage 1 results
Ready: `import`, `status`, `build`, `find`, `show`, `data find`, `data show`. Usage is in the [README](../README.md).

**We read the archive and map files with our own code, only decompression remains from War3Net.** The reason: War3Net fails where the game accepts the map, and this cannot be fixed from outside.

| Check on 405 client maps and `CHS v7.2` | Stock | Third-party |
|---|---|---|
| the archive opens | 161 of 161 | 238 of 245 (War3Net: 228) |
| `w3e` | 161 of 161 | 222 of 222 |
| `wtg`, if not erased | 161 of 161 | 94 of 96 |
| other files | all | all |

383 maps passed the whole path: import, a build without edits byte for byte, a build with edits, a second import. The tool rejects the other 23 and explains why: 16 were saved by an editor newer than 1.27b, 7 DotA 6.76b-6.79 maps are packed in an unknown way (`SERZ`).

How the tool behaves:
- A file that was not parsed or did not match when written back goes to `raw/` with a note.
- An unknown function in `wtg`: the number of parameters is inferred so that the whole file parses and is written back byte for byte. What was inferred is shown in the notes.
- File names of a protected map are looked up in its script, models and data. Unnamed files stay in the archive.
- Dangerous names from the archive (`..\`, `C:\`) do not escape the project folder.
- After a build the map is read back and compared with the project.

**Checked in the game:** a rebuilt map opens. Not checked: which balance set (`Custom_V1` or `Melee_V0`) the game chooses, this comes from format descriptions.

### Stage 2 results
Ready: `edit`, `check`, `undo`, `redo`, `log`, `help` and the MCP server. Exact operation parameters are in `w3kit help <topic>`, it is the main source.

- A batch is applied completely or not at all. Then the script and references are checked: if there is a new error, nothing is written.
- Errors that were in the map before import do not block work or the build. `check --all` gives the full list.
- The journal keeps the last 100 edits. An interrupted write is rolled back by the next command. Undo does not overwrite a file changed by hand after the edit.
- The type of a field value comes from the client schema, on client maps this matched for 3 million values with 149 exceptions.
- The MCP server is written without an SDK: four methods are needed, an extra dependency does not pay off.

**Acceptance.** A hero, an ability, a footman, an item, a region and a wave trigger were added to (2)EchoIsles through MCP: one batch of 13 operations, 0.2 seconds.

**Corpus check** (`edits` in the tests): on every map an object is created, a unit is placed and moved, a region, a variable and a trigger are added, an existing trigger is changed, the map is built, read back and rolled back byte for byte. 378 of 383 maps passed, including all 161 stock ones. The refusal on 5 third-party maps is correct: the authors removed the paladin or footman, which the test places, from the game tables.

**Not done from the plan:** adding players to an existing map, tech availability. For a unit with drops, a random type or a trigger reference only the position and facing can be changed.

**Checked in the game:** the hero, level, units and waves work. The player did not see the new ability: it was in the map, but the tooltips and icon were left from the base. Now the name and number references in tooltips change automatically, and `edit` warns about the base icon.

### Import, sound and cinematics
- **Files** are in `assets/` by their path inside the map and are written to `imp` with type 13 (full path).
- **Models:** MDX 800 is stored as is, the edit names missing textures. OBJ becomes a static MDX: Stand, Death, attachment points, selection area, portrait camera. An animated model must be prepared outside.
- **Images:** PNG, JPG and BMP become BLP1 with a palette of 256 colors. Smooth gradients show banding, TGA is better then. `icon.add` makes the dimmed `DISBTN` icon.
- **Sound:** WAV PCM and MP3. The tool computes the duration and writes it to `SetSoundDuration`: cinematics rely on it. Music is a `gg_snd_*` string for `PlayMusic`.
- **A cinematic** `cinematic.add` is a list of shots that becomes an ordinary text trigger. It can then be edited by hand with `trigger.set`.
- **Checks:** `check` looks for files from the import list and sounds, model textures, cameras and sounds without code in the script.

`edits` run: a camera, a sound, music and a cinematic were added and removed on 377 of 406 maps. The tool does not accept 23 maps, on 6 the authors removed what the test places.

**Checked in the game:** the `maps/intro` demo works.

### Stage 3 results
Ready: `render map`, `render scene`, `render object` and the MCP tool `render`: a picture and JSON with the place of each object in the frame. Parameters are in `w3kit help render`.

- **Ramps** are drawn as in the client: the slope and side models. The rule is in [map-format.md](map-format.md).
- **Shadows** on ramps are now computed from the sloped surface: agreement with map files near ramps rose from 86% to 95% of cells.
- **Balance set.** The render showed unknown trees on Lost Temple: Reign of Chaos data (`Melee_V0`) was used for TFT maps. Fixed.

**Acceptance.** Through MCP a barracks was placed on a ramp and a footman in a river. The picture shows both, `check` sees only the second. The barracks was moved, `--diff` showed the move.

**Corpus check:** a scheme was drawn for all 385 maps, each in under 6 seconds. A scene was drawn for 24 maps. All cliff and ramp models of stock maps were found.

**Not done:** comparison with reference pictures. `check` does not catch a building that blocks a passage.

### Stage 4 results
Ready: operations `terrain.*`, `doodad.scatter`, `doodad.clear`, commands `new` and `terrain` (in MCP - `map` with `action: new` and the `terrain` tool). Parameters are in `w3kit help terrain`.

- **Automatic recalculation.** After terrain and doodad edits the pathing, shadows, minimap, icons and height of placed objects are updated.
- **Only our own changes.** Pathing and shadows are computed before and after the edit, the difference goes to the file. The author's manual edits outside the brush are intact.
- **Path check.** `terrain` with `path` tells whether a unit can walk from one point to another, `check` warns about cut-off start locations and units in walls. Trees are taken into account.
- **Water.** By default a gentle bank without a cliff, `bank: cliff` makes a drop.
- **A ramp** can only be placed at a straight edge 1 level high. The pattern and cliff type were compared with stock maps.

**Acceptance.** A 64x64 arena from scratch: two plateaus with ramps, a river with a ford, a forest, a hero, waves. Cliffs, water, trees and units were inspected in the 3D scene.

**Checked in the game:** the map opens, ramps, the ability and waves work.

**Accuracy.** The pathing calculation differs from World Editor by 1.6% of cells on average (median 0.76%), shadows match less well. The minimap resembles the editor's picture but is not a copy.

**Corpus check:** on every map brushes change a cliff, heights, water, ground and forest, then a build and a byte-for-byte undo follow. 378 of 384 maps passed, including all 161 stock ones. The refusal on 6 third-party maps is correct: the authors removed the paladin, footman or tree that the test places. Maps from scratch (`new`) are clean on all 16 tilesets.

### Stage 5 results
Dawn Arena: 1-4 players defend an obelisk against 15 waves, waves 5, 10 and 15 have a boss. Four heroes with their own abilities, two shops, revival, a scoreboard, victory and defeat. The sources are in [maps/survival](../maps/survival/), one command builds the map in under 5 seconds.

- **The tool lacked forces and slot control.** `player.set controller` and `force.set` were added, the script is the same as World Editor makes.
- **Logic run.** [simulate.mjs](../tests/arena/simulate.mjs) translates the map script to JS, replaces game functions with stubs and plays matches: hero choice, waves, rewards, death and return, a leaving player, victory, defeat. Combat, unit movement and balance cannot be checked this way.
- **Inspection.** The scheme, the scene and cards of heroes, bosses and abilities were looked through, there is a path from all four gates to the obelisk.

**Checked in the game:** the arena works. Network play and wave difficulty for 2-4 players were not checked separately.

## 12. Risks

| Risk | What we do |
|---|---|
| A map passes the checks but the game does not open it | comparison with stock maps, a manual check at every stage, every such case becomes a rule |
| Pathing is calculated differently from World Editor | comparison with the `wpm` of 161 stock maps |
| Protected maps | `raw` mode; we do not remove protection |
| The agent spends context | few tools, summaries, pages, help on demand |

## 13. Similar projects

All of them can work with an agent but target Reforged.

| Project | What it is | What is useful |
|---|---|---|
| [wc3ctl](https://github.com/GodMephisto/wc3ctl), C#, Apache-2.0 | CLI, editor, MCP with 251 tools | byte-for-byte preservation, the set of checks |
| [wc3-mcp](https://github.com/BenqsXd/wc3-mcp), Python, MIT | MCP, terrain, checking in the game | rules for cliffs and water, reachability check |
| [wc3-forge](https://github.com/StephenSHorton/wc3-forge), Go, GPL-3.0 | an editor with a window and MCP | confirms that mdx-m3-viewer suits the scene |
| [warcraft-3-mcp-server](https://github.com/YElwiddi/warcraft-3-mcp-server), TypeScript, MIT | edits `.w3x` directly | simplicity of the first commands |
| [HiveWE](https://github.com/stijnherfst/HiveWE), C++ | a fast editor with a window | reference for terrain and pathing |
