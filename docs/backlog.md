# w3kit backlog

**English** | [Русский](ru/backlog.md)

Postponed tasks. Finished ones are removed from here, results are in [design.md](design.md).

## Balance check
**Why:** in a map with many custom units, items and abilities an imbalance is not visible until you play.

- [ ] **Comparison:** all units, heroes and items of the map in one table - damage, survivability, value for gold. Outliers are marked.
- [ ] **Waves:** how long a hero of a given level needs to kill a wave, whether they survive, whether there is enough gold.
- [ ] **Battles:** play them out many times and show who beats whom.

**Limits:** abilities with custom scripts have to be described with numbers separately. Comfort, AI behavior and player skill cannot be checked this way.

## Modules for big maps
**Why:** JASS can do everything, but a large script is hard to maintain.

- No modules: every system has its own globals and long names, function order is kept by hand, it is easy to break someone else's system.
- No structures: data of heroes, items and waves lies in parallel arrays, so there is more code.
- Little logic checking: pjass finds errors in the code, not in the rules. Only the arena can play matches on stubs.

**What to do**
- [ ] Each system in its own file, the tool assembles them into one `war3map.j` in the right order.
- [ ] Names and globals of a module do not clash with others.
- [ ] Data as records instead of parallel arrays.
- [ ] Logic tests on stubs for any map. The base is [simulate.mjs](../maps/survival/simulate.mjs).

**When:** before the first big map.
