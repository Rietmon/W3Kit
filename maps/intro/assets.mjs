// Generates every file of the demo: textures, an icon, a model and sounds.
// In a real map these would come from an image editor, Blender and a microphone.
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';

/** Writes all files into the folder. "lines" maps a file name to the text to be spoken. */
export function createAssets(folder, lines) {
  fs.mkdirSync(folder, { recursive: true });
  const file = name => path.join(folder, name);

  fs.writeFileSync(file('stone.png'), png(128, 128, stone));
  fs.writeFileSync(file('crystal.png'), png(64, 64, crystal));
  fs.writeFileSync(file('icon.png'), png(64, 64, iconImage));
  fs.writeFileSync(file('shrine.obj'), shrineModel());
  fs.writeFileSync(file('shrine.mtl'), shrineMaterials);
  fs.writeFileSync(file('chime.wav'), chime());
  recordVoice(file, lines);
}

// ---------- images ----------

/** A PNG file. color(u, v) returns [r, g, b] for a point, u and v go from 0 to 1. */
function png(width, height, color) {
  const stride = width * 4 + 1; // every row starts with a filter byte, 0 means no filter
  const pixels = Buffer.alloc(height * stride);
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      const rgb = color(x / width, y / height).map(value => Math.max(0, Math.min(255, Math.round(value))));
      pixels.set([...rgb, 255], y * stride + 1 + x * 4);
    }
  }

  const chunk = (type, data) => {
    const body = Buffer.concat([Buffer.from(type), data]);
    const result = Buffer.alloc(data.length + 12);
    result.writeUInt32BE(data.length);
    body.copy(result, 4);
    result.writeUInt32BE(zlib.crc32(body), data.length + 8);
    return result;
  };
  const header = Buffer.alloc(13);
  header.writeUInt32BE(width);
  header.writeUInt32BE(height, 4);
  header.set([8, 6, 0, 0, 0], 8); // 8 bits per channel, RGBA

  const signature = Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]);
  return Buffer.concat([signature, chunk('IHDR', header), chunk('IDAT', zlib.deflateSync(pixels)), chunk('IEND', Buffer.alloc(0))]);
}

/** A repeatable random number from 0 to 1 for a grid point. */
function hash(x, y) {
  const value = Math.sin(x * 127.1 + y * 311.7) * 43758.5453;
  return value - Math.floor(value);
}

/** Smooth noise from 0 to 1. */
function noise(x, y) {
  const i = Math.floor(x), j = Math.floor(y), a = x - i, b = y - j;
  const u = a * a * (3 - 2 * a), v = b * b * (3 - 2 * b);
  return (hash(i, j) * (1 - u) + hash(i + 1, j) * u) * (1 - v)
    + (hash(i, j + 1) * (1 - u) + hash(i + 1, j + 1) * u) * v;
}

/** Brickwork: six rows, every other one is shifted by half a brick. */
function stone(u, v) {
  const row = Math.floor(v * 6);
  const x = u * 4 + (row % 2) / 2;
  const toSeam = Math.min(x % 1, 1 - x % 1, (v * 6) % 1 * .6, (1 - (v * 6) % 1) * .6);
  const grain = noise(u * 24, v * 24) * 40 + noise(u * 6, v * 6) * 30;
  const gray = toSeam < .05 ? 45 : 95 + grain + hash(Math.floor(x), row) * 25;
  return [gray, gray * .98, gray * 1.05];
}

function crystal(u, v) {
  const n = noise(u * 5 + v * 3, v * 9);
  return [60 + n * 90, 170 + n * 85, 235 + n * 20];
}

/** A faceted crystal on a dark glowing background. */
function iconImage(u, v) {
  const x = Math.abs(u - .5) * 2, y = Math.abs(v - .5) * 2;
  if (x / .55 + y / .85 < 1) return [90 + (u < .5 ? 110 : 20), 190 + (v < .5 ? 60 : 0), 255];
  const glow = Math.max(0, 1 - Math.hypot(x, y));
  return [20 + glow * 50, 25 + glow * 90, 60 + glow * 140];
}

// ---------- model ----------

// A material with "team" in its name is painted in the color of the player.
const shrineMaterials = `newmtl stone
map_Kd stone.png
newmtl crystal
map_Kd crystal.png
newmtl team_color
Kd 1 0 0
`;

