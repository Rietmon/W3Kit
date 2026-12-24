// Map settings, players, teams and the global variables of the script.

const heroStarts = [[-128, -640], [128, -640], [-256, -512], [256, -512]];

export const players = [
  {
    op: 'map.set', name: 'Dawn Arena', author: 'w3kit', melee: false,
    description: 'Survival for 1-4 players. Defend the obelisk against 15 waves.', recommended: '1-4 players',
    loadingTitle: 'Dawn Arena', loadingSubtitle: '15 waves, one obelisk',
    loadingText: 'Pick a hero and defend the obelisk in the center of the arena. Every fifth wave is led by a boss. A fallen hero returns, the obelisk does not.',
  },
  // Slots 0-3 are people, 4 owns the obelisk, 5 owns the enemies.
  ...heroStarts.map((start, slot) => ({ op: 'player.set', slot, start, race: 'human' })),
  { op: 'player.set', slot: 4, name: 'Obelisk', controller: 'computer', start: [0, 320], race: 'human' },
  { op: 'player.set', slot: 5, name: 'Abyss Horde', controller: 'computer', start: [0, 2720], race: 'undead' },
  { op: 'force.set', forces: [{ name: 'Defenders', players: [0, 1, 2, 3, 4] }, { name: 'Horde', players: [5] }] },
];

const declare = (types, more) => Object.entries(types)
  .flatMap(([type, names]) => names.map(name => ({ op: 'variable.add', name, type, ...more })));

// In the script they have the udg_ prefix: Wave becomes udg_Wave.
export const variables = declare({
  integer: ['Wave', 'Alive', 'GateShift'],
  boolean: ['Over', 'Fighting'],
  unit: ['Crystal'],
  group: ['Enemies'],
  timer: ['NextTimer'],
  timerdialog: ['NextDialog'],
  multiboard: ['Board'],
});

// Indexed by player, except HeroType and HeroName (hero), Gate (side) and PickButton (player * 4 + hero).
export const arrays = declare({
  unit: ['Hero'],
  timer: ['Revive'],
  dialog: ['Pick'],
  button: ['PickButton'],
  integer: ['HeroType', 'Kills'],
  string: ['HeroName'],
  rect: ['Gate'],
}, { array: true });
