# w3kit

**English** | [Русский](README.ru.md)

A Warcraft III map editor for AI agents: a command line tool and an MCP server. The agent builds the whole map - terrain, units, abilities, triggers, cinematics, settings - checks it and looks at it in pictures. Neither the game nor World Editor is launched.

- **Target:** the original client, patch 1.27b (The Frozen Throne). Reforged is not supported.
- **Works with:** new maps from scratch and existing `.w3x` / `.w3m` maps.
- **Safe:** the game folder is only read, the source map is never changed, every edit can be undone.

![In-game view of a demo map rendered by w3kit](docs/img/scene.jpg)

| Scheme with coordinates | Object card |
|---|---|
| ![Top-down scheme of the map](docs/img/map.png) | ![Card of a custom hero](docs/img/object.png) |

This is what the agent sees: the demo map [Dawn Arena](maps/survival/), drawn by w3kit. Names of standard objects come from the client, here it is a Russian one.

## What it can do
| Area | Features |
|---|---|
| Terrain | hills, cliffs, ramps, water, ground types, forests; pathing, shadows and minimap are recalculated automatically |
| Objects | custom units, heroes, items, abilities, buffs, upgrades, doodads |
| Placement | units, items, doodads, regions, cameras, start locations |
| Logic | JASS triggers and variables; the script is checked with pjass |
| Your own files | models (MDX, static OBJ), textures and icons (PNG, JPG), sound (WAV, MP3) |
| Cinematics | camera flights, portraits, voice lines, skip with Esc |
| Pictures | top-down scheme with coordinates, in-game 3D view, object cards |
| Checks | script, references, missing files, blocked units, unreachable start locations |

