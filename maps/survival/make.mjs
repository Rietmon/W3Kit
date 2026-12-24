// Dawn Arena: a survival map for 1-4 players, built from scratch.
// Run: node maps/survival/make.mjs [project folder] [map.w3x]
//
// data/*.mjs    what the map consists of: terrain, heroes, enemies, shops, players
// script/*.j    how the match goes: hero choice, waves, rewards, victory and defeat
import fs from 'node:fs';
import path from 'node:path';
import { createProject, out } from '../project.mjs';
import { enemies } from './data/enemies.mjs';
import { heroes, spells } from './data/heroes.mjs';
import { arrays, players, variables } from './data/setup.mjs';
import { buildings, itemAbilities, items } from './data/shops.mjs';
import { forest, land, placement } from './data/terrain.mjs';

const folder = path.resolve(process.argv[2] ?? path.join(out, 'survival'));
const file = path.resolve(process.argv[3] ?? path.join(out, 'w3kit-survival.w3x'));

// Triggers are added in this order, so a file may only call functions of the files before it.
const triggers = ['Common', 'Board', 'Heroes', 'Waves', 'Finish', 'Start'].map(name => ({
  op: 'trigger.add', name, category: 'Arena',
  text: fs.readFileSync(path.join(import.meta.dirname, 'script', `${name}.j`), 'utf8'),
}));

const map = createProject(folder, { name: 'Dawn Arena', tileset: 'F', players: 6 });
map.edit('players', players);
map.edit('terrain', land);
map.edit('objects', [...spells, ...heroes, ...enemies, ...itemAbilities, ...items, ...buildings]);
map.edit('placement', placement);
map.edit('forest', forest); // after placement: trees keep clear of units
map.edit('script', [...variables, ...arrays, ...triggers]);
map.build(file);
