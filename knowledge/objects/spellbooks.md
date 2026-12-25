# Spell books

**About:** the `Aspb` ability, which opens a second command card.
**Read when:** you group buttons or change a unit that has a book.
**Source:** object data of the 1.27b client, test maps run in the game, forums.

## Fields

| Field | Meaning | Stock (data) |
|---|---|---|
| `spb1` | list of abilities | `AEer,Adis,Aroa` |
| `spb2` | shared cooldown | 1 |
| `spb3`, `spb4` | minimum and maximum number of abilities | 3 and 3 |
| `spb5` | base order | `spellbook` |

- Set `spb3` and `spb4` to the real number of abilities and `spb2` to 0, if the cooldowns are separate.
- **Every book needs its own `spb5`.** Books with equal orders on one unit show each other's abilities **(forum)**.
- Abilities inside the book follow the usual rules: their own orders and cells, see [abilities](abilities.md).

```json
[{"op": "object.create", "kind": "ability", "base": "ANcl", "id": "A001", "set": {
   "anam": "Path of fire", "aher": 0, "alev": 1, "abpx": 0, "abpy": 0, "atp1": "Path of fire", "aub1": "Choose fire.",
   "Ncl1": 0, "Ncl2": 0, "Ncl3": 1, "Ncl4": 0, "Ncl5": 0, "Ncl6": "berserk"}},
 {"op": "object.create", "kind": "ability", "base": "ANcl", "id": "A002", "set": {
   "anam": "Path of ice", "aher": 0, "alev": 1, "abpx": 1, "abpy": 0, "atp1": "Path of ice", "aub1": "Choose ice.",
   "Ncl1": 0, "Ncl2": 0, "Ncl3": 1, "Ncl4": 0, "Ncl5": 0, "Ncl6": "thunderclap"}},
 {"op": "object.create", "kind": "ability", "base": "Aspb", "id": "A003", "set": {
   "anam": "Choice", "atp1": "Choose a path", "aub1": "Opens the choice.",
   "spb1": "A001,A002", "spb2": 0, "spb3": 2, "spb4": 2, "spb5": "absorb"}}]
```

## Traps
- **An order from the script does not press a button inside a book (game).** `IssueImmediateOrder` is refused, while a mouse click on the same button works. Call the function behind the button directly, for computer players and for automatic tests too.
- **Close the book before removing the unit or the book (game).** If the unit is replaced while its book is open, the command card stays empty for every unit the player selects, and Esc does not help. Cancel once for every level of nesting:

```jass
function CloseBook takes player p returns nothing
    if GetLocalPlayer() == p then
        call ForceUICancel()
    endif
endfunction
```

- `ForceUICancel` acts like Esc: it also cancels a target selection. Call it only for a player who has this unit selected.
- **Do not remove the book in the event of its own button (untested).** Do it a moment later from a timer. We did not check what happens otherwise.

## Forum threads on the topic
[theory of spell books](https://www.hiveworkshop.com/threads/the-theory-behind-spellbooks.228604), [two books on one unit](https://www.hiveworkshop.com/threads/2-spell-books-problem.168636)
