// The obelisk, two shops and everything they sell.
import { icon } from '../../project.mjs';

// Passive bonuses of the strongest items. The player sees the text of the item, not of the ability.
const bonus = (id, base, name, art, field, value) => ({
  op: 'object.create', kind: 'ability', id, base,
  set: { anam: name, atp1: name, aub1: name, aret: name, arut: name, aart: icon(art), arar: icon(art), [field]: value },
});

export const itemAbilities = [
  bonus('A010', 'AItf', 'Item: damage +30', 'ArcaniteMelee', 'Iatt', 30),
  bonus('A011', 'AIl2', 'Item: hit points +500', 'HeartOfAszune', 'Ilif', 500),
  bonus('A012', 'AId4', 'Item: armor +8', 'FrostArmor', 'Idef', 8),
  bonus('A013', 'AIsx', 'Item: attack speed +40%', 'OrbOfLightning', 'Isx1', .4),
];

/** An item. Without "art" and "ability" it keeps those of the base item. */
const item = (id, base, name, price, about, { art, ability } = {}) => ({
  op: 'object.create', kind: 'item', id, base,
  set: {
    unam: name, utip: `Buy: ${name}`, utub: about, ides: about,
    igol: price, ilum: 0,          // price in gold and lumber
    isst: 0, istr: 5, isto: 4,     // available at once, restocks every 5 seconds, up to 4 in stock
    ...(art && { iico: icon(art) }),
    ...(ability && { iabi: [ability] }),
  },
});

const apothecary = [
  item('I001', 'phea', 'Healing Potion', 75, 'Instantly restores 250 hit points.'),
  item('I002', 'pman', 'Mana Potion', 75, 'Instantly restores 150 mana.'),
  item('I003', 'bspd', 'Wanderer Boots', 150, 'Increases movement speed by 60.'),
  item('I004', 'gcel', 'Gloves of Speed', 200, 'The hero attacks 15% faster.'),
  item('I005', 'rlif', 'Ring of Life', 200, 'Hit points regenerate faster.'),
  item('I006', 'prvt', 'Health Talisman', 250, 'Increases maximum hit points by 150.'),
];

const armorer = [
  item('I011', 'ratf', 'Dawn Blade', 900, 'Increases hero damage by 30.', { art: 'ArcaniteMelee', ability: 'A010' }),
  item('I012', 'prvt', 'Giant Heart', 800, 'Increases maximum hit points by 500.', { art: 'HeartOfAszune', ability: 'A011' }),
  item('I013', 'rde3', 'Obelisk Shield', 700, 'Increases armor by 8.', { art: 'FrostArmor', ability: 'A012' }),
  item('I014', 'gcel', 'Storm Gauntlets', 850, 'The hero attacks 40% faster.', { art: 'OrbOfLightning', ability: 'A013' }),
  item('I015', 'modt', 'Blood Mask', 1000, 'Half of the damage dealt by the hero returns as hit points.'),
  item('I016', 'rat9', 'Battle Claws', 300, 'Increases hero damage by 9.'),
  item('I017', 'bgst', 'Belt of Strength', 400, 'Increases hero strength by 6.'),
  item('I018', 'belv', 'Boots of Agility', 400, 'Increases hero agility by 6.'),
  item('I019', 'ciri', 'Mantle of Intellect', 400, 'Increases hero intelligence by 6.'),
];

export const items = [...apothecary, ...armorer];

export const buildings = [
  { op: 'object.create', kind: 'unit', id: 'n020', base: 'nico', set: {
    unam: 'Dawn Obelisk', utip: 'Dawn Obelisk', utub: 'If the obelisk falls, the arena falls.',
    uhpm: 4000, udef: 5, uhpr: 2, uhrt: 'always', usca: 1, unbm: 0,
  } },
  { op: 'object.create', kind: 'unit', id: 'n021', base: 'ngme', set: {
    unam: 'Apothecary', usei: apothecary.map(({ id }) => id),
  } },
  { op: 'object.create', kind: 'unit', id: 'n022', base: 'ngme', set: {
    unam: 'Armorer', usei: ['I016', 'I017', 'I018', 'I019', 'I013', 'I012', 'I014', 'I011', 'I015'], // cheap ones first
  } },
];
