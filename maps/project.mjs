// A thin wrapper around the w3kit command line, shared by the demo maps.
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

export const root = path.resolve(import.meta.dirname, '..');
export const out = path.join(root, 'out');

const exe = path.join(root, 'src/W3Kit.Cli/bin/Release/net10.0/w3kit.exe');

/** Creates an empty map project. A previous build of the same demo is replaced. */
export function createProject(folder, { name, tileset, players, size = '64x64' }) {
  if (!fs.existsSync(exe)) throw new Error('w3kit is not built yet, run: dotnet build w3kit.sln -c Release');
  if (fs.existsSync(folder)) {
    const isProject = ['w3kit.json', 'info.json'].some(file => fs.existsSync(path.join(folder, file)));
    if (!isProject) throw new Error(`${folder} is not a map project, leaving it alone`);
    fs.rmSync(folder, { recursive: true });
  }

  const run = (...args) => {
    try {
      return JSON.parse(execFileSync(exe, [...args, '--json'], { cwd: root, encoding: 'utf8', maxBuffer: 1 << 26 }));
    } catch (error) {
      throw new Error(error.stdout || error.message);
    }
  };

  run('new', folder, '--size', size, '--tileset', tileset, '--players', String(players), '--name', name);

  return {
    /** Applies a batch of operations: either all of them or none. */
    edit(summary, ops) {
      const file = path.join(os.tmpdir(), `w3kit-ops-${process.pid}.json`);
      fs.writeFileSync(file, JSON.stringify({ summary, ops }));
      try {
        const { warnings = [] } = run('edit', file, '-p', folder);
        console.log(`${summary}: ${ops.length} operations`);
        for (const warning of warnings) console.log(`  note: ${warning}`);
      } finally {
        fs.rmSync(file);
      }
    },

    /** Checks the whole map and packs it into a .w3x file. */
    build(file) {
      const { errors, warnings, issues } = run('check', '--all', '-p', folder);
      console.log(`check: ${errors} errors, ${warnings} warnings`);
      for (const issue of issues) console.log(`  ${issue.severity} ${issue.where}: ${issue.message}`);
      fs.mkdirSync(path.dirname(file), { recursive: true });
      console.log(`map: ${run('build', '-p', folder, '-o', file).path}`);
    },
  };
}

/** Path of a command button icon inside the game or the map. */
export const icon = name => `ReplaceableTextures\\CommandButtons\\BTN${name}.blp`;
