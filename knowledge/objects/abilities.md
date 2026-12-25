# Custom abilities

**About:** an ability whose effect is written in the script, its button and its order.
**Read when:** you make a new ability or arrange buttons.
**Source:** object data of the 1.27b client, a test map with about 150 abilities run in the game.

## Use Channel as the base
`ANcl` (Channel) has no effect of its own: it gives a button, a target, a cost and an event. The script does the rest.

**The stock values do not suit a normal ability, set them all (data):**

| Field | Meaning | Stock | Set |
|---|---|---|---|
| `Ncl1` | follow through time: how long the caster keeps channeling | 180 | 0 |
| `Ncl2` | target: 0 none, 1 unit, 2 point, 3 unit or point | 0 | as needed |
| `Ncl3` | flags: 1 visible, 2 area image, 4 physical, 8 universal, 16 unique | **0, no button** | 1, or 3 with an area |
| `Ncl4` | art duration | 0.98 | 0 |
| `Ncl5` | disable other abilities while casting | 1 | 0 |
| `Ncl6` | base order | `channel` | its own for every ability of the unit |
| `acat`, `atat`, `aeat` | effects | Death Pact | empty or your own |
| `aher` | hero ability with learning | 1 | 0 for a unit or an item |
| `alev` | levels | 3 | as needed |

Flags 1 and 2 are confirmed by working maps, the others only by the list in the client.

```json
[{"op": "object.create", "kind": "ability", "base": "ANcl", "id": "A000", "set": {
  "anam": "Shock", "aher": 0, "alev": 1, "ahky": "Q", "abpx": 0, "abpy": 2,
  "atp1": "Shock (|cffffcc00Q|r)", "aub1": "Deals 100 damage to an enemy.",
  "acat": "", "atat": "", "aeat": "", "aani": "spell",
  "acdn": 8, "amcs": 50, "aran": 600, "atar": "ground,enemy,organic",
  "Ncl1": 0, "Ncl2": 1, "Ncl3": 1, "Ncl4": 0, "Ncl5": 0, "Ncl6": "thunderbolt"}}]
```

```jass
function Trig_Shock_Actions takes nothing returns nothing
    if GetSpellAbilityId() == 'A000' then
        call UnitDamageTarget(GetTriggerUnit(), GetSpellTargetUnit(), 100.0, true, false, ATTACK_TYPE_NORMAL, DAMAGE_TYPE_MAGIC, WEAPON_TYPE_WHOKNOWS)
    endif
endfunction
function InitTrig_Shock takes nothing returns nothing
    set gg_trg_Shock = CreateTrigger()
    call TriggerRegisterAnyUnitEventBJ(gg_trg_Shock, EVENT_PLAYER_UNIT_SPELL_EFFECT)
    call TriggerAddAction(gg_trg_Shock, function Trig_Shock_Actions)
endfunction
```

- **Use `SPELL_EFFECT`.** The mana is paid and the cooldown has started by then. Earlier events also come for casts that are broken later **(forum)**.
- **Always compare `GetSpellAbilityId()`.** The event also comes for abilities cast by helper units, such as a stun from a dummy **(game)**.

## Orders
- **Every ability of one unit needs its own base order.** With equal orders one button starts another ability **(forum)**.
- **The order must match the target type:** an order of an untargeted ability for `Ncl2` = 0, of a unit-targeted one for 1, of a point-targeted one for 2 **(forum)**.
- `IssueImmediateOrder`, `IssueTargetOrder` and `IssuePointOrder` take the string from `Ncl6`.
- `aord` and the other order string fields do not change the order of Channel, `Ncl6` does **(forum)**.

Orders that worked with Channel **(game)**:

| Target | Orders |
|---|---|
| none | `berserk` `thunderclap` `stomp` `roar` `taunt` `voodoo` `whirlwind` `metamorphosis` `animatedead` `spiritwolf` |
| unit | `thunderbolt` `chainlightning` `shadowstrike` `firebolt` |
| point | `blizzard` `flamestrike` `shockwave` `carrionswarm` |

## The command card
4 columns, 3 rows, `abpx` 0-3 and `abpy` 0-2. Two buttons in one cell overlap, and only one of them is visible. Cells the game uses itself **(data)**:

| Cell | Button |
|---|---|
| 0,0 / 1,0 / 2,0 / 3,0 | Move / Stop / Hold / Attack |
| 0,1 | Patrol |
| 3,1 | Hero abilities (red plus) of a hero, Rally of a building |
| 0,2 | Build |
| 3,2 | Cancel |

- A hero needs (3,1) while there are skill points to spend. Leave this cell free on heroes that learn abilities.
- The buttons of the learn screen have their own positions: `arpx` and `arpy`.
- More than 12 buttons do not fit. Move some of them into a [spell book](spellbooks.md).

## Forum threads on the topic
[order of a Channel ability](https://www.hiveworkshop.com/threads/regarding-the-channel-abilitys-order-string.348984/), [another ability is cast instead](https://www.hiveworkshop.com/threads/other-spell-casts-instead-of-the-one-triggered.346770)
