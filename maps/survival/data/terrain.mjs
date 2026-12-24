// Terrain: a plateau with the obelisk, four ramps and roads from the gates.
// Coordinates are map units, one terrain cell is 128. +x is east, +y is north.

const center = [0, -256];

const roads = [
  [[0, 2944], [0, 700]],        // north
  [[3200, -256], [900, -256]],  // east
  [[0, -3456], [0, -1200]],     // south
  [[-3200, -256], [-900, -256]], // west
];

const northEast = [1900, 1650], southEast = [1900, -2150], southWest = [-1900, -2150], northWest = [-1900, 1650];
const corners = [northEast, southEast, southWest, northWest];

export const land = [
  // Three overlapping rectangles make a rounded plateau.
  { op: 'terrain.cliff', rect: [-1152, -896, 1152, 384], level: 3 },
  { op: 'terrain.cliff', rect: [-640, -1408, 640, 896], level: 3 },
  { op: 'terrain.cliff', rect: [-896, -1152, 896, 640], level: 3 },

  // One ramp per side, "up" is the direction of the climb.
  { op: 'terrain.ramp', at: [0, 960], width: 512, up: 'south' },
  { op: 'terrain.ramp', at: [0, -1472], width: 512, up: 'north' },
  { op: 'terrain.ramp', at: [1216, -256], width: 512, up: 'west' },
  { op: 'terrain.ramp', at: [-1216, -256], width: 512, up: 'east' },

  // Two ponds and two hills in the corners, light bumps everywhere, a flat arena.
  { op: 'terrain.water', circle: [...northEast, 480] },
  { op: 'terrain.water', circle: [...southWest, 480] },
  { op: 'terrain.raise', circle: [...northWest, 700], by: 140 },
  { op: 'terrain.raise', circle: [...southEast, 700], by: 140 },
  { op: 'terrain.noise', all: true, height: 24, size: 900, seed: 11 },
  { op: 'terrain.flatten', circle: [...center, 1000] },

  // Ground: grass, a trampled plateau, stone around the obelisk, dirt roads with ragged edges.
  { op: 'terrain.tile', all: true, tile: 'Fgrd', density: .35, seed: 3 },
  { op: 'terrain.tile', circle: [...center, 1050], tile: 'Fdrg', density: .8, seed: 4 },
  { op: 'terrain.tile', circle: [...center, 420], tile: 'Frok' },
  ...roads.map(path => ({ op: 'terrain.tile', path, width: 384, tile: 'Fdrt' })),
  ...roads.map((path, i) => ({ op: 'terrain.tile', path, width: 640, tile: 'Fdro', density: .3, seed: 20 + i })),
];

// Trees along the map edge, with gaps where the roads come in.
const edges = [
  [-3328, 2500, -500, 3072], [500, 2500, 3328, 3072],
  [-3328, -3584, -500, -3050], [500, -3584, 3328, -3050],
  [-3328, -3050, -2800, -800], [-3328, 300, -2800, 2500],
  [2800, -3050, 3328, -800], [2800, 300, 3328, 2500],
];

const torches = [
  [-300, 1500], [300, 1500], [-300, -2010], [300, -2010],
  [1760, 44], [1760, -556], [-1760, 44], [-1760, -556],
];

export const forest = [
  ...edges.map((rect, i) => ({ op: 'doodad.scatter', rect, types: ['FTtw'], density: .85, seed: 30 + i })),
  // Groves on the hills.
  ...[southEast, northWest].map((at, i) => ({ op: 'doodad.scatter', circle: [...at, 560], types: ['FTtw'], density: .55, seed: 50 + i })),
  // Rocks, shrubs and flowers.
  ...corners.map((at, i) => ({ op: 'doodad.scatter', circle: [...at, 900], types: ['LRrk', 'ZPsh', 'ZPfw'], density: .16, seed: 60 + i })),
  ...torches.map(at => ({ op: 'doodad.add', type: 'LOtz', at })),
];

// Enemies appear inside the gate regions, script/Waves.j picks the gates.
const gate = (name, x, y) => ({ op: 'region.add', name, rect: [x - 192, y - 192, x + 192, y + 192] });

export const placement = [
  { op: 'unit.add', type: 'n021', owner: 'passive', at: [-640, 256] },  // Apothecary
  { op: 'unit.add', type: 'n022', owner: 'passive', at: [640, 256] },   // Armorer
  { op: 'unit.add', type: 'nfoh', owner: 'passive', at: [-640, -832] }, // Fountain of Health
  gate('gate_N', 0, 2720),
  gate('gate_E', 2976, -256),
  gate('gate_S', 0, -3232),
  gate('gate_W', -2976, -256),
];
