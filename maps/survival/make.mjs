// Собирает арену на выживание с нуля через w3kit: node maps/survival/make.mjs [папка проекта] [карта.w3x]
// Баланс - в таблицах ниже, логика - в script/*.j.
import {execFileSync} from 'child_process'; import fs from 'fs'; import path from 'path'; import os from 'os';
const here = import.meta.dirname, root = path.resolve(here, '../..'), exe = path.join(root, 'src/W3Kit.Cli/bin/Release/net10.0/w3kit.exe');
const project = path.resolve(process.argv[2] ?? path.join(root, 'out/survival')), output = path.resolve(process.argv[3] ?? path.join(root, 'out/w3kit-survival.w3x'));
const run = (...a) => { try { return JSON.parse(execFileSync(exe, [...a, '--json'], {cwd: root, encoding: 'utf8', maxBuffer: 1 << 26})); } catch (e) { console.error(e.stdout || e.message); process.exit(1); } };
const edit = (summary, ops) => { const f = path.join(os.tmpdir(), `w3kit-ops-${process.pid}.json`); fs.writeFileSync(f, JSON.stringify({summary, ops})); const r = run('edit', f, '-p', project); fs.rmSync(f); console.log(`${summary}: ${ops.length} операций`, (r.warnings ?? []).join('\n  ')); };
const icon = n => `ReplaceableTextures\\CommandButtons\\BTN${n}.blp`, gold = s => `|cffffcc00${s}|r`;

// ---------- рельеф: плато с обелиском, четыре рампы, дороги к воротам ----------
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

// ---------- способности и герои ----------
const levels = [1, 2, 3], spell = (id, base, name, key, x, ico, text, field, values, more = {}) => ({op: 'object.create', kind: 'ability', id, base, set: {
  anam: name, atp1: levels.map(n => `${name}, [${gold('Уровень ' + n)}] (${gold(key)})`), aub1: levels.map(n => text(`<${id},${field}${n}>`)),
  aret: `${name}, [${gold('Уровень %d')}] (${gold(key)})`, arut: `${text('больше')}|n|n${levels.map(n => `${gold('Уровень ' + n)} - <${id},${field}${n}> ед. урона.`).join('|n')}`.replace('больше ед.', 'много'),
  ahky: key, arhk: key, abpx: x, arpx: x, aart: icon(ico), arar: icon(ico), ...values, ...more}});
const spells = [
  spell('A001', 'AHtc', 'Вспышка рассвета', 'C', 1, 'InnerFire', d => `Свет вспыхивает вокруг героя: враги рядом получают ${d} ед. урона и на время замедляются.`, 'DataA', {Htc1: [80, 140, 210], amcs: [60, 60, 60], acdn: [7, 6, 5]}),
  spell('A002', 'AUfn', 'Ледяная кара', 'N', 1, 'BreathOfFrost', d => `Взрыв льда: цель и все враги вокруг неё получают ${d} ед. урона и замедляются.`, 'DataA', {Ufn1: [70, 130, 200], Ufn2: [70, 70, 70], aare: [250, 275, 300], amcs: [80, 80, 80], acdn: [7, 7, 7]}),
  spell('A003', 'AOsh', 'Рассекающая волна', 'W', 0, 'CleavingAttack', d => `Волна от клинка наносит ${d} ед. урона всем наземным врагам на своём пути.`, 'DataA', {Osh1: [85, 150, 225], amcs: [70, 70, 70], acdn: [7, 7, 7]}),
  spell('A004', 'AEfk', 'Лунный веер', 'V', 0, 'UpgradeMoonGlaive', d => `Веер лунных клинков наносит ${d} ед. урона каждому врагу рядом с героем.`, 'DataA', {Efk1: [75, 130, 195], Efk2: [600, 1100, 1700], amcs: [75, 75, 75], acdn: [8, 8, 8]}),
];
const hero = (id, base, name, own, list, set, about) => ({op: 'object.create', kind: 'unit', id, base, set: {unam: name, upro: [own], upru: 1, uhab: list, utip: name, utub: about, ...set}});
const heroes = [
  hero('H001', 'Hpal', 'Страж рассвета', 'Аурелий', ['AHhb', 'A001', 'AHad', 'AHav'], {uhpm: 200, ua1b: 8, umvs: 290}, 'Крепкий воин: лечит, бьёт светом вокруг себя и усиливает защиту союзников.'),
  hero('H002', 'Hamg', 'Чародейка льда', 'Сельвира', ['AHbz', 'A002', 'AHab', 'AHpx'], {uhpm: 200, ua1b: 6, umdl: 'units\\human\\Jaina\\Jaina', uico: icon('Jaina'), umpm: 50}, 'Маг дальнего боя: буран, взрыв льда и быстрая мана для всех.'),
  hero('O001', 'Obla', 'Мастер клинка', 'Каэдро', ['A003', 'AOmi', 'AOcr', 'AOww'], {uhpm: 200, ua1b: 4}, 'Быстрый боец: волна от клинка, двойники и смертельные удары.'),
  hero('E001', 'Emoo', 'Лунная охотница', 'Илланэ', ['A004', 'AHfa', 'AEar', 'AEsf'], {uhpm: 200, ua1b: 8}, 'Стрелок: огненные стрелы, веер клинков и звездопад.'),
];

