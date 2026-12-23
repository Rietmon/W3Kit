// Builds the survival arena from scratch with w3kit: node maps/survival/make.mjs [project folder] [map.w3x]
// Balance lives in the tables below, logic lives in script/*.j.
import {execFileSync} from 'child_process'; import fs from 'fs'; import path from 'path'; import os from 'os';
const here = import.meta.dirname, root = path.resolve(here, '../..'), exe = path.join(root, 'src/W3Kit.Cli/bin/Release/net10.0/w3kit.exe');
const project = path.resolve(process.argv[2] ?? path.join(root, 'out/survival')), output = path.resolve(process.argv[3] ?? path.join(root, 'out/w3kit-survival.w3x'));
const run = (...a) => { try { return JSON.parse(execFileSync(exe, [...a, '--json'], {cwd: root, encoding: 'utf8', maxBuffer: 1 << 26})); } catch (e) { console.error(e.stdout || e.message); process.exit(1); } };
const edit = (summary, ops) => { const f = path.join(os.tmpdir(), `w3kit-ops-${process.pid}.json`); fs.writeFileSync(f, JSON.stringify({summary, ops})); const r = run('edit', f, '-p', project); fs.rmSync(f); console.log(`${summary}: ${ops.length} operations`, (r.warnings ?? []).join('\n  ')); };
const icon = n => `ReplaceableTextures\\CommandButtons\\BTN${n}.blp`, gold = s => `|cffffcc00${s}|r`;

// ---------- terrain: plateau with the obelisk, four ramps, roads to the gates ----------
const C = [0, -256], roads = [[[0, 2944], [0, 700]], [[3200, -256], [900, -256]], [[0, -3456], [0, -1200]], [[-3200, -256], [-900, -256]]];
const corners = [[1900, 1650], [1900, -2150], [-1900, -2150], [-1900, 1650]];
const land = [
  {op: 'terrain.cliff', rect: [-1152, -896, 1152, 384], level: 3}, {op: 'terrain.cliff', rect: [-640, -1408, 640, 896], level: 3}, {op: 'terrain.cliff', rect: [-896, -1152, 896, 640], level: 3},
  {op: 'terrain.ramp', at: [0, 960], width: 512, up: 'south'}, {op: 'terrain.ramp', at: [0, -1472], width: 512, up: 'north'},
  {op: 'terrain.ramp', at: [1216, -256], width: 512, up: 'west'}, {op: 'terrain.ramp', at: [-1216, -256], width: 512, up: 'east'},
  {op: 'terrain.water', circle: [1900, 1650, 480]}, {op: 'terrain.water', circle: [-1900, -2150, 480]},
  {op: 'terrain.raise', circle: [-1900, 1650, 700], by: 140}, {op: 'terrain.raise', circle: [1900, -2150, 700], by: 140},
  {op: 'terrain.noise', all: true, height: 24, size: 900, seed: 11}, {op: 'terrain.flatten', circle: [...C, 1000]},
  {op: 'terrain.tile', all: true, tile: 'Fgrd', density: .35, seed: 3}, {op: 'terrain.tile', circle: [...C, 1050], tile: 'Fdrg', density: .8, seed: 4}, {op: 'terrain.tile', circle: [...C, 420], tile: 'Frok'},
  ...roads.map(path => ({op: 'terrain.tile', path, width: 384, tile: 'Fdrt'})), ...roads.map((path, i) => ({op: 'terrain.tile', path, width: 640, tile: 'Fdro', density: .3, seed: 20 + i})),
];
const wall = [[-3328, 2500, -500, 3072], [500, 2500, 3328, 3072], [-3328, -3584, -500, -3050], [500, -3584, 3328, -3050], [-3328, -3050, -2800, -800], [-3328, 300, -2800, 2500], [2800, -3050, 3328, -800], [2800, 300, 3328, 2500]];
const forest = [...wall.map((rect, i) => ({op: 'doodad.scatter', rect, types: ['FTtw'], density: .85, seed: 30 + i})), ...[corners[1], corners[3]].map((c, i) => ({op: 'doodad.scatter', circle: [...c, 560], types: ['FTtw'], density: .55, seed: 50 + i})),
  ...corners.map((c, i) => ({op: 'doodad.scatter', circle: [...c, 900], types: ['LRrk', 'ZPsh', 'ZPfw'], density: .16, seed: 60 + i})), ...[[[-300, 1500]], [[300, 1500]], [[-300, -2010]], [[300, -2010]], [[1760, 44]], [[1760, -556]], [[-1760, 44]], [[-1760, -556]]].map(([at]) => ({op: 'doodad.add', type: 'LOtz', at}))];

