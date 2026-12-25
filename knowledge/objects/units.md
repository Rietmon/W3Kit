# Units and gameplay constants

**About:** small unit facts that are easy to get wrong.
**Read when:** you make a unit or a hero, or change global rules.
**Source:** object data and constants of the 1.27b client, `w3kit render`.

## Units
- **Movement `umvt` (data):** `foot`, `horse`, `fly`, `hover`, `float` (water only), `amph` (land and water).
- **The first letter of a hero code is a capital,** see [texts and ids](texts-and-ids.md).
- **Tint `uclr`, `uclg`, `uclb` multiplies the texture.** It can only darken: a dark or strongly colored model barely changes. Compare with `w3kit render object`, and take another model if the difference is not visible. The rule comes from our renderer and was not measured in the game **(untested)**.
- **Model variants:** some models have a second set of animations with the word `Alternate`, for example a hero in another shape. `uani` = `alternate` makes a unit always use it **(data)**.
- **Flying height of a ground unit:** `SetUnitFlyHeight` does nothing until the unit has had the `Amrf` ability. Adding and removing it at once is enough **(forum)**.

## Gameplay constants
Stock values **(data)**. Change them with `constant.set`, the file is `misc`.

| Constant | Stock | Meaning |
|---|---|---|
| `MaxHeroLevel` | 10 | the highest hero level |
| `MaxUnitSpeed`, `MinUnitSpeed` | 400, 150 | limits of movement speed |
| `HeroExpRange` | 1200 | distance at which heroes get experience |
| `NeedHeroXP` | 200 | experience for level 2 |
| `StrHitPointBonus` | 25 | health per strength |
| `StrRegenBonus` | 0.05 | health regeneration per strength |
| `IntManaBonus` | 15 | mana per intelligence |
| `AgiDefenseBonus` | 0.30 | armor per agility |
| `AgiAttackSpeedBonus` | 0.02 | attack speed per agility |
| `DefenseArmor` | 0.06 | how much one point of armor reduces damage |
| `CreepCallForHelp` | 600 | radius in which creeps join a fight |
| `GuardDistance`, `MaxGuardDistance` | 600, 1000 | how far creeps chase |
| `PawnItemRate` | 0.50 | share of the price when selling an item |
| `ChanceToMiss` | 0.25 | miss chance when attacking uphill |

```json
[{"op": "constant.set", "key": "MaxHeroLevel", "value": "20"}]
```