// ---------- враги: код, основа, имя, здоровье, урон, перезарядка, защита, уровень, скорость, золото, прочее ----------
const foes = [
  ['n001', 'nzom', 'Поднятый мертвец', 130, 4, 1.5, 0, 1, 230, 12], ['n002', 'nspr', 'Склепный паук', 150, 6, 1.4, 0, 1, 270, 13], ['n003', 'nska', 'Костяной лучник', 140, 8, 1.8, 0, 2, 260, 14], ['n004', 'ugho', 'Вурдалак', 240, 10, 1.4, 0, 2, 280, 15, {uabi: []}],
  ['n005', 'uabo', 'Мясник', 1500, 28, 1.9, 2, 6, 240, 200, {usca: 1.6, uabi: ['ACbh'], ussc: 3}], ['n006', 'nsko', 'Костяной рубака', 330, 15, 1.4, 1, 3, 270, 18], ['n007', 'ucry', 'Плетельщик', 300, 17, 2, 0, 3, 260, 19, {uabi: []}], ['n008', 'npfl', 'Бешеный зверь', 330, 17, 1.35, 1, 3, 340, 20],
  ['n009', 'nvdg', 'Порождение бездны', 450, 22, 1.7, 1, 4, 260, 22, {uabi: [], usca: .9}], ['n010', 'nbal', 'Привратник Ада', 4000, 55, 1.8, 4, 9, 260, 400, {usca: 1.7, uabi: ['ACbh', 'SCae']}], ['n011', 'uabo', 'Гниющий громила', 700, 30, 1.9, 2, 5, 250, 25, {uabi: [], usca: .9}],
  ['n012', 'nskm', 'Костяной снайпер', 480, 32, 1.7, 1, 5, 260, 26, {uabi: []}], ['n013', 'nfel', 'Адский охотник', 750, 36, 1.35, 3, 6, 330, 28, {uabi: []}], ['n014', 'ninf', 'Огненный голем', 1200, 46, 1.5, 5, 7, 270, 35, {uabi: [], usca: .8}],
  ['n015', 'nbal', 'Разрушитель миров', 9000, 95, 1.7, 6, 10, 240, 0, {umdl: 'units\\demon\\Mannoroth\\Mannoroth', uico: icon('Mannoroth'), usnd: 'Pitlord', usca: 1.7, ussc: 4, ushw: 300, ushh: 300, ushx: 120, uabi: ['ACbh', 'ACce', 'SCae'], ua1w: 'normal', ua1r: 200, ua1m: ''}],
].map(([id, base, name, hp, dmg, cd, arm, lvl, ms, bounty, more = {}]) => ({op: 'object.create', kind: 'unit', id, base, set: {unam: name, uhpm: hp, ua1b: dmg, ua1c: cd, udef: arm, ulev: lvl, umvs: ms, ubba: bounty, ubdi: 1, ubsi: 3, ...more}}));