// ---------- abilities and heroes ----------
const levels = [1, 2, 3], spell = (id, base, name, key, x, ico, text, field, values, more = {}) => ({op: 'object.create', kind: 'ability', id, base, set: {
  anam: name, atp1: levels.map(n => `${name}, [${gold('Level ' + n)}] (${gold(key)})`), aub1: levels.map(n => text(`<${id},${field}${n}>`)),
  aret: `${name}, [${gold('Level %d')}] (${gold(key)})`, arut: `${text('more')}|n|n${levels.map(n => `${gold('Level ' + n)} - <${id},${field}${n}> damage.`).join('|n')}`.replace('more.', 'much more'),
  ahky: key, arhk: key, abpx: x, arpx: x, aart: icon(ico), arar: icon(ico), ...values, ...more}});
const spells = [
  spell('A001', 'AHtc', 'Dawn Flash', 'C', 1, 'InnerFire', d => `Light flares around the hero: nearby enemies take ${d} damage and are slowed for a while.`, 'DataA', {Htc1: [80, 140, 210], amcs: [60, 60, 60], acdn: [7, 6, 5]}),
  spell('A002', 'AUfn', 'Ice Judgement', 'N', 1, 'BreathOfFrost', d => `An ice blast: the target and all enemies around it take ${d} damage and are slowed.`, 'DataA', {Ufn1: [70, 130, 200], Ufn2: [70, 70, 70], aare: [250, 275, 300], amcs: [80, 80, 80], acdn: [7, 7, 7]}),
  spell('A003', 'AOsh', 'Cleaving Wave', 'W', 0, 'CleavingAttack', d => `A wave from the blade deals ${d} damage to every ground enemy in its path.`, 'DataA', {Osh1: [85, 150, 225], amcs: [70, 70, 70], acdn: [7, 7, 7]}),
  spell('A004', 'AEfk', 'Moon Fan', 'V', 0, 'UpgradeMoonGlaive', d => `A fan of moon blades deals ${d} damage to every enemy near the hero.`, 'DataA', {Efk1: [75, 130, 195], Efk2: [600, 1100, 1700], amcs: [75, 75, 75], acdn: [8, 8, 8]}),
];
const hero = (id, base, name, own, list, set, about) => ({op: 'object.create', kind: 'unit', id, base, set: {unam: name, upro: [own], upru: 1, uhab: list, utip: name, utub: about, ...set}});
const heroes = [
  hero('H001', 'Hpal', 'Dawn Guardian', 'Aurelius', ['AHhb', 'A001', 'AHad', 'AHav'], {uhpm: 200, ua1b: 8, umvs: 290}, 'A sturdy warrior: heals, strikes with light around himself and strengthens allied armor.'),
  hero('H002', 'Hamg', 'Ice Enchantress', 'Selvira', ['AHbz', 'A002', 'AHab', 'AHpx'], {uhpm: 200, ua1b: 6, umdl: 'units\\human\\Jaina\\Jaina', uico: icon('Jaina'), umpm: 50}, 'A ranged mage: blizzard, ice blast and fast mana for everyone.'),
  hero('O001', 'Obla', 'Blade Master', 'Kaedro', ['A003', 'AOmi', 'AOcr', 'AOww'], {uhpm: 200, ua1b: 4}, 'A fast fighter: blade wave, mirror images and critical strikes.'),
  hero('E001', 'Emoo', 'Moon Huntress', 'Illane', ['A004', 'AHfa', 'AEar', 'AEsf'], {uhpm: 200, ua1b: 8}, 'A marksman: fire arrows, a fan of blades and starfall.'),
];

