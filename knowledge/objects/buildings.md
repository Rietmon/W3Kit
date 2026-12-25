# Buildings

**About:** queues, own abilities and placement of buildings.
**Read when:** a building has something besides training, or must stand in an unusual place.
**Source:** object data of the 1.27b client, a test map run in the game.

## A busy building does not cast
**While a building trains or researches, the game refuses orders for its Channel abilities (game).** In a test, 25 of 25 such orders to busy buildings were refused, and none to idle ones. The buttons do not respond to the player either **(forum)**.

- Keep abilities and queues on different buildings: for example, the main building has the abilities, and the barracks train workers.
- If that is impossible, say it in the tooltip, otherwise a dead button looks like a bug.
- While the building itself is being upgraded, expect the same **(untested)**.

| Field | Queue |
|---|---|
| `utra` | trains units |
| `ures` | researches |
| `uupt` | upgrades into |
| `ubui` | builds, this is for workers |

## Where it can be placed
- `upap` - "placement prevented by": the building cannot stand on such ground.
- `upar` - "placement requires": the building can stand only there.

Values **(data)**: `blighted`, `unbuildable`, `unflyable`, `unwalkable`, `unamph`, `unfloat`. Localized names of these two fields can be confusing, go by the codes.

| Example | `upap` | `upar` | Result |
|---|---|---|---|
| Town Hall `htow` | `unbuildable` | - | ordinary ground |
| Ziggurat `uzig` | `unbuildable` | `blighted` | only on blight |
| Naga buildings `nntt`, `nnsg` | `unwalkable` | - | ground and shallow water |

Shallow water is walkable but not buildable, so `unwalkable` alone is what lets a building stand in it. The naga buildings have `upaw` (needs a body of water) = 0.

`upat` is the footprint: a picture where one pixel is a cell of 32 units. `PathTextures\4x4SimpleSolid.tga` is one terrain tile.

## Forum threads on the topic
[abilities and training in one building](https://www.hiveworkshop.com/threads/selectable-training.253410)
