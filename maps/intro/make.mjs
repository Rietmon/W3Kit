// The Shrine: a small map with files of its own - a model, an icon, sounds - and a voiced intro.
// Run: node maps/intro/make.mjs
//
// assets.mjs draws the textures, builds the model and records the sounds, nothing is downloaded.
import path from 'node:path';
import { createProject, icon, out } from '../project.mjs';
import { createAssets } from './assets.mjs';

const art = path.join(out, 'intro-art');
const asset = file => path.join(art, file);

const lines = {
  guard: 'Guardian, the crystal is glowing again. The enemy must be close.',
  mage: 'I can feel its power. While the shrine stands, the valley is safe.',
  oath: 'Then we will not fall back. To arms!',
};
createAssets(art, lines);

const map = createProject(path.join(out, 'intro'), { name: 'The Shrine', tileset: 'L', players: 1 });

// A plateau in the north with a ramp, a road to it and forests on both sides.
const forest = { op: 'doodad.scatter', types: ['LTlt'], spacing: 190, density: .7 };
map.edit('terrain', [
  { op: 'map.set', name: 'The Shrine', author: 'w3kit', description: 'Demo: custom model, icon, voice-over and intro.', melee: false },
  { op: 'player.set', slot: 0, start: [0, -900] },
  { op: 'terrain.noise', all: true, height: 40, size: 900, seed: 4 },
  { op: 'terrain.cliff', rect: [-896, 0, 896, 1792], level: 3 },
  { op: 'terrain.ramp', at: [0, 0], up: 'north', width: 512 },
  { op: 'terrain.flatten', circle: [0, 900, 700] },
  { op: 'terrain.tile', circle: [0, 900, 420], tile: 'Lrok' },
  { op: 'terrain.tile', path: [[0, -1100], [0, 700]], width: 260, tile: 'Ldrt' },
  { ...forest, rect: [-3000, -2600, -1100, 2600], seed: 1 },
  { ...forest, rect: [1100, -2600, 3000, 2600], seed: 2 },
]);

// The model becomes a unit, the icon becomes the button of an ability.
const shrineIcon = icon('DawnShrine');
map.edit('objects', [
  { op: 'asset.add', source: asset('shrine.obj'), height: 330 },
  { op: 'icon.add', source: asset('icon.png'), name: 'DawnShrine' },
  { op: 'object.create', kind: 'unit', base: 'hwtw', id: 'h0S0', set: {
    unam: 'Dawn Shrine', utip: 'Dawn Shrine', utub: 'A custom model with a custom icon.',
    umdl: 'war3mapImported\\shrine.mdx', uico: shrineIcon, usca: 1, ussc: 3, uhpm: 1200,
  } },
  { op: 'object.create', kind: 'ability', base: 'AHtb', id: 'A0S0', set: {
    anam: 'Crystal Shard', aart: shrineIcon, arar: shrineIcon,
    atp1: 'Crystal Shard (|cffffcc00T|r)', aub1: 'Hurls a crystal shard at an enemy, dealing damage and stunning it.',
    aret: 'Learn Crystal Shard (|cffffcc00T|r)', arut: 'Hurls a crystal shard that damages and stuns.',
  } },
  { op: 'object.create', kind: 'unit', base: 'Hpal', id: 'H0S0', set: {
    unam: 'Shrine Guardian', upro: 'Arden', uhab: ['A0S0', 'AHds', 'AHad', 'AHre'],
  } },
]);

const neutralHostile = 12;
map.edit('units', [
  { op: 'unit.add', type: 'h0S0', owner: 0, at: [0, 960], facing: 270 },
  { op: 'unit.add', type: 'H0S0', owner: 0, at: [-120, 560], facing: 60, level: 2 },
  { op: 'unit.add', type: 'hsor', owner: 0, at: [140, 560], facing: 120 },
  ...[-240, 0, 240].map(x => ({ op: 'unit.add', type: 'hfoo', owner: 0, at: [x, -300], facing: 270 })),
  ...[-160, 0, 160].map(x => ({ op: 'unit.add', type: 'ngna', owner: neutralHostile, at: [x, -2000], facing: 90 })),
]);

// The intro: a flight to the shrine, then three lines with portraits. Esc skips it.
map.edit('intro', [
  { op: 'sound.add', name: 'chime', source: asset('chime.wav') },
  ...Object.keys(lines).map(name => ({ op: 'sound.add', name, source: asset(`${name}.wav`) })),
  { op: 'sound.add', name: 'theme', path: 'Sound\\Music\\mp3Music\\Human1.mp3', music: true }, // from the game itself

  { op: 'camera.add', name: 'far', at: [0, 700], distance: 2600, angle: 335, rotation: 60 },
  { op: 'camera.add', name: 'near', at: [0, 900], distance: 1100, angle: 345, rotation: 100, z: 120 },
  { op: 'camera.add', name: 'heroes', at: [0, 580], distance: 750, angle: 340, rotation: 110, z: 60 },
  { op: 'camera.add', name: 'road', at: [0, -1200], distance: 2000, angle: 325, rotation: 270 },

  // Runs when the intro ends or is skipped.
  { op: 'function.set', text: `function Intro_Done takes nothing returns nothing
    call ClearMapMusic()
    call PlayMusic( gg_snd_theme )
    call DisplayTimedTextToPlayer( GetLocalPlayer(), 0.0, 0.0, 10.0, "Defend the shrine!" )
endfunction
` },
  { op: 'cinematic.add', name: 'Intro', then: 'Intro_Done', shots: [
    { camera: 'far', to: 'near', time: 5, sound: 'chime' },
    { camera: 'heroes', unit: 'H0S0', speaker: 'Arden', text: lines.guard, sound: 'guard' },
    { camera: 'near', unit: 'hsor', speaker: 'Sorceress', text: lines.mage, sound: 'mage' },
    { camera: 'road', unit: 'H0S0', speaker: 'Arden', text: lines.oath, sound: 'oath' },
  ] },
]);

map.build(path.join(out, 'w3kit-intro.w3x'));