// ---------- enemies: id, base, name, hit points, damage, cooldown, armor, level, speed, gold, extras ----------
const foes = [
  ['n001', 'nzom', 'Risen Dead', 130, 4, 1.5, 0, 1, 230, 12], ['n002', 'nspr', 'Crypt Spider', 150, 6, 1.4, 0, 1, 270, 13], ['n003', 'nska', 'Bone Archer', 140, 8, 1.8, 0, 2, 260, 14], ['n004', 'ugho', 'Ghoul', 240, 10, 1.4, 0, 2, 280, 15, {uabi: []}],
  ['n005', 'uabo', 'The Butcher', 1500, 28, 1.9, 2, 6, 240, 200, {usca: 1.6, uabi: ['ACbh'], ussc: 3}], ['n006', 'nsko', 'Bone Reaver', 330, 15, 1.4, 1, 3, 270, 18], ['n007', 'ucry', 'Web Weaver', 300, 17, 2, 0, 3, 260, 19, {uabi: []}], ['n008', 'npfl', 'Rabid Beast', 330, 17, 1.35, 1, 3, 340, 20],
  ['n009', 'nvdg', 'Abyss Spawn', 450, 22, 1.7, 1, 4, 260, 22, {uabi: [], usca: .9}], ['n010', 'nbal', 'Gatekeeper of Hell', 4000, 55, 1.8, 4, 9, 260, 400, {usca: 1.7, uabi: ['ACbh', 'SCae']}], ['n011', 'uabo', 'Rotting Brute', 700, 30, 1.9, 2, 5, 250, 25, {uabi: [], usca: .9}],
  ['n012', 'nskm', 'Bone Sniper', 480, 32, 1.7, 1, 5, 260, 26, {uabi: []}], ['n013', 'nfel', 'Hell Hunter', 750, 36, 1.35, 3, 6, 330, 28, {uabi: []}], ['n014', 'ninf', 'Fire Golem', 1200, 46, 1.5, 5, 7, 270, 35, {uabi: [], usca: .8}],
  ['n015', 'nbal', 'Destroyer of Worlds', 9000, 95, 1.7, 6, 10, 240, 0, {umdl: 'units\\demon\\Mannoroth\\Mannoroth', uico: icon('Mannoroth'), usnd: 'Pitlord', usca: 1.7, ussc: 4, ushw: 300, ushh: 300, ushx: 120, uabi: ['ACbh', 'ACce', 'SCae'], ua1w: 'normal', ua1r: 200, ua1m: ''}],
].map(([id, base, name, hp, dmg, cd, arm, lvl, ms, bounty, more = {}]) => ({op: 'object.create', kind: 'unit', id, base, set: {unam: name, uhpm: hp, ua1b: dmg, ua1c: cd, udef: arm, ulev: lvl, umvs: ms, ubba: bounty, ubdi: 1, ubsi: 3, ...more}}));

// ---------- obelisk, shops, items ----------
const bonus = (id, base, name, field, v) => ({op: 'object.create', kind: 'ability', id, base, set: {anam: name, [field]: v}});
const item = (id, base, name, price, ico, about, abilities, more = {}) => ({op: 'object.create', kind: 'item', id, base, set: {unam: name, utip: `Buy: ${name}`, utub: about, ides: about, igol: price, ilum: 0, isst: 0, istr: 5, isto: 4, ...(ico ? {iico: icon(ico)} : {}), ...(abilities ? {iabi: abilities} : {}), ...more}});
const things = [
  bonus('A010', 'AItf', 'Item: damage +30', 'Iatt', 30), bonus('A011', 'AIl2', 'Item: hit points +500', 'Ilif', 500), bonus('A012', 'AId4', 'Item: armor +8', 'Idef', 8), bonus('A013', 'AIsx', 'Item: attack speed +40%', 'Isx1', .4),
  item('I001', 'phea', 'Healing Potion', 75, null, 'Instantly restores 250 hit points.'), item('I002', 'pman', 'Mana Potion', 75, null, 'Instantly restores 150 mana.'), item('I003', 'bspd', 'Wanderer Boots', 150, null, 'Increases movement speed by 60.'), item('I004', 'gcel', 'Gloves of Speed', 200, null, 'The hero attacks 15% faster.'), item('I005', 'rlif', 'Ring of Life', 200, null, 'Hit points regenerate faster.'), item('I006', 'prvt', 'Health Talisman', 250, null, 'Increases maximum hit points by 150.'),
  item('I011', 'ratf', 'Dawn Blade', 900, 'ArcaniteMelee', 'Increases hero damage by 30.', ['A010']), item('I012', 'prvt', 'Giant Heart', 800, 'HeartOfAszune', 'Increases maximum hit points by 500.', ['A011']), item('I013', 'rde3', 'Obelisk Shield', 700, 'FrostArmor', 'Increases armor by 8.', ['A012']), item('I014', 'gcel', 'Storm Gauntlets', 850, 'OrbOfLightning', 'The hero attacks 40% faster.', ['A013']),
  item('I015', 'modt', 'Blood Mask', 1000, null, 'Half of the damage dealt by the hero returns as hit points.'), item('I016', 'rat9', 'Battle Claws', 300, null, 'Increases hero damage by 9.'), item('I017', 'bgst', 'Belt of Strength', 400, null, 'Increases hero strength by 6.'), item('I018', 'belv', 'Boots of Agility', 400, null, 'Increases hero agility by 6.'), item('I019', 'ciri', 'Mantle of Intellect', 400, null, 'Increases hero intelligence by 6.'),
  {op: 'object.create', kind: 'unit', id: 'n020', base: 'nico', set: {unam: 'Dawn Obelisk', uhpm: 4000, udef: 5, uhpr: 2, uhrt: 'always', usca: 1, utip: 'Dawn Obelisk', utub: 'If the obelisk falls, the arena falls.', unbm: 0}},
  {op: 'object.create', kind: 'unit', id: 'n021', base: 'ngme', set: {unam: 'Apothecary', usei: ['I001', 'I002', 'I003', 'I004', 'I005', 'I006']}}, {op: 'object.create', kind: 'unit', id: 'n022', base: 'ngme', set: {unam: 'Armorer', usei: ['I016', 'I017', 'I018', 'I019', 'I013', 'I012', 'I014', 'I011', 'I015']}},
];
const place = [
  {op: 'unit.add', type: 'n021', owner: 'passive', at: [-640, 256]}, {op: 'unit.add', type: 'n022', owner: 'passive', at: [640, 256]}, {op: 'unit.add', type: 'nfoh', owner: 'passive', at: [-640, -832]},
  ...[['gate_N', 0, 2720], ['gate_E', 2976, -256], ['gate_S', 0, -3232], ['gate_W', -2976, -256]].map(([name, x, y]) => ({op: 'region.add', name, rect: [x - 192, y - 192, x + 192, y + 192]})),
];

