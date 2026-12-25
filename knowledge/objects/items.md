# Items

**About:** items with a click and items that give abilities.
**Read when:** you make a usable item or an artifact.
**Source:** object data of the 1.27b client, 194 existing maps, a test map run in the game.

## An item with a click
Take a potion as the base (`phea`): it already has everything a click needs.

| Field | Meaning | Value |
|---|---|---|
| `iabi` | abilities | your ability |
| `iusa` | actively used | 1 |
| `iuse` | charges | 1 or more |
| `iper` | disappears when the charges run out | 1 |
| `ipow` | used at once when picked up | 0 |
| `idro` | can be dropped | 1, with 0 the player cannot get rid of the item **(game)** |
| `icid` | cooldown group | your ability. The stock potion has `AIhe`, all items with the same value share one cooldown |

- **Channel works on items (game),** 43 of 194 maps do it **(maps)**. The ability needs `aite` 1, `aher` 0 and the rest as in [abilities](abilities.md).
- An item needs a carrier with an inventory: `AInv` for heroes.

```json
[{"op": "object.create", "kind": "ability", "base": "ANcl", "id": "A004", "set": {
   "anam": "Horn", "aher": 0, "aite": 1, "alev": 1, "acat": "", "atat": "", "aeat": "",
   "Ncl1": 0, "Ncl2": 0, "Ncl3": 1, "Ncl4": 0, "Ncl5": 0, "Ncl6": "howlofterror"}},
 {"op": "object.create", "kind": "item", "base": "phea", "id": "I000", "set": {
   "unam": "Horn", "utip": "Horn", "utub": "Click to call for help.", "ides": "Calls for help.",
   "iabi": "A004", "icid": "A004", "iusa": 1, "iuse": 1, "iper": 1, "idro": 1, "ureq": ""}}]
```

## Reacting to the click
- `EVENT_PLAYER_UNIT_USE_ITEM` with `GetManipulatedItem()` tells which item was used **(game)**.
- The ability of the item also sends `EVENT_PLAYER_UNIT_SPELL_EFFECT` **(untested)**. Use one of the two events, not both.
- A click is an order with a number from 852008 to 852013 for slots 1-6 **(game)**. If there is no such order in a replay, the button itself is dead.

## The button is dead
**First check that the ability of the item exists in the game.** An item whose ability was lost during loading looks normal, but gives no bonus and does not react to clicks. The usual reason is a [text that is too long](texts-and-ids.md) in another ability. Changing the base, the order or the fields of the item does not help then.