/** An OBJ model: a stone pedestal, a band in the player color and a floating crystal. */
function shrineModel() {
  const obj = ['mtllib shrine.mtl'];
  let vertices = 0;

  const ring = (radius, height, sides) => Array.from({ length: sides }, (_, i) => {
    const angle = i / sides * Math.PI * 2;
    return [Math.cos(angle) * radius, height, Math.sin(angle) * radius];
  });

  // Joins two rings with quads. "tile" is how many times the texture repeats around.
  const band = (lower, upper, tile = 2) => {
    const sides = lower.length;
    for (let i = 0; i < sides; i++) {
      const next = (i + 1) % sides, left = i / sides * tile, right = (i + 1) / sides * tile;
      for (const point of [lower[i], upper[i], upper[next], lower[next]]) obj.push(`v ${point.map(c => c.toFixed(4)).join(' ')}`);
      obj.push(`vt ${left} 0`, `vt ${left} 1`, `vt ${right} 1`, `vt ${right} 0`);
      obj.push(`f ${[1, 2, 3, 4].map(n => `${vertices + n}/${vertices + n}`).join(' ')}`);
      vertices += 4;
    }
  };

  obj.push('usemtl stone');
  const pedestal = [[1, 0], [1, .25], [.8, .3], [.62, 1], [.75, 1.08], [.75, 1.25]]; // radius, height
  for (let i = 1; i < pedestal.length; i++) band(ring(...pedestal[i - 1], 8), ring(...pedestal[i], 8));
  band(ring(.75, 1.25, 8), ring(.001, 1.25, 8), 3); // the lid

  obj.push('usemtl team_color');
  band(ring(.76, 1.1, 8), ring(.76, 1.22, 8));

  obj.push('usemtl crystal');
  band(ring(.02, 1.4, 6), ring(.42, 2, 6));
  band(ring(.42, 2, 6), ring(.02, 3, 6));

  return obj.join('\n');
}

// ---------- sound ----------

/** A three second bell: four tones that fade at different speeds. Mono WAV, 16 bit. */
function chime() {
  const rate = 22050, samples = rate * 3;
  const tones = [[392, .5, 1.6], [587.3, .35, 2], [784, .25, 2.6], [1180, .12, 4]]; // frequency, volume, fade

  const wav = Buffer.alloc(44 + samples * 2);
  wav.write('RIFF');
  wav.writeUInt32LE(36 + samples * 2, 4);
  wav.write('WAVEfmt ', 8);
  wav.writeUInt32LE(16, 16);       // size of the format block
  wav.writeUInt16LE(1, 20);        // PCM
  wav.writeUInt16LE(1, 22);        // one channel
  wav.writeUInt32LE(rate, 24);
  wav.writeUInt32LE(rate * 2, 28); // bytes per second
  wav.writeUInt16LE(2, 32);        // bytes per sample
  wav.writeUInt16LE(16, 34);       // bits per sample
  wav.write('data', 36);
  wav.writeUInt32LE(samples * 2, 40);

  for (let i = 0; i < samples; i++) {
    const time = i / rate, attack = Math.min(1, time * 200);
    let sum = 0;
    for (const [frequency, volume, fade] of tones) sum += Math.sin(2 * Math.PI * frequency * time) * volume * Math.exp(-time * fade);
    wav.writeInt16LE(Math.round(sum * attack * 22000), 44 + i * 2);
  }
  return wav;
}

/** Speaks the lines with the Windows voice, an English one if it is installed. */
function recordVoice(file, lines) {
  const quote = text => `'${text.replaceAll("'", "''")}'`;
  const script = `$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Speech
$speech = New-Object System.Speech.Synthesis.SpeechSynthesizer
$voice = $speech.GetInstalledVoices() | Where-Object { $_.VoiceInfo.Culture.Name -like 'en-*' } | Select-Object -First 1
if ($voice) { $speech.SelectVoice($voice.VoiceInfo.Name) }
$format = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(22050, 'Sixteen', 'Mono')
${Object.entries(lines).map(([name, text]) => `$speech.SetOutputToWaveFile(${quote(file(`${name}.wav`))}, $format); $speech.Speak(${quote(text)})`).join('\n')}
$speech.Dispose()
`;
  fs.writeFileSync(file('voice.ps1'), `\uFEFF${script}`); // PowerShell 5 needs the BOM to read UTF-8
  execFileSync('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', file('voice.ps1')]);
}