// ---------- players and script ----------
const setup = [
  {op: 'map.set', name: 'Dawn Arena', author: 'w3kit', description: 'Survival for 1-4 players. Defend the obelisk against 15 waves.', recommended: '1-4 players', loadingTitle: 'Dawn Arena', loadingSubtitle: '15 waves, one obelisk', loadingText: 'Pick a hero and defend the obelisk in the center of the arena. Every fifth wave is led by a boss. A fallen hero returns, the obelisk does not.', melee: false},
  ...[[-128, -640], [128, -640], [-256, -512], [256, -512]].map((start, slot) => ({op: 'player.set', slot, start, race: 'human'})),
  {op: 'player.set', slot: 4, name: 'Obelisk', controller: 'computer', start: [0, 320], race: 'human'}, {op: 'player.set', slot: 5, name: 'Abyss Horde', controller: 'computer', start: [0, 2720], race: 'undead'},
  {op: 'force.set', forces: [{name: 'Defenders', players: [0, 1, 2, 3, 4]}, {name: 'Horde', players: [5]}]},
];
const vars = Object.entries({integer: ['Wave', 'Alive', 'GateShift'], boolean: ['Over', 'Fighting'], unit: ['Crystal'], group: ['Enemies'], timer: ['NextTimer'], timerdialog: ['NextDialog'], multiboard: ['Board']}).flatMap(([type, l]) => l.map(name => ({op: 'variable.add', name, type})));
const arrays = Object.entries({unit: ['Hero'], timer: ['Revive'], dialog: ['Pick'], button: ['PickButton'], integer: ['HeroType', 'Kills'], string: ['HeroName'], rect: ['Gate']}).flatMap(([type, l]) => l.map(name => ({op: 'variable.add', name, type, array: true})));
const script = ['Common', 'Board', 'Heroes', 'Waves', 'Finish', 'Start'].map(name => ({op: 'trigger.add', name, category: 'Arena', text: fs.readFileSync(path.join(here, 'script', name + '.j'), 'utf8')}));

if (fs.existsSync(project)) { if (!fs.existsSync(path.join(project, 'w3kit.json')) && !fs.existsSync(path.join(project, 'info.json'))) throw new Error(`${project} - is not a map project, leaving it alone`); fs.rmSync(project, {recursive: true}); }
run('new', project, '--size', '64x64', '--tileset', 'F', '--players', '6', '--name', 'Dawn Arena');
edit('players', setup); edit('terrain', land); edit('objects', [...spells, ...heroes, ...foes, ...things]); edit('placement', place); edit('forest', forest); edit('script', [...vars, ...arrays, ...script]);
const c = run('check', '--all', '-p', project); console.log(`check: errors ${c.errors}, warnings ${c.warnings}`); for (const i of c.issues) console.log(' ', i.severity, i.rule, i.where, i.message);
fs.mkdirSync(path.dirname(output), {recursive: true}); console.log('map:', run('build', '-p', project, '-o', output).path);