// ---------- обелиск, лавки, предметы ----------
const bonus = (id, base, name, field, v) => ({op: 'object.create', kind: 'ability', id, base, set: {anam: name, [field]: v}});
const item = (id, base, name, price, ico, about, abilities, more = {}) => ({op: 'object.create', kind: 'item', id, base, set: {unam: name, utip: `Купить: ${name}`, utub: about, ides: about, igol: price, ilum: 0, isst: 0, istr: 5, isto: 4, ...(ico ? {iico: icon(ico)} : {}), ...(abilities ? {iabi: abilities} : {}), ...more}});
const things = [
  bonus('A010', 'AItf', 'Предмет: урон +30', 'Iatt', 30), bonus('A011', 'AIl2', 'Предмет: здоровье +500', 'Ilif', 500), bonus('A012', 'AId4', 'Предмет: защита +8', 'Idef', 8), bonus('A013', 'AIsx', 'Предмет: скорость боя +40%', 'Isx1', .4),
  item('I001', 'phea', 'Зелье лечения', 75, null, 'Сразу восстанавливает 250 ед. здоровья.'), item('I002', 'pman', 'Зелье маны', 75, null, 'Сразу восстанавливает 150 ед. маны.'), item('I003', 'bspd', 'Сапоги странника', 150, null, 'Скорость бега выше на 60.'), item('I004', 'gcel', 'Перчатки скорости', 200, null, 'Герой атакует на 15% быстрее.'), item('I005', 'rlif', 'Кольцо жизни', 200, null, 'Здоровье восстанавливается быстрее.'), item('I006', 'prvt', 'Талисман здоровья', 250, null, 'Запас здоровья больше на 150.'),
  item('I011', 'ratf', 'Клинок рассвета', 900, 'ArcaniteMelee', 'Урон героя выше на 30.', ['A010']), item('I012', 'prvt', 'Сердце великана', 800, 'HeartOfAszune', 'Запас здоровья больше на 500.', ['A011']), item('I013', 'rde3', 'Щит обелиска', 700, 'FrostArmor', 'Защита выше на 8.', ['A012']), item('I014', 'gcel', 'Рукавицы бури', 850, 'OrbOfLightning', 'Герой атакует на 40% быстрее.', ['A013']),
  item('I015', 'modt', 'Маска крови', 1000, null, 'Половина урона героя возвращается ему здоровьем.'), item('I016', 'rat9', 'Боевые когти', 300, null, 'Урон героя выше на 9.'), item('I017', 'bgst', 'Пояс силы', 400, null, 'Сила героя выше на 6.'), item('I018', 'belv', 'Сапоги ловкости', 400, null, 'Ловкость героя выше на 6.'), item('I019', 'ciri', 'Мантия разума', 400, null, 'Разум героя выше на 6.'),
  {op: 'object.create', kind: 'unit', id: 'n020', base: 'nico', set: {unam: 'Обелиск рассвета', uhpm: 4000, udef: 5, uhpr: 2, uhrt: 'always', usca: 1, utip: 'Обелиск рассвета', utub: 'Падёт обелиск - падёт арена.', unbm: 0}},
  {op: 'object.create', kind: 'unit', id: 'n021', base: 'ngme', set: {unam: 'Аптекарь', usei: ['I001', 'I002', 'I003', 'I004', 'I005', 'I006']}}, {op: 'object.create', kind: 'unit', id: 'n022', base: 'ngme', set: {unam: 'Оружейник', usei: ['I016', 'I017', 'I018', 'I019', 'I013', 'I012', 'I014', 'I011', 'I015']}},
];
const place = [
  {op: 'unit.add', type: 'n021', owner: 'passive', at: [-640, 256]}, {op: 'unit.add', type: 'n022', owner: 'passive', at: [640, 256]}, {op: 'unit.add', type: 'nfoh', owner: 'passive', at: [-640, -832]},
  ...[['gate_N', 0, 2720], ['gate_E', 2976, -256], ['gate_S', 0, -3232], ['gate_W', -2976, -256]].map(([name, x, y]) => ({op: 'region.add', name, rect: [x - 192, y - 192, x + 192, y + 192]})),
];

// ---------- игроки и скрипт ----------
const setup = [
  {op: 'map.set', name: 'Арена рассвета', author: 'w3kit', description: 'Выживание для 1-4 игроков. Защитите обелиск от 15 волн.', recommended: '1-4 игрока', loadingTitle: 'Арена рассвета', loadingSubtitle: '15 волн, один обелиск', loadingText: 'Выберите героя и защищайте обелиск в центре арены. Каждую пятую волну ведёт босс. Павший герой возвращается, обелиск - нет.', melee: false},
  ...[[-128, -640], [128, -640], [-256, -512], [256, -512]].map((start, slot) => ({op: 'player.set', slot, start, race: 'human'})),
  {op: 'player.set', slot: 4, name: 'Обелиск', controller: 'computer', start: [0, 320], race: 'human'}, {op: 'player.set', slot: 5, name: 'Орда бездны', controller: 'computer', start: [0, 2720], race: 'undead'},
  {op: 'force.set', forces: [{name: 'Защитники', players: [0, 1, 2, 3, 4]}, {name: 'Орда', players: [5]}]},
];
const vars = Object.entries({integer: ['Wave', 'Alive', 'GateShift'], boolean: ['Over', 'Fighting'], unit: ['Crystal'], group: ['Enemies'], timer: ['NextTimer'], timerdialog: ['NextDialog'], multiboard: ['Board']}).flatMap(([type, l]) => l.map(name => ({op: 'variable.add', name, type})));
const arrays = Object.entries({unit: ['Hero'], timer: ['Revive'], dialog: ['Pick'], button: ['PickButton'], integer: ['HeroType', 'Kills'], string: ['HeroName'], rect: ['Gate']}).flatMap(([type, l]) => l.map(name => ({op: 'variable.add', name, type, array: true})));
const script = ['Common', 'Board', 'Heroes', 'Waves', 'Finish', 'Start'].map(name => ({op: 'trigger.add', name, category: 'Арена', text: fs.readFileSync(path.join(here, 'script', name + '.j'), 'utf8')}));

if (fs.existsSync(project)) { if (!fs.existsSync(path.join(project, 'w3kit.json')) && !fs.existsSync(path.join(project, 'info.json'))) throw new Error(`${project} - не проект карты, не трогаю`); fs.rmSync(project, {recursive: true}); }
run('new', project, '--size', '64x64', '--tileset', 'F', '--players', '6', '--name', 'Арена рассвета');
edit('игроки', setup); edit('рельеф', land); edit('объекты', [...spells, ...heroes, ...foes, ...things]); edit('расстановка', place); edit('лес', forest); edit('скрипт', [...vars, ...arrays, ...script]);
const c = run('check', '--all', '-p', project); console.log(`check: ошибок ${c.errors}, предупреждений ${c.warnings}`); for (const i of c.issues) console.log(' ', i.severity, i.rule, i.where, i.message);
fs.mkdirSync(path.dirname(output), {recursive: true}); console.log('карта:', run('build', '-p', project, '-o', output).path);
