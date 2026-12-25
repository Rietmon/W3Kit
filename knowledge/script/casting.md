# Orders and casting

**About:** what happens between an order and the effect, and what breaks it.
**Read when:** the script or a computer player casts abilities, or the script moves units.
**Source:** test maps run in the 1.27b client, object data, forums.

## An accepted order is not a cast
`IssueImmediateOrder` and the others return `true` when the order is accepted. The effect comes later:

1. the unit comes into range and turns;
2. the casting time of the ability passes (`acas`);
3. the **cast point** of the unit passes (`ucpt`), the wind-up part of its animation;
4. `EVENT_PLAYER_UNIT_SPELL_EFFECT`: mana is paid, the cooldown starts, the effect begins.

**The cast point exists even when the casting time is 0.** Stock heroes **(data)**:

| Hero | `ucpt`, seconds |
|---|---|
| Paladin `Hpal` | 0.5 |
| Death Knight `Udea` | 0.452 |
| Archmage `Hamg`, Blademaster `Obla`, Demon Hunter `Edem` | 0.3 |

For an instant reaction lower `ucpt` of the unit, not only `acas` of the ability **(untested)**.

## What breaks a cast before the effect
There is no message, no mana cost and no cooldown, and the script gets no error:
- `SetUnitPosition`: it stops the current order **(forum)**. In a test map a delayed teleport hit the cast point of the next ability: the order was accepted, the effect never came **(game)**. That the teleport was the reason was confirmed only in a simulation;
- a new order, including a repeated attack or move order **(forum)**;
- a stun, sleep or transformation **(forum)**.

`SetUnitX` and `SetUnitY` do not stop the order **(forum)**. They do not look for a free place, so a unit can get stuck.

## Rules
- **Success is the event, not the returned value.** Set a mark in `SPELL_EFFECT` and check it.
- **After ordering a cast leave the unit alone for about a second.** A computer player that repeats its attack orders all the time breaks a good part of its own casts: 35-40% in a simulation.
- **Before moving a unit from a timer check that it is not casting.** Otherwise a delayed effect of one ability breaks the next one. `GetUnitCurrentOrder(u)` returns the order of the ability during the cast **(untested)**.
- An ability that "works only the second time" is often this case: look for what moved, stunned or ordered the unit half a second earlier.
- A script cannot press a button inside a [spell book](../objects/spellbooks.md), and a [busy building](../objects/buildings.md) refuses orders.

## Forum threads on the topic
[moving a unit without breaking its order](https://www.hiveworkshop.com/threads/move-unit-without-disrupting-its-orders.237955/), [casting time and cast point](https://www.hiveworkshop.com/threads/does-casting-time-and-cast-point-stack.226163/), [cast events](https://www.hiveworkshop.com/threads/gui-event-finishes-casting-vs-begins-the-effect-of-an-ability.279471/)
