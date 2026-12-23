// Import and cinematics demo: custom model, icon, sound, voice and intro. Run: node maps/intro/make.mjs
// Every file is generated right here, the voice is the Windows English system voice. The game is not launched.
import fs from 'fs'; import path from 'path'; import zlib from 'zlib'; import { execFileSync } from 'child_process'; import { fileURLToPath } from 'url';
const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..'), out = path.join(root, 'out'), art = path.join(out, 'intro-art'), project = path.join(out, 'intro');
const exe = path.join(root, 'src/W3Kit.Cli/bin/Release/net10.0/w3kit.exe'); fs.mkdirSync(art, { recursive: true }); fs.rmSync(project, { recursive: true, force: true });
const run = (...a) => JSON.parse(execFileSync(exe, [...a, '--json', '-p', project], { cwd: root, maxBuffer: 1 << 26 }).toString());
const edit = (summary, ops) => { const f = path.join(art, 'ops.json'); fs.writeFileSync(f, JSON.stringify({ summary, ops })); const r = run('edit', f); for (const w of r.warnings) console.log('  !', w); return r; };

// ---------- images ----------
function png(file, w, h, f) {
    const raw = Buffer.alloc(h * (w * 4 + 1)); for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) { const c = f(x / w, y / h).map(v => Math.max(0, Math.min(255, Math.round(v)))); raw.set([c[0], c[1], c[2], c[3] ?? 255], y * (w * 4 + 1) + 1 + x * 4); }
    const chunk = (t, d) => { const b = Buffer.concat([Buffer.from(t), d]), r = Buffer.alloc(d.length + 12); r.writeUInt32BE(d.length); b.copy(r, 4); r.writeUInt32BE(zlib.crc32(b), d.length + 8); return r; };
    const head = Buffer.alloc(13); head.writeUInt32BE(w); head.writeUInt32BE(h, 4); head.set([8, 6, 0, 0, 0], 8); fs.writeFileSync(file, Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk('IHDR', head), chunk('IDAT', zlib.deflateSync(raw)), chunk('IEND', Buffer.alloc(0))]));
}
const hash = (x, y) => { const s = Math.sin(x * 127.1 + y * 311.7) * 43758.5453; return s - Math.floor(s); };
const noise = (x, y) => { const i = Math.floor(x), j = Math.floor(y), a = x - i, b = y - j, u = a * a * (3 - 2 * a), v = b * b * (3 - 2 * b); return (hash(i, j) * (1 - u) + hash(i + 1, j) * u) * (1 - v) + (hash(i, j + 1) * (1 - u) + hash(i + 1, j + 1) * u) * v; };
png(path.join(art, 'stone.png'), 128, 128, (u, v) => { const row = Math.floor(v * 6), x = u * 4 + (row % 2) / 2, seam = Math.min(x % 1, 1 - x % 1, (v * 6) % 1 * .6, (1 - (v * 6) % 1) * .6) < .05, n = noise(u * 24, v * 24) * 40 + noise(u * 6, v * 6) * 30, k = seam ? 45 : 95 + n + hash(Math.floor(x), row) * 25; return [k, k * .98, k * 1.05]; });
png(path.join(art, 'crystal.png'), 64, 64, (u, v) => { const n = noise(u * 5 + v * 3, v * 9); return [60 + n * 90, 170 + n * 85, 235 + n * 20]; });
png(path.join(art, 'icon.png'), 64, 64, (u, v) => { const x = Math.abs(u - .5) * 2, y = Math.abs(v - .5) * 2, d = x / .55 + y / .85, g = Math.max(0, 1 - Math.hypot(x, y)); return d < 1 ? [90 + (u < .5 ? 110 : 20), 190 + (v < .5 ? 60 : 0), 255] : [20 + g * 50, 25 + g * 90, 60 + g * 140]; });

