// Four heroes. Each has one ability of its own, the other three are standard.
// Four-letter keys such as "uhpm" are Warcraft III object fields: w3kit data find <text> --kind field
import { icon } from '../../project.mjs';

const levels = [1, 2, 3];
const gold = text => `|cffffcc00${text}|r`;

/**
 * An ability with three levels, based on a standard one.
 * describe(damage) returns the tooltip. The number is a reference like <A001,DataA1>,
 * the game replaces it with the real value, so tooltips never go out of date.
 */
function spell({ id, base, name, key, column, art, describe, values }) {
  const damage = level => `<${id},DataA${level}>`;
  return { op: 'object.create', kind: 'ability', id, base, set: {
    anam: name,
    atp1: levels.map(n => `${name}, [${gold(`Level ${n}`)}] (${gold(key)})`),
    aub1: levels.map(n => describe(damage(n))),
    aret: `${name}, [${gold('Level %d')}] (${gold(key)})`,
    arut: `${describe('more')}|n|n${levels.map(n => `${gold(`Level ${n}`)} - ${damage(n)} damage.`).join('|n')}`,
    ahky: key, arhk: key,             // hotkeys: use and learn
    abpx: column, arpx: column,       // button column: use and learn
    aart: icon(art), arar: icon(art), // icons: use and learn
    ...values,
  } };
}

// In "values": amcs is mana cost, acdn is cooldown, aare is area. Each list has one number per level.
export const spells = [
  spell({
    id: 'A001', base: 'AHtc', name: 'Dawn Flash', key: 'C', column: 1, art: 'InnerFire',
    describe: damage => `Light flares around the hero: nearby enemies take ${damage} damage and are slowed for a while.`,
    values: { Htc1: [80, 140, 210], amcs: [60, 60, 60], acdn: [7, 6, 5] },
  }),
  spell({
    id: 'A002', base: 'AUfn', name: 'Ice Judgement', key: 'N', column: 1, art: 'BreathOfFrost',
    describe: damage => `An ice blast: the target and all enemies around it take ${damage} damage and are slowed.`,
    values: { Ufn1: [70, 130, 200], Ufn2: [70, 70, 70], aare: [250, 275, 300], amcs: [80, 80, 80], acdn: [7, 7, 7] },
  }),
  spell({
    id: 'A003', base: 'AOsh', name: 'Cleaving Wave', key: 'W', column: 0, art: 'CleavingAttack',
    describe: damage => `A wave from the blade deals ${damage} damage to every ground enemy in its path.`,
    values: { Osh1: [85, 150, 225], amcs: [70, 70, 70], acdn: [7, 7, 7] },
  }),
  spell({
    id: 'A004', base: 'AEfk', name: 'Moon Fan', key: 'V', column: 0, art: 'UpgradeMoonGlaive',
    describe: damage => `A fan of moon blades deals ${damage} damage to every enemy near the hero.`,
    values: { Efk1: [75, 130, 195], Efk2: [600, 1100, 1700], amcs: [75, 75, 75], acdn: [8, 8, 8] },
  }),
];

const hero = ({ id, base, name, properName, about, abilities, values }) => ({
  op: 'object.create', kind: 'unit', id, base,
  set: { unam: name, upro: [properName], upru: 1, uhab: abilities, utip: name, utub: about, ...values },
});

// In "values": uhpm is hit points, umpm is mana, ua1b is base damage, umvs is speed, umdl is the model.
export const heroes = [
  hero({
    id: 'H001', base: 'Hpal', name: 'Dawn Guardian', properName: 'Aurelius',
    about: 'A sturdy warrior: heals, strikes with light around himself and strengthens allied armor.',
    abilities: ['AHhb', 'A001', 'AHad', 'AHav'], // Holy Light, Dawn Flash, Devotion Aura, Avatar
    values: { uhpm: 200, ua1b: 8, umvs: 290 },
  }),
  hero({
    id: 'H002', base: 'Hamg', name: 'Ice Enchantress', properName: 'Selvira',
    about: 'A ranged mage: blizzard, ice blast and fast mana for everyone.',
    abilities: ['AHbz', 'A002', 'AHab', 'AHpx'], // Blizzard, Ice Judgement, Brilliance Aura, Phoenix
    values: { uhpm: 200, ua1b: 6, umdl: 'units\\human\\Jaina\\Jaina', uico: icon('Jaina'), umpm: 50 },
  }),
  hero({
    id: 'O001', base: 'Obla', name: 'Blade Master', properName: 'Kaedro',
    about: 'A fast fighter: blade wave, mirror images and critical strikes.',
    abilities: ['A003', 'AOmi', 'AOcr', 'AOww'], // Cleaving Wave, Mirror Image, Critical Strike, Bladestorm
    values: { uhpm: 200, ua1b: 4 },
  }),
  hero({
    id: 'E001', base: 'Emoo', name: 'Moon Huntress', properName: 'Illane',
    about: 'A marksman: fire arrows, a fan of blades and starfall.',
    abilities: ['A004', 'AHfa', 'AEar', 'AEsf'], // Moon Fan, Searing Arrows, Trueshot Aura, Starfall
    values: { uhpm: 200, ua1b: 8 },
  }),
];
