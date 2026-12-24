// Enemies in the order they appear. Which wave they come in is decided in script/Waves.j.
import { icon } from '../../project.mjs';

const none = { uabi: [] };       // no abilities: the base unit has ones that do not fit here
const small = { usca: .9 };      // usca is model scale, ussc is selection circle scale

const table = [
  // id     base    name                 hp   dmg  cooldown armor level speed gold
  ['n001', 'nzom', 'Risen Dead',         130,   4, 1.5,  0,  1, 230,  12],
  ['n002', 'nspr', 'Crypt Spider',       150,   6, 1.4,  0,  1, 270,  13],
  ['n003', 'nska', 'Bone Archer',        140,   8, 1.8,  0,  2, 260,  14],
  ['n004', 'ugho', 'Ghoul',              240,  10, 1.4,  0,  2, 280,  15, none],
  ['n005', 'uabo', 'The Butcher',       1500,  28, 1.9,  2,  6, 240, 200, { usca: 1.6, uabi: ['ACbh'], ussc: 3 }],
  ['n006', 'nsko', 'Bone Reaver',        330,  15, 1.4,  1,  3, 270,  18],
  ['n007', 'ucry', 'Web Weaver',         300,  17, 2,    0,  3, 260,  19, none],
  ['n008', 'npfl', 'Rabid Beast',        330,  17, 1.35, 1,  3, 340,  20],
  ['n009', 'nvdg', 'Abyss Spawn',        450,  22, 1.7,  1,  4, 260,  22, { ...none, ...small }],
  ['n010', 'nbal', 'Gatekeeper of Hell', 4000, 55, 1.8,  4,  9, 260, 400, { usca: 1.7, uabi: ['ACbh', 'SCae'] }],
  ['n011', 'uabo', 'Rotting Brute',      700,  30, 1.9,  2,  5, 250,  25, { ...none, ...small }],
  ['n012', 'nskm', 'Bone Sniper',        480,  32, 1.7,  1,  5, 260,  26, none],
  ['n013', 'nfel', 'Hell Hunter',        750,  36, 1.35, 3,  6, 330,  28, none],
  ['n014', 'ninf', 'Fire Golem',        1200,  46, 1.5,  5,  7, 270,  35, { ...none, usca: .8 }],
  ['n015', 'nbal', 'Destroyer of Worlds', 9000, 95, 1.7, 6, 10, 240,   0, {
    // The final boss borrows the model, icon and voice of Mannoroth and gets a melee attack.
    umdl: 'units\\demon\\Mannoroth\\Mannoroth', uico: icon('Mannoroth'), usnd: 'Pitlord',
    usca: 1.7, ussc: 4, ushw: 300, ushh: 300, ushx: 120,
    uabi: ['ACbh', 'ACce', 'SCae'], ua1w: 'normal', ua1r: 200, ua1m: '',
  }],
];

export const enemies = table.map(([id, base, name, hp, damage, cooldown, armor, level, speed, gold, extra = {}]) => ({
  op: 'object.create', kind: 'unit', id, base,
  set: {
    unam: name, uhpm: hp, ua1b: damage, ua1c: cooldown, udef: armor, ulev: level, umvs: speed,
    ubba: gold, ubdi: 1, ubsi: 3, // bounty: base plus 1 roll of a 3-sided die
    ...extra,
  },
}));