## Requirements
- Windows
- [.NET SDK 10](https://dotnet.microsoft.com/download)
- Warcraft III 1.27b with The Frozen Throne, your own copy. The tool reads unit data, models and textures from it
- Edge or Chrome for 3D pictures. Everything else works without a browser
- Node.js, only to build the two demo maps

## Install
```powershell
git clone https://github.com/Rietmon/W3Kit.git
```
```powershell
cd W3Kit
```
```powershell
dotnet build w3kit.sln -c Release
```

Tell the tool where the game is: create a file `w3kit.local.json` in the repository root.
```json
{"game": "D:/Games/Warcraft III"}
```
The `W3KIT_GAME` variable and the `--game` option do the same.

The program is `src/W3Kit.Cli/bin/Release/net10.0/w3kit.exe`. Below it is called just `w3kit`: add its folder to `PATH` or use the full path. To check that everything works:
```powershell
w3kit data find footman
```

## Use it with an AI agent
Add the MCP server to your agent. For Claude Code it is a `.mcp.json` file in the folder you work in:
```json
{"mcpServers": {"w3kit": {"command": "C:/path/to/W3Kit/src/W3Kit.Cli/bin/Release/net10.0/w3kit.exe", "args": ["mcp"]}}}
```
Restart the agent and ask in plain words:

> Create a 64x64 map in C:/maps/arena: a plateau in the middle with two ramps, a river in the east and a forest around. Add a hero with a custom ability and a wave of enemies every 30 seconds. Look at the result and build the map.

The agent gets 9 tools: `map`, `find`, `data`, `edit`, `terrain`, `render`, `check`, `history`, `help`. It reads the details from `help` on its own.

## Use it by hand
**1. Create a map or unpack an existing one.** A map becomes a folder with text files.
```powershell
w3kit new maps/arena --size 64x64 --tileset L --players 2 --name "My Arena"
```
```powershell
w3kit import MyMap.w3x maps/mymap
```

**2. Describe the edits** in a file, for example `ops.json`:
```json
{"summary": "hill, guardian and his spawn", "ops": [
  {"op": "terrain.raise", "circle": [0, 0, 600], "by": 128},
  {"op": "object.create", "kind": "unit", "id": "h000", "base": "hfoo", "set": {"unam": "Guardian", "uhpm": 650}},
  {"op": "region.add", "name": "spawn", "rect": [-256, 1024, 256, 1536]},
  {"op": "unit.add", "type": "h000", "owner": 0, "at": [0, 0], "facing": 270}
]}
```

**3. Apply them.** Either everything is applied or nothing is: if an edit breaks the map, it is rejected with an explanation.
```powershell
w3kit edit ops.json -p maps/arena
```

**4. Look at the result.** Pictures are saved to `maps/arena/build/render/`.
```powershell
w3kit render map -p maps/arena
```
```powershell
w3kit render scene -p maps/arena --at 0,0
```

**5. Check and build.** The map appears in `maps/arena/build/`. Copy it to the `Maps` folder of the game and play.
```powershell
w3kit check -p maps/arena
```
```powershell
w3kit build -p maps/arena
```

## Commands
| Command | What it does |
|---|---|
| `new <folder>` | an empty map from scratch |
| `import <map.w3x> <folder>` | unpack a map into a project folder |
| `status` | summary and what has changed |
| `find [text]`, `show <what>` | search inside the map, print one record in full. `--near x,y,radius` shows what stands nearby |
| `data find <text>`, `data show <id>` | search the data of the game itself |
| `edit <ops.json>` | a batch of edits, `--dry-run` only shows the result |
| `terrain` | terrain as text; `--path x,y,x,y` tells whether a unit can get through |
| `render map` / `scene` / `object <id>` | scheme, in-game view, object card; `--diff N` shows what changed after edit N |
| `check` | problems that appeared after import, `--all` shows everything |
| `undo`, `redo`, `log` | edit history |
| `build` | assemble the `.w3x` |
| `help <topic>` | all operations with parameters and examples |
| `mcp` | MCP server |

- `-p <folder>` selects the project, `--json` gives machine-readable output. The full list of options is in `w3kit --help`.
- Help topics: `edit`, `objects`, `placement`, `terrain`, `triggers`, `assets`, `cinema`, `settings`, `render`.
- **Names of game objects** come from your client, so a localized client also finds localized names.
- Project files can be edited by hand too. But change placement, regions and triggers with `edit`: the game runs `script/war3map.j`, and only operations keep it up to date.

## Demo maps
Two finished maps show what w3kit can do and how a map is described in code. Both are built from scratch by one command, the result appears in `out/`.

| | Map | Shows |
|---|---|---|
| ![Dawn Arena](docs/img/scene.jpg) | **[Dawn Arena](maps/survival/)**<br>Survival for 1-4 players: 15 waves, three bosses, four heroes, two shops | terrain, custom units, abilities and items, JASS triggers |
| ![The Shrine](docs/img/shrine.jpg) | **[The Shrine](maps/intro/)**<br>A small scene with a voiced intro | your own model, icon and sounds, cameras, a cinematic |

```powershell
node maps/survival/make.mjs
```
```powershell
node maps/intro/make.mjs
```

## Limitations
- Balance, combat and enemy behavior cannot be checked without the game. Play the map before you share it.
- GUI triggers made of blocks are kept, but can only be replaced with JASS text. vJass is not supported.
- Animated models must be prepared in another program: an OBJ becomes a static model.
- `check` does not notice a building that blocks a passage. It is visible in the picture.
- There are no operations yet for adding players to an existing map or for tech availability.
- Maps saved by an editor newer than 1.27b are rejected.

## More documentation
- [docs/design.md](docs/design.md) - architecture, decisions and test results
- [docs/map-format.md](docs/map-format.md) - the 1.27b map format and mistakes in public specifications
- [knowledge/](knowledge/README.md) - engine rules for map makers and AI agents: abilities, items, casting, limits, crashes
- [docs/backlog.md](docs/backlog.md) - what is planned

## Tests
```powershell
tests/W3Kit.Tests/bin/Release/net10.0/W3Kit.Tests.exe "<game folder>"
```
This checks the file codecs on every map of your client, about 20 seconds. The first argument selects another set:

| Argument | What it checks | Time |
|---|---|---|
| `new` | maps from scratch on every tileset | under a minute |
| `projects:1/4` | import, build and import again, a quarter of the maps | 45 seconds |
| `edits:1/8` | a batch of edits on every map, one eighth of them | about a minute |
| `render:1/8` | pictures, one eighth of the maps | about a minute |

The script of Dawn Arena has its own check: matches are played on stubs, without the game. Build the map first.
```powershell
node tests/arena/simulate.mjs
```

## License
w3kit is free software under the [GNU General Public License v3.0](LICENSE) or any later version. You can use, change and share it; if you distribute a modified version, share its source code under the same license.

Third-party parts keep their own licenses:

| Part | License | Where |
|---|---|---|
| [pjass](https://github.com/lep/pjass) release-2026-10-13 | BSD 2-Clause | [tools/pjass](tools/pjass/), checked by SHA-256, another build will not work |
| [mdx-m3-viewer](https://github.com/flowtsohg/mdx-m3-viewer) 5.12.0 | MIT | [Render/web](src/W3Kit.Core/Render/web/) |
| [War3Net.IO.Compression](https://github.com/Drake53/War3Net) | MIT | NuGet |
| System.Drawing.Common | MIT | NuGet |

Maps you make with w3kit are yours, the tool's license does not apply to them. The repository contains no game files; the game art in the screenshots belongs to Blizzard Entertainment. Warcraft III is a trademark of Blizzard Entertainment; this project is not affiliated with Blizzard.
