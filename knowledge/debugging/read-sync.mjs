// Prints the keys that a map sent with SyncStoredInteger, from a 1.27b replay.
// node read-sync.mjs <file.w3g> [mission key, "auto" by default]
import fs from 'node:fs';
import zlib from 'node:zlib';

const [file, mission = 'auto'] = process.argv.slice(2);
if (!file) throw new Error('usage: node read-sync.mjs <file.w3g> [mission key]');
const data = fs.readFileSync(file), blocks = [];

// The header length is at 0x1c. A block: packed size, unpacked size, checksum, zlib data.
for (let at = data.readUInt32LE(0x1c); at + 8 < data.length;) {
  const size = data.readUInt16LE(at);
  if (!size) break;
  blocks.push(zlib.inflateSync(data.subarray(at + 8, at + 8 + size), {finishFlush: zlib.constants.Z_SYNC_FLUSH}));
  at += 8 + size;
}

// A sync action holds the cache name, the mission key and the key as strings with a trailing zero.
const log = Buffer.concat(blocks), mark = Buffer.from(mission + '\0');
for (let at = log.indexOf(mark); at >= 0; at = log.indexOf(mark, at + 1)) {
  const from = at + mark.length;
  console.log(log.toString('utf8', from, log.indexOf(0, from)));
}
