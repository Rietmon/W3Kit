// Runs the arena logic without the game: map JASS is translated to JS, game functions are replaced with stubs.
// Checks the course of a match (hero choice, waves, rewards, revival, ending), not combat or balance.
// Build the map first (node maps/survival/make.mjs), then run: node tests/arena/simulate.mjs [project folder]
import fs from 'fs'; import path from 'path';
const project = path.resolve(process.argv[2] ?? path.join(import.meta.dirname, '../../out/survival')), src = fs.readFileSync(path.join(project, 'script/war3map.j'), 'utf8').split(/\r?\n/);

// ---------- JASS to JS: one line becomes one line. The map does not use integer division, if one shows up it is an error ----------
const expr = s => s.split(/("(?:[^"\\]|\\.)*"|'[^']{4}')/).map((p, i) => i % 2 ? p : p.replace(/\bfunction\s+(\w+)/g, '$1').replace(/\band\b/g, '&&').replace(/\bor\b/g, '||').replace(/\bnot\b/g, '!').replace(/==/g, '===').replace(/!=/g, '!==')).join('');
function translate() {
  const out = [], globals = []; let inGlobals = false;
  for (const raw of src) {
    const l = raw.split(/("(?:[^"\\]|\\.)*")/).map((p, i) => i % 2 ? p : p.replace(/\/\/.*/, '\u0000')).join('').split('\u0000')[0].trim(); let m; if (!l) continue;
    if (/[^"]*\s\/\s/.test(l.replace(/"(?:[^"\\]|\\.)*"/g, ''))) throw new Error('division: ' + l);
    if (l === 'globals') inGlobals = true; else if (l === 'endglobals') inGlobals = false;
    else if (inGlobals) { m = l.match(/^(?:constant\s+)?(\w+)\s+(array\s+)?(\w+)\s*(?:=\s*(.*))?$/); globals.push(m[3]); const zero = {integer: '0', real: '0', boolean: 'false'}[m[1]] ?? 'null'; out.push(`var ${m[3]} = ${m[2] ? `lazy(${zero})` : m[4] ? expr(m[4]) : zero};`); }
    else if (m = l.match(/^function (\w+) takes (.*) returns/)) out.push(`function ${m[1]}(${m[2] === 'nothing' ? '' : m[2].split(',').map(a => a.trim().split(/\s+/)[1]).join(', ')}) {`);
    else if (l === 'endfunction' || l === 'endloop' || l === 'endif') out.push('}');
    else if (m = l.match(/^local (\w+) (\w+)(?:\s*=\s*(.*))?$/)) out.push(`let ${m[2]}${m[3] ? ' = ' + expr(m[3]) : ''};`);
    else if (m = l.match(/^set (.*?)\s*=\s*(.*)$/)) out.push(`${expr(m[1])} = ${expr(m[2])};`);
    else if (m = l.match(/^call (.*)$/)) out.push(expr(m[1]) + ';'); else if (l === 'loop') out.push('for (;;) { tick();'); else if (m = l.match(/^exitwhen (.*)$/)) out.push(`if (${expr(m[1])}) break;`);
    else if (m = l.match(/^if (.*) then$/)) out.push(`if (${expr(m[1])}) {`); else if (m = l.match(/^elseif (.*) then$/)) out.push(`} else if (${expr(m[1])}) {`); else if (l === 'else') out.push('} else {');
    else if (m = l.match(/^return\s*(.*)$/)) out.push(`return ${expr(m[1])};`); else throw new Error('could not parse: ' + l);
  }
  return out.join('\n') + `\nreturn {main, get: n => eval(n)};`;
}
const code = translate();

// ---------- match ----------
function play(humans, script) {
  let now = 0, steps = 0, ctx = {}; const log = [], timers = new Set(), units = [], results = {}, unknown = new Set(), triggers = [], gold = Array(16).fill(0), quiet = /^(Set|Init|New|Pause|Dialog|Timer|Multiboard|Create|Fog|Suspend|Pan|Select|Define|Unit|Trigger|Group|Issue|Clear)/;
  const P = Array.from({length: 16}, (_, id) => ({kind: 'player', id})), fire = (t, c) => { const was = ctx; ctx = {...c}; for (const a of t.actions) a(); ctx = was; }, need = (o, k, f) => { if (!o || o.kind !== k) throw new Error(`${f}: given ${o && o.kind}, needed ${k}`); return o; };
  const natives = {
    lazy: zero => new Proxy({}, {get: (t, k) => k in t ? t[k] : zero}), tick: () => { if (++steps > 3e6) throw new Error('infinite loop'); },
    Player: i => P[i], GetPlayerId: p => p ? p.id : 0, GetPlayerName: p => 'Player' + p.id, GetPlayerSlotState: p => humans.includes(p.id) || p.id === 4 || p.id === 5 ? 'on' : 'off', PLAYER_SLOT_STATE_PLAYING: 'on', GetPlayerController: p => p.id < 4 ? 'user' : 'computer', MAP_CONTROL_USER: 'user',
    PLAYER_STATE_RESOURCE_GOLD: 'gold', PLAYER_STATE_GIVES_BOUNTY: 'bounty', GetPlayerState: (p, s) => s === 'gold' ? gold[p.id] : 0, SetPlayerState: (p, s, v) => { if (s === 'gold') gold[p.id] = v; },
    CreateTrigger: () => { const t = {kind: 'trigger', actions: []}; triggers.push(t); return t; }, TriggerAddAction: (t, f) => { if (typeof f !== 'function') throw new Error('no function'); need(t, 'trigger', 'TriggerAddAction').actions.push(f); },
    TriggerRegisterTimerEvent: (t, d, rep) => timers.add({at: now + d, d, rep, on: true, trigger: need(t, 'trigger', 'TimerEvent')}), TriggerRegisterAnyUnitEventBJ: t => t.death = true, TriggerRegisterPlayerEvent: (t, p) => (t.leave ??= []).push(p.id), TriggerRegisterDialogEvent: (t, d) => need(d, 'dialog', 'DialogEvent').trigger = need(t, 'trigger', 'DialogEvent'),
    CreateTimer: () => { const t = {kind: 'timer', on: false}; timers.add(t); return t; }, TimerStart: (t, d, rep, f) => Object.assign(need(t, 'timer', 'TimerStart'), {at: now + d, d, rep, f, on: true}), PauseTimer: t => { need(t, 'timer', 'PauseTimer').on = false; }, GetExpiredTimer: () => ctx.timer ?? null,
    CreateTimerDialog: t => (need(t, 'timer', 'CreateTimerDialog'), {kind: 'td'}), TimerDialogDisplay: (d, on) => { need(d, 'td', 'TimerDialogDisplay').on = on; }, TimerDialogSetTitle: d => need(d, 'td', 'title'),
    DialogCreate: () => ({kind: 'dialog', buttons: []}), DialogAddButton: (d, s) => { const b = {kind: 'button', s}; d.buttons.push(b); return b; }, DialogDisplay: (p, d, on) => { if (on) p.dialog = need(d, 'dialog', 'DialogDisplay'); else p.dialog = null; }, DialogSetMessage: () => {}, GetClickedButton: () => ctx.button ?? null, GetTriggerPlayer: () => ctx.player ?? null,
    CreateMultiboard: () => ({kind: 'board', rows: 0, cells: {}}), MultiboardSetRowCount: (b, n) => b.rows = n, MultiboardSetColumnCount: (b, n) => b.cols = n, MultiboardGetItem: (b, r, c) => { if (r >= b.rows || c >= b.cols) throw new Error(`board: no such cell ${r},${c}`); return {b, r, c}; }, MultiboardSetItemValue: (m, s) => m.b.cells[m.r + ',' + m.c] = s,
    CreateUnit: (p, id, x, y) => { if (![x, y].every(Number.isFinite)) throw new Error('CreateUnit: bad point'); const u = {kind: 'unit', p, id, x, y, life: 1, order: 0, hero: /^[A-Z]/.test(id), level: 1, xp: 0, items: []}; units.push(u); return u; }, RemoveUnit: u => { u.life = 0; u.gone = true; }, ReviveHero: (u, x, y) => { if (u.life > 0) throw new Error('a living hero was revived'); u.life = 1; log.push([now, 'revive', u.p.id]); return true; },
    GetOwningPlayer: u => u ? u.p : null, GetUnitX: u => u.x, GetUnitY: u => u.y, GetWidgetLife: u => u.life * 100, GetUnitStatePercent: u => u.life * 100, GetUnitState: () => 100, SetUnitState: () => {}, SetWidgetLife: (u, v) => { u.life = Math.min(1, v / 100); }, GetHeroLevel: u => u.level, AddHeroXP: (u, n) => { u.xp += n; }, UnitAddItemById: (u, i) => u.items.push(i), GetUnitCurrentOrder: u => u.order, IssuePointOrder: (u, o) => { u.order = 1; return true; },
    GetTriggerUnit: () => ctx.unit ?? null, GetKillingUnit: () => ctx.killer ?? null, GetEnumUnit: () => ctx.each ?? null, CreateGroup: () => ({kind: 'group', s: new Set()}), GroupAddUnit: (g, u) => need(g, 'group', 'GroupAddUnit').s.add(u), GroupRemoveUnit: (g, u) => g.s.delete(u), IsUnitInGroup: (u, g) => g.s.has(u), ForGroup: (g, f) => { for (const u of [...g.s]) { const was = ctx; ctx = {...ctx, each: u}; f(); ctx = was; } },
    Rect: (a, b, c, d) => ({a, b, c, d}), GetRectMinX: r => r.a, GetRectMinY: r => r.b, GetRectMaxX: r => r.c, GetRectMaxY: r => r.d, GetRandomInt: (a, b) => a + Math.floor(Math.random() * (b - a + 1)), GetRandomReal: (a, b) => a + Math.random() * (b - a), ModuloInteger: (a, b) => ((a % b) + b) % b,
    I2S: n => { if (!Number.isInteger(n)) throw new Error('I2S: not an integer ' + n); return String(n); }, R2I: Math.trunc, I2R: n => n, DisplayTimedTextToPlayer: (p, x, y, d, s) => { if (p.id === humans[0]) log.push([now, 'say', s.replace(/\|c\w{8}|\|r/g, '')]); },
    CustomVictoryBJ: p => results[p.id] = 'victory', CustomDefeatBJ: p => results[p.id] = 'defeat', InitBlizzard: () => {}, GetCameraMargin: () => 0,
  };
  const scope = new Proxy(natives, {has: (t, k) => typeof k === 'string' && !['eval', 'undefined', 'Math'].includes(k), get: (t, k) => k === Symbol.unscopables ? undefined : k in t ? t[k] : /^[A-Z][A-Z0-9_]+$|^bj_/.test(k) ? k : quiet.test(k) ? () => {} : (unknown.add(k), () => {})});
  const g = new Function('scope', `with (scope) { return (function () { ${code} })(); }`)(scope); g.main();
  const death = (u, killer) => { u.life = 0; for (const t of triggers) if (t.death) fire(t, {unit: u, killer}); };
  const api = {g, P, units, gold, death, get now() { return now; }, foes: () => units.filter(u => u.p.id === 5 && u.life > 0), hero: i => g.get('udg_Hero')[i], click: (i, k) => { const d = P[i].dialog; if (!d) throw new Error('no choice dialog for player ' + i); fire(d.trigger, {player: P[i], button: d.buttons[k]}); }, leave: i => { for (const t of triggers) if (t.leave?.includes(i)) fire(t, {player: P[i]}); humans = humans.filter(h => h !== i); }};
  for (; now < 4000 && !Object.keys(results).length; now += .5) {
    for (const t of [...timers]) if (t.on && t.at <= now) { if (t.rep) t.at += t.d; else t.on = false; if (t.trigger) fire(t.trigger, {}); else { ctx = {timer: t}; t.f?.(); ctx = {}; } }
    script(api);
  }
  return {log, results, unknown, api, now};
}

let bad = 0; const check = (name, ok, why = '') => { console.log(`${ok ? 'ok    ' : 'ERROR'} ${name}${ok ? '' : ' ' + why}`); if (!ok) bad++; };
const picks = (a, list) => { if (a.now === 2) for (const [i, k] of list) a.click(i, k); }, kill = (a, by, n = 1) => { for (const u of a.foes().slice(0, n)) a.death(u, a.hero(by)); };
{ // One player clears everything, the hero dies once per wave.
  const seen = {}; let died = 0; const r = play([0], a => { picks(a, [[0, 0]]); const w = a.g.get('udg_Wave'); seen[w] = Math.max(seen[w] ?? 0, a.foes().length); if (a.hero(0) && a.foes().length && died < w && a.hero(0).life > 0) { died = w; a.death(a.hero(0), a.foes()[0]); } if (a.now % 2 === 0) kill(a, 0); });
  check('one player: victory after 15 waves', r.results[0] === 'victory' && r.api.g.get('udg_Wave') === 15, JSON.stringify(r.results)); check('the hero returned after every death', r.log.filter(l => l[1] === 'revive').length >= 14, r.log.filter(l => l[1] === 'revive').length);
  check('the hero has starting potions and experience for the waves', r.api.hero(0).items.length === 2 && r.api.hero(0).xp === 20 * 105, r.api.hero(0).xp); check('gold: 300 plus rewards for 14 waves', r.api.gold[0] === 300 + 80 * 14 + 15 * 105, r.api.gold[0]); check('the simulation knows every game function used', r.unknown.size === 0, [...r.unknown].join(', '));
  console.log('       enemies per wave:', Object.entries(seen).filter(([w]) => w > 0).map(([w, n]) => `${w}:${n}`).join(' '), `| match ${Math.round(r.now / 60)} min`); console.log(r.log.filter(l => l[1] === 'say').slice(0, 6).map(l => `       ${l[0]} s: ${l[2]}`).join('\n'));
}
{ const r = play([0, 1, 2, 3], a => { picks(a, [[0, 0], [1, 1], [3, 3]]); if (a.now === 100) a.leave(2); if (a.now % 1 === 0) kill(a, 3, 2); }); check('four players: the remaining three win', [0, 1, 3].every(i => r.results[i] === 'victory') && !r.results[2], JSON.stringify(r.results)); check('the player who did not choose got a random hero', r.api.units.some(u => u.p.id === 2 && u.hero)); }
{ const r = play([1], a => { picks(a, [[1, 2]]); if (a.now === 120) a.death(a.g.get('udg_Crystal'), a.foes()[0]); }); check('obelisk destroyed: defeat', r.results[1] === 'defeat' && r.now < 130, JSON.stringify(r.results)); }
{ const r = play([0], a => { picks(a, [[0, 1]]); if (a.now === 60) for (const u of a.foes()) u.order = 0; if (a.now === 70) a.stuck = a.foes().filter(u => u.order === 0).length; if (a.now === 80) { check('idle enemies march again', a.foes().length > 0 && a.stuck === 0, a.stuck); a.death(a.g.get('udg_Crystal'), a.foes()[0]); } }); check('defeat on the first wave', r.results[0] === 'defeat'); }
console.log(bad ? `errors ${bad}` : 'logic is fine'); process.exit(bad ? 1 : 0);