// ---------- model: stone base, player color band and a floating crystal ----------
const o = ['mtllib shrine.mtl']; let n = 0;
const ring = (r, y, k, turn = 0) => Array.from({ length: k }, (_, i) => { const a = (i / k + turn) * Math.PI * 2; return [Math.cos(a) * r, y, Math.sin(a) * r]; });
function band(a, b, tile = 2) { const k = a.length; for (let i = 0; i < k; i++) { const j = (i + 1) % k; for (const p of [a[i], b[i], b[j], a[j]]) o.push(`v ${p.map(c => c.toFixed(4)).join(' ')}`); o.push(`vt ${i / k * tile} 0`, `vt ${i / k * tile} 1`, `vt ${(i + 1) / k * tile} 1`, `vt ${(i + 1) / k * tile} 0`); o.push(`f ${[1, 2, 3, 4].map(q => `${n + q}/${n + q}`).join(' ')}`); n += 4; } }
const top = (r, y, k) => band(ring(r, y, k), ring(.001, y, k), 3);
o.push('usemtl stone'); band(ring(1, 0, 8), ring(1, .25, 8)); band(ring(1, .25, 8), ring(.8, .3, 8)); band(ring(.8, .3, 8), ring(.62, 1, 8)); band(ring(.62, 1, 8), ring(.75, 1.08, 8)); band(ring(.75, 1.08, 8), ring(.75, 1.25, 8)); top(.75, 1.25, 8);
o.push('usemtl team_color'); band(ring(.76, 1.1, 8), ring(.76, 1.22, 8));
o.push('usemtl crystal'); band(ring(.02, 1.4, 6), ring(.42, 2, 6)); band(ring(.42, 2, 6), ring(.02, 3, 6));
fs.writeFileSync(path.join(art, 'shrine.obj'), o.join('\n')); fs.writeFileSync(path.join(art, 'shrine.mtl'), 'newmtl stone\nmap_Kd stone.png\nnewmtl crystal\nmap_Kd crystal.png\nnewmtl team_color\nKd 1 0 0\n');

// ---------- sound ----------
const rate = 22050; { const len = rate * 3, b = Buffer.alloc(44 + len * 2); b.write('RIFF'); b.writeUInt32LE(36 + len * 2, 4); b.write('WAVEfmt ', 8); b.writeUInt32LE(16, 16); b.writeUInt16LE(1, 20); b.writeUInt16LE(1, 22); b.writeUInt32LE(rate, 24); b.writeUInt32LE(rate * 2, 28); b.writeUInt16LE(2, 32); b.writeUInt16LE(16, 34); b.write('data', 36); b.writeUInt32LE(len * 2, 40);
    for (let i = 0; i < len; i++) { const t = i / rate; let s = 0; for (const [f, a, d] of [[392, .5, 1.6], [587.3, .35, 2], [784, .25, 2.6], [1180, .12, 4]]) s += Math.sin(2 * Math.PI * f * t) * a * Math.exp(-t * d); b.writeInt16LE(Math.round(s * Math.min(1, t * 200) * 22000), 44 + i * 2); } fs.writeFileSync(path.join(art, 'chime.wav'), b); }
const lines = [['guard', 'Guardian, the crystal is glowing again. The enemy must be close.'], ['mage', 'I can feel its power. While the shrine stands, the valley is safe.'], ['oath', 'Then we will not fall back. To arms!']];
fs.writeFileSync(path.join(art, 'voice.ps1'), '\uFEFF' + `Add-Type -AssemblyName System.Speech\n$ErrorActionPreference='Stop'\n$s = New-Object System.Speech.Synthesis.SpeechSynthesizer\n$v = $s.GetInstalledVoices() | Where-Object { $_.VoiceInfo.Culture.Name -like 'en-*' } | Select-Object -First 1\nif ($v) { $s.SelectVoice($v.VoiceInfo.Name) }\n$f = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(22050, 'Sixteen', 'Mono')\n` + lines.map(([k, t]) => `$s.SetOutputToWaveFile('${path.join(art, k + '.wav')}', $f); $s.Speak('${t}')`).join('\n') + '\n$s.Dispose()\n');
execFileSync('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', path.join(art, 'voice.ps1')]);

// ---------- map ----------
const A = f => path.join(art, f); run('new', project, '--size', '64x64', '--tileset', 'L', '--players', '1', '--name', 'The Shrine');
edit('terrain', [
    { op: 'map.set', name: 'The Shrine', author: 'w3kit', description: 'Demo: custom model, icon, voice-over and intro.', melee: false }, { op: 'player.set', slot: 0, start: [0, -900] },
    { op: 'terrain.noise', all: true, height: 40, size: 900, seed: 4 }, { op: 'terrain.cliff', rect: [-896, 0, 896, 1792], level: 3 }, { op: 'terrain.ramp', at: [0, 0], up: 'north', width: 512 }, { op: 'terrain.flatten', circle: [0, 900, 700] },
    { op: 'terrain.tile', circle: [0, 900, 420], tile: 'Lrok' }, { op: 'terrain.tile', path: [[0, -1100], [0, 700]], width: 260, tile: 'Ldrt' },
    { op: 'doodad.scatter', rect: [-3000, -2600, -1100, 2600], types: ['LTlt'], spacing: 190, density: .7, seed: 1 }, { op: 'doodad.scatter', rect: [1100, -2600, 3000, 2600], types: ['LTlt'], spacing: 190, density: .7, seed: 2 } ]);
