# w3kit knowledge library

Rules of the Warcraft III 1.27b engine that cost time to find out: how to build abilities, items and buildings, what the game refuses without a message, how to find the cause of a crash. For people and AI agents who make maps.

Only objective engine behavior is here. Game design, level design and balance are not. File layouts are in [docs/map-format.md](../docs/map-format.md), commands are in `w3kit help`.

Revision: 2026-12-25.

## How to use
1. Making something new: find the topic in the table below and read that one article before you start.
2. Something does not work in the game: start from the symptom table.

Do not read everything in a row.

## Topics

| Article | Read it when |
|---|---|
| [objects/abilities.md](objects/abilities.md) | you make an ability with your own effect, place buttons on the command card |
| [objects/spellbooks.md](objects/spellbooks.md) | you group buttons in a spell book, change or remove a unit that has one |
| [objects/items.md](objects/items.md) | you make an item with a click, an item that gives an ability |
| [objects/buildings.md](objects/buildings.md) | a building trains, researches or has its own abilities; a building stands on water or blight |
| [objects/units.md](objects/units.md) | movement types, tint, model variants, gameplay constants |
| [objects/texts-and-ids.md](objects/texts-and-ids.md) | you write long descriptions or choose object codes |
| [script/casting.md](script/casting.md) | the script orders units to cast or moves them |
| [script/threads.md](script/threads.md) | large loops, initialization, code that stops halfway |
| [terrain/passability.md](terrain/passability.md) | cliffs, ramps and passages |
| [debugging/crashes.md](debugging/crashes.md) | the game crashes |
| [debugging/self-check-map.md](debugging/self-check-map.md) | it works on paper but not in the game, and you need a fact from the engine |

## Start from the symptom

| Symptom | Likely cause |
|---|---|
| crash at the very end of loading | an object code that differs from a stock one only in letter case: [texts-and-ids](objects/texts-and-ids.md) |
| some abilities are missing on units, items give nothing and do not react to clicks | a text longer than 1023 bytes earlier in the same file: [texts-and-ids](objects/texts-and-ids.md) |
| a new ability has no button | the visible flag of Channel is off: [abilities](objects/abilities.md) |
| a button of a building is dead or its order is refused, but only at times | the building is training or researching: [buildings](objects/buildings.md) |
| the order returned `true`, but there is no effect, no mana cost and no cooldown | the cast was broken during the cast point: [casting](script/casting.md) |
| pressing one button casts another ability, or two books show the same content | equal base orders: [abilities](objects/abilities.md), [spellbooks](objects/spellbooks.md) |
| the command card is empty, even Move and Attack are gone | a unit was removed while its spell book was open: [spellbooks](objects/spellbooks.md) |
| a part of the script silently did not run | the thread was stopped: [threads](script/threads.md) |
| state is one step behind after giving experience | the level event ran inside the call: [threads](script/threads.md) |
| two plateaus touch, but units cannot pass | the cliffs meet only at a corner: [passability](terrain/passability.md) |

## How sure we are
Every fact carries a mark. Prefer a stronger one, and do not repeat a weak one as proven.

| Mark | Meaning |
|---|---|
| **(game)** | seen in a real 1.27b client |
| **(data)** | read from the data files of the client |
| **(maps)** | counted over existing maps |
| **(forum)** | reported by the community, not checked by us |
| **(untested)** | our assumption or a precaution |

## Adding knowledge
- **Only general rules.** They must hold for any map. No game or level design, no balance, no content or names of a particular map, no local paths.
- **One article - one topic.** A new article gets a row in the table above. A new symptom gets a row in the symptom table.
- **An article starts with a header:** what it is about, when to read it, where the facts come from.
- **Every fact has a mark.** When a fact is confirmed in the game, change the mark. When it turns out wrong, delete it.
- **Write knowledge, not history:** the rule, the numbers, the reason, the workaround.
- **Refuted ideas are knowledge too,** if someone is likely to try them again.
- **Do not repeat** `docs/map-format.md` and `w3kit help`, link to them.
- **If a mistake can be found automatically,** add a rule to `w3kit check` as well and name it in the article.
- Examples must pass `w3kit check`. English, relative links, a plain hyphen instead of a dash.