edit('import', [
    { op: 'asset.add', source: A('shrine.obj'), height: 330 }, { op: 'icon.add', source: A('icon.png'), name: 'DawnShrine' },
    { op: 'object.create', kind: 'unit', base: 'hwtw', id: 'h0S0', set: { unam: 'Dawn Shrine', umdl: 'war3mapImported\\shrine.mdx', uico: 'ReplaceableTextures\\CommandButtons\\BTNDawnShrine.blp', usca: 1, ussc: 3, uhpm: 1200, utip: 'Dawn Shrine', utub: 'A custom model with a custom icon.' } },
    { op: 'object.create', kind: 'ability', base: 'AHtb', id: 'A0S0', set: { anam: 'Crystal Shard', aart: 'ReplaceableTextures\\CommandButtons\\BTNDawnShrine.blp', arar: 'ReplaceableTextures\\CommandButtons\\BTNDawnShrine.blp', atp1: 'Crystal Shard (|cffffcc00T|r)', aub1: 'Hurls a crystal shard at an enemy, dealing damage and stunning it.', aret: 'Learn Crystal Shard (|cffffcc00T|r)', arut: 'Hurls a crystal shard that damages and stuns.' } },
    { op: 'object.create', kind: 'unit', base: 'Hpal', id: 'H0S0', set: { unam: 'Shrine Guardian', upro: 'Arden', uhab: ['A0S0', 'AHds', 'AHad', 'AHre'] } },
    { op: 'unit.add', type: 'h0S0', owner: 0, at: [0, 960], facing: 270 }, { op: 'unit.add', type: 'H0S0', owner: 0, at: [-120, 560], facing: 60, level: 2 }, { op: 'unit.add', type: 'hsor', owner: 0, at: [140, 560], facing: 120 },
    ...[-240, 0, 240].map(x => ({ op: 'unit.add', type: 'hfoo', owner: 0, at: [x, -300], facing: 270 })), ...[-160, 0, 160].map(x => ({ op: 'unit.add', type: 'ngna', owner: 12, at: [x, -2000], facing: 90 })) ]);
edit('sound, cameras, intro', [
    { op: 'sound.add', name: 'chime', source: A('chime.wav') }, ...lines.map(([k]) => ({ op: 'sound.add', name: k, source: A(k + '.wav') })), { op: 'sound.add', name: 'theme', path: 'Sound\\Music\\mp3Music\\Human1.mp3', music: true },
    { op: 'camera.add', name: 'far', at: [0, 700], distance: 2600, angle: 335, rotation: 60 }, { op: 'camera.add', name: 'near', at: [0, 900], distance: 1100, angle: 345, rotation: 100, z: 120 }, { op: 'camera.add', name: 'heroes', at: [0, 580], distance: 750, angle: 340, rotation: 110, z: 60 }, { op: 'camera.add', name: 'road', at: [0, -1200], distance: 2000, angle: 325, rotation: 270 },
    { op: 'function.set', text: 'function Intro_Done takes nothing returns nothing\n    call ClearMapMusic()\n    call PlayMusic( gg_snd_theme )\n    call DisplayTimedTextToPlayer( GetLocalPlayer(), 0.0, 0.0, 10.0, "Defend the shrine!" )\nendfunction\n' },
    { op: 'cinematic.add', name: 'Intro', then: 'Intro_Done', shots: [
        { camera: 'far', to: 'near', time: 5, sound: 'chime' }, { camera: 'heroes', unit: 'H0S0', speaker: 'Arden', text: lines[0][1], sound: 'guard' }, { camera: 'near', unit: 'hsor', speaker: 'Sorceress', text: lines[1][1], sound: 'mage' }, { camera: 'road', unit: 'H0S0', speaker: 'Arden', text: lines[2][1], sound: 'oath' } ] } ]);
const c = run('check', '--all'); console.log('check', c.errors, 'errors', c.warnings, 'warnings', c.issues.map(i => `${i.where}: ${i.message}`));
const b = run('build', '-o', path.join(out, 'w3kit-intro.w3x')); console.log(b.path, b.bytes);
