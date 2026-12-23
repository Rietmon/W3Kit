// Draws a map scene or an object card from the ready data in scene.json. All decisions about what stands where are made in C#.
const log = [], say = (...a) => { if (log.length < 40) log.push(a.map(x => x && x.stack || (x && typeof x === 'object' ? x.error || x.message || '' : String(x))).join(' ').slice(0, 300)); };
for (const k of ['log', 'warn', 'error']) console[k] = say;
const post = (u, b) => fetch(u, { method: 'POST', body: b });
onerror = (m, s, l) => { post('done', JSON.stringify({ fatal: `${m} (${l})`, log })); };
onunhandledrejection = e => { post('done', JSON.stringify({ fatal: String(e.reason && e.reason.stack || e.reason), log })); };
const asset = p => 'asset?p=' + encodeURIComponent(p.replace(/\//g, '\\'));
const bin = (s, T) => { const b = atob(s), u = new Uint8Array(b.length); for (let i = 0; i < b.length; i++) u[i] = b.charCodeAt(i); return new T(u.buffer); };
const L = ModelViewer, H = L.viewer.handlers;

function viewer(w, h) {
  const c = document.createElement('canvas'); c.width = w; c.height = h; document.body.append(c); const v = new L.viewer.ModelViewer(c); const solve = s => typeof s === 'string' ? asset(s) : s;
  v.on('error', say); v.addHandler(H.mdx, solve, false); v.addHandler(H.blp); v.addHandler(H.tga); v.addHandler(H.dds); return { c, v, gl: v.gl, solve };
}

const LAND_V = `uniform mat4 u_vp;uniform vec4 u_box;attribute vec3 a_pos;attribute vec2 a_uv;attribute vec2 a_mix;varying vec2 v_uv;varying vec2 v_mix;varying vec2 v_at;varying vec2 v_xy;
void main(){v_uv=a_uv;v_mix=a_mix;v_xy=a_pos.xy;v_at=(a_pos.xy-u_box.xy)/u_box.zw;gl_Position=u_vp*vec4(a_pos,1.0);}`;
const LAND_F = `precision highp float;uniform sampler2D u_tex;uniform sampler2D u_shade;uniform vec4 u_play;varying vec2 v_uv;varying vec2 v_mix;varying vec2 v_at;varying vec2 v_xy;
void main(){vec4 c=texture2D(u_tex,v_uv);float a=max(c.a,v_mix.y);float k=v_mix.x*(1.0-0.42*texture2D(u_shade,v_at).r);
if(v_xy.x<u_play.x||v_xy.y<u_play.y||v_xy.x>u_play.z||v_xy.y>u_play.w)k*=0.35;gl_FragColor=vec4(c.rgb*k,a);}`;
const FLAT_V = `uniform mat4 u_vp;attribute vec3 a_pos;attribute vec2 a_uv;attribute vec4 a_col;varying vec2 v_uv;varying vec4 v_col;void main(){v_uv=a_uv;v_col=a_col;gl_Position=u_vp*vec4(a_pos,1.0);}`;
const FLAT_F = `precision highp float;uniform sampler2D u_tex;varying vec2 v_uv;varying vec4 v_col;void main(){gl_FragColor=texture2D(u_tex,v_uv)*v_col;}`;

class Land {
  constructor(o, s) {
    Object.assign(this, o); this.s = s; this.land = this.v.webgl.createShader(LAND_V, LAND_F); this.flat = this.v.webgl.createShader(FLAT_V, FLAT_F); this.parts = [];
    this.z = bin(s.surface, Float32Array); this.g = bin(s.ground, Float32Array); this.w = s.width; this.h = s.height; this.cols = s.width + 1;
    const n = this.n = new Float32Array(this.z.length), at = (x, y) => this.z[Math.min(Math.max(y, 0), s.height) * this.cols + Math.min(Math.max(x, 0), s.width)];
    for (let y = 0; y <= s.height; y++) for (let x = 0; x <= s.width; x++) n[y * this.cols + x] = light((at(x - 1, y) - at(x + 1, y)) / 256, (at(x, y - 1) - at(x, y + 1)) / 256, 1);
  }
  // Height at a point: a is an array of corner heights.
  height(x, y, a = this.z) {
    const s = this.s, fx = Math.min(Math.max((x - s.x) / 128, 0), this.w - 1e-4), fy = Math.min(Math.max((y - s.y) / 128, 0), this.h - 1e-4), i = fx | 0, j = fy | 0, u = fx - i, v = fy - j, q = j * this.cols + i;
    return (a[q] * (1 - u) + a[q + 1] * u) * (1 - v) + (a[q + this.cols] * (1 - u) + a[q + this.cols + 1] * u) * v;
  }
  buffer(f) { const b = this.gl.createBuffer(); this.gl.bindBuffer(this.gl.ARRAY_BUFFER, b); this.gl.bufferData(this.gl.ARRAY_BUFFER, f instanceof Float32Array ? f : new Float32Array(f), this.gl.STATIC_DRAW); return b; }
  pixels(w, h, data, filter) {
    const gl = this.gl, t = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, t); gl.pixelStorei(gl.UNPACK_ALIGNMENT, 1); gl.texImage2D(gl.TEXTURE_2D, 0, gl.LUMINANCE, w, h, 0, gl.LUMINANCE, gl.UNSIGNED_BYTE, data); gl.pixelStorei(gl.UNPACK_ALIGNMENT, 4);
    for (const [k, v] of [[gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE], [gl.TEXTURE_MIN_FILTER, filter], [gl.TEXTURE_MAG_FILTER, filter]]) gl.texParameteri(gl.TEXTURE_2D, k, v); return t;
  }
  async load() {
    const s = this.s, gl = this.gl, load = p => this.v.load(p, this.solve); this.white = this.pixels(1, 1, new Uint8Array([255]), gl.NEAREST); const sh = s.shadow && bin(s.shadow, Uint8Array);
    this.shade = sh && sh.length === s.width * s.height * 16 ? this.pixels(s.width * 4, s.height * 4, sh, gl.LINEAR) : this.pixels(1, 1, new Uint8Array([0]), gl.NEAREST);
    const tex = await Promise.all(s.textures.map(load)), cliffTex = await Promise.all(s.cliffTextures.map(load)), layers = bin(s.layers, Int32Array), by = s.textures.map(() => []);
    for (let i = 0; i < layers.length; i += 4) {
      const [tile, t, raw, base] = layers.subarray(i, i + 4), T = tex[t]; if (!T) continue; const wide = T.width > T.height, x = tile % s.width, y = tile / s.width | 0;
      const cell = !base ? raw : wide ? raw < 16 ? 16 + raw : raw === 16 ? 15 : 0 : raw === 0 ? 0 : 15, cx = (cell & 3) + (cell > 15 ? 4 : 0), cy = (cell & 15) >> 2, cw = wide ? 1 / 8 : 1 / 4, px = .5 / T.width, py = .5 / T.height, out = by[t];
      for (const k of [0, 1, 2, 1, 3, 2]) { const a = k & 1, b = k >> 1, q = (y + b) * this.cols + x + a; out.push(s.x + (x + a) * 128, s.y + (y + b) * 128, this.z[q], cx * cw + (a ? cw - px : px), cy / 4 + (b ? py : 1 / 4 - py), this.n[q], base); }
    }
    by.forEach((f, i) => f.length && this.parts.push({ b: this.buffer(f), n: f.length / 7, t: tex[i] }));
    // Cliffs and ramp sides: model vertices follow the height of the ground below them.
    const models = {}, cl = s.cliffTextures.map(() => []); await Promise.all([...new Set(s.cliffs.map(c => c[0]))].map(async p => { const r = await fetch(asset(p)); if (r.ok) { const m = new L.parsers.mdlx.Model(); m.load(new Uint8Array(await r.arrayBuffer())); models[p] = m; } }));
    for (const [p, type, x, y, z] of s.cliffs) for (const g of models[p] ? models[p].geosets : []) { const P = g.vertices, N = g.normals, U = g.uvSets[0], out = cl[type] || cl[0]; for (const i of g.faces) { const vx = x + P[i * 3], vy = y + P[i * 3 + 1]; out.push(vx, vy, z + P[i * 3 + 2] + this.height(vx, vy, this.g), U[i * 2], U[i * 2 + 1], light(N[i * 3], N[i * 3 + 1], N[i * 3 + 2]), 1); } }
    this.cliffs = cl.map((f, i) => ({ b: this.buffer(f), n: f.length / 7, t: cliffTex[i] })).filter(c => c.n && c.t);
    if (s.water) {
      const W = s.water, lv = bin(W.levels, Float32Array), f = [], col = d => { const m = (a, b, k) => a.map((v, i) => (v + (b[i] - v) * k) / 255); return d <= 64 ? m(W.shallow[0], W.shallow[1], Math.max(0, d - 10) / 54) : m(W.deep[0], W.deep[1], Math.min(1, (d - 64) / 8)); };
      for (const t of W.tiles) { const x = t % s.width, y = t / s.width | 0; for (const k of [0, 1, 2, 1, 3, 2]) { const a = k & 1, b = k >> 1, q = (y + b) * this.cols + x + a; f.push(s.x + (x + a) * 128, s.y + (y + b) * 128, lv[q], a, b, ...col(Math.max(0, lv[q] - this.z[q]))); } }
      this.water = { b: this.buffer(f), n: f.length / 9, t: await load(W.texture) };
    }
    if (s.pathing) {
      const p = bin(s.pathing, Uint8Array), f = [], put = (x, y, c) => { for (const k of [0, 1, 2, 1, 3, 2]) { const X = s.x + (x + (k & 1)) * 32, Y = s.y + (y + (k >> 1)) * 32; f.push(X, Y, this.height(X, Y) + 6, 0, 0, ...c); } };
      for (let i = 0; i < p.length; i++) { const v = p[i]; if (v & 2) put(i % (s.width * 4), i / (s.width * 4) | 0, [1, .1, .1, .45]); else if (v & 8) put(i % (s.width * 4), i / (s.width * 4) | 0, [1, .85, .1, .28]); } this.paths = { b: this.buffer(f), n: f.length / 9 };
    }
  }
  draw(sh, part, size, attrs, tex, wrap) {
    const gl = this.gl; gl.bindBuffer(gl.ARRAY_BUFFER, part.b); let o = 0; for (const [n, c] of attrs) { gl.vertexAttribPointer(sh.attribs[n], c, gl.FLOAT, false, size * 4, o); o += c * 4; }
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, tex); if (wrap) { gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, wrap); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, wrap); } gl.drawArrays(gl.TRIANGLES, 0, part.n);
  }
  reset() { const ex = this.v.webgl.extensions['ANGLE_instanced_arrays']; for (let i = 0; i < 8; i++) ex.vertexAttribDivisorANGLE(i, 0); const vao = this.v.webgl.extensions['OES_vertex_array_object']; if (vao) vao.bindVertexArrayOES(null); }
  opaque(vp) {
    const gl = this.gl, sh = this.land, s = this.s, A = [['a_pos', 3], ['a_uv', 2], ['a_mix', 2]]; this.reset(); this.v.webgl.useShader(sh); gl.enable(gl.DEPTH_TEST); gl.depthFunc(gl.LEQUAL); gl.depthMask(true); gl.disable(gl.CULL_FACE); gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);
    gl.uniformMatrix4fv(sh.uniforms.u_vp, false, vp); gl.uniform4f(sh.uniforms.u_box, s.x, s.y, s.width * 128, s.height * 128); gl.uniform4fv(sh.uniforms.u_play, s.playable); gl.uniform1i(sh.uniforms.u_tex, 0); gl.uniform1i(sh.uniforms.u_shade, 1); gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, this.shade);
    for (const p of this.parts) this.draw(sh, p, 7, A, p.t.webglResource, gl.CLAMP_TO_EDGE); for (const p of this.cliffs) this.draw(sh, p, 7, A, p.t.webglResource, gl.REPEAT);
  }
  clear(vp) {
    const gl = this.gl, sh = this.flat, A = [['a_pos', 3], ['a_uv', 2], ['a_col', 4]]; this.reset(); this.v.webgl.useShader(sh); gl.enable(gl.DEPTH_TEST); gl.depthFunc(gl.LEQUAL); gl.depthMask(false); gl.disable(gl.CULL_FACE); gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.uniformMatrix4fv(sh.uniforms.u_vp, false, vp); gl.uniform1i(sh.uniforms.u_tex, 0);
    if (this.water && this.water.t) this.draw(sh, this.water, 9, A, this.water.t.webglResource, gl.REPEAT); if (this.paths) this.draw(sh, this.paths, 9, A, this.white); gl.depthMask(true);
  }
}
const light = (x, y, z) => { const l = Math.hypot(x, y, z) || 1; return .62 + .5 * Math.max(0, (-.45 * x - .45 * y + .77 * z) / l); };

function pose(m, i) {
  const n = m.sequences.map(q => q.name.toLowerCase().trim()); let k = n.findIndex(q => /^stand(\s*-?\s*\d+)?$/.test(q)); if (k < 0) k = n.findIndex(q => q.startsWith('stand')); if (k < 0 && n.length) k = 0; if (k >= 0) { i.setSequence(k); i.sequenceLoopMode = 2; }
}
const turn = a => { const r = a * Math.PI / 360; return [0, 0, Math.sin(r), Math.cos(r)]; };
async function place(o, scene, list) {
  const got = {}; await Promise.all([...new Set(list.map(x => x.m))].map(async p => { got[p] = await o.v.load(p, o.solve); })); const extra = {};
  await Promise.all([...new Set(list.filter(x => x.tex).map(x => x.tex))].map(async p => { extra[p] = await o.v.load(p, o.solve); }));
  for (const x of list) {
    const m = got[x.m]; if (!m || !m.addInstance) { x.lost = true; continue; } const i = m.addInstance(); i.move([x.x, x.y, x.z]); i.rotateLocal(turn(x.a)); i.scale(x.s); i.setTeamColor(x.team || 0); if (x.c) i.setVertexColor([...x.c, 1]);
    if (x.tex && extra[x.tex]) m.textures.forEach((t, k) => { if (t.replaceableId === x.texId) i.setTexture(k, extra[x.tex]); }); i.setScene(scene); pose(m, i); x.i = i;
  }
  await o.v.whenAllLoaded();
}

function frame(o, scene, land) { const vp = scene.camera.viewProjectionMatrix; scene.startFrame(); if (land) land.opaque(vp); scene.renderOpaque(); if (land) land.clear(vp); scene.renderTranslucent(); }
function project(cam, w, h, p) { const m = cam.viewProjectionMatrix, [x, y, z] = p, q = m[3] * x + m[7] * y + m[11] * z + m[15]; if (q <= 0) return null; return [((m[0] * x + m[4] * y + m[8] * z + m[12]) / q + 1) / 2 * w, (1 - (m[1] * x + m[5] * y + m[9] * z + m[13]) / q) / 2 * h]; }
const save = async (c, type) => post('image', await new Promise(r => c.toBlob(r, type, .9)));

async function map(s) {
  const o = viewer(s.size[0], s.size[1]), [W, Hh] = s.size, scene = o.v.addScene(), land = new Land(o, s), cam = scene.camera, C = s.camera; scene.color.set([.09, .11, .15]);
  await Promise.all([land.load(), place(o, scene, s.objects)]);
  const tz = C.to[2] ?? land.height(C.to[0], C.to[1]), to = [C.to[0], C.to[1], tz], rad = Math.PI / 180;
  if (C.span) { const k = Math.max(C.span[1], C.span[0] * Hh / W) / 2; cam.ortho(-k * W / Hh, k * W / Hh, -k, k, 1, 30000); cam.moveToAndFace([to[0], to[1], 12000], [to[0], to[1], 0], [0, 1, 0]); }
  else { cam.perspective(C.fov * rad, W / Hh, 16, Math.max(12000, C.distance * 6)); const p = C.pitch * rad, y = C.yaw * rad, d = C.distance; cam.moveToAndFace([to[0] - d * Math.cos(p) * Math.cos(y), to[1] - d * Math.cos(p) * Math.sin(y), to[2] + d * Math.sin(p)], to, [0, 0, 1]); }
  for (let i = 0; i < 24; i++) o.v.update(1000 / 24); frame(o, scene, land);
  const c = document.createElement('canvas'); c.width = W; c.height = Hh; const g = c.getContext('2d'); g.drawImage(o.c, 0, 0); const P = p => project(cam, W, Hh, p), G = (x, y) => P([x, y, land.height(x, y) + 4]), inside = p => p && p[0] >= 0 && p[1] >= 0 && p[0] < W && p[1] < Hh; g.lineJoin = 'round';
  const text = (t, x, y, col, size = 13) => { g.font = `600 ${size}px Segoe UI, Arial`; g.lineWidth = 3; g.strokeStyle = 'rgba(0,0,0,.85)'; g.strokeText(t, x, y); g.fillStyle = col; g.fillText(t, x, y); };
  const line = (x0, y0, x1, y1) => { const n = Math.max(1, Math.ceil(Math.hypot(x1 - x0, y1 - y0) / 64)); let on = false; g.beginPath(); for (let i = 0; i <= n; i++) { const p = G(x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n); if (p && p[0] > -W && p[0] < 2 * W && p[1] > -Hh && p[1] < 2 * Hh) { on ? g.lineTo(...p) : g.moveTo(...p); on = true; } else on = false; } g.stroke(); };
  const [l, b, r, t] = s.playable;
  if (s.grid) {
    const st = s.grid; g.strokeStyle = 'rgba(255,255,255,.4)'; g.lineWidth = 1; for (let x = Math.ceil(l / st) * st; x <= r; x += st) line(x, b, x, t); for (let y = Math.ceil(b / st) * st; y <= t; y += st) line(l, y, r, y);
    let last = []; for (let y = Math.ceil(b / st) * st; y <= t; y += st) for (let x = Math.ceil(l / st) * st; x <= r; x += st) { const p = G(x, y); if (inside(p) && !last.some(q => Math.abs(q[0] - p[0]) < 84 && Math.abs(q[1] - p[1]) < 16)) { text(`${x},${y}`, p[0] + 3, p[1] - 3, '#cfe6ff', 11); last.push(p); } }
  }
  for (const q of s.regions || []) { g.strokeStyle = '#6cf'; g.lineWidth = 2; const [a, d, e, f] = q.rect; line(a, d, e, d); line(e, d, e, f); line(e, f, a, f); line(a, f, a, d); const p = G((a + e) / 2, (d + f) / 2); if (inside(p)) text(q.name, p[0] - g.measureText(q.name).width / 2, p[1], '#9df'); }
  const seen = [], boxes = []; let hidden = 0, total = 0;
  for (const x of s.objects) {
    if (!x.n && x.n !== 0) continue; const p = P([x.x, x.y, x.z]); if (!inside(p)) continue; total++; if (x.lost) say('no model: ' + x.m); if (!x.label) continue; seen.push({ n: x.n, id: x.id, name: x.name, x: x.x, y: x.y, px: p.map(Math.round), ...(x.lost || x.stub ? { model: 'no model' } : {}) });
    if (!s.labels) continue; const T = `${x.name} #${x.n}`; g.font = '600 12px Segoe UI, Arial'; const w = g.measureText(T).width; let y = p[1] + 14, k = 0; while (k < 5 && boxes.some(q => Math.abs(q[1] - y) < 13 && p[0] - w / 2 < q[2] && p[0] + w / 2 > q[0])) { y += 13; k++; } if (k === 5) { hidden++; continue; } boxes.push([p[0] - w / 2, y, p[0] + w / 2]); text(T, p[0] - w / 2, y, x.color || '#fff', 12);
  }
  await save(c, 'image/jpeg'); const inv = cam.inverseViewProjectionMatrix, ray = (x, y) => { const f = z => { const a = [x / W * 2 - 1, 1 - y / Hh * 2, z], q = inv[3] * a[0] + inv[7] * a[1] + inv[11] * z + inv[15]; return [0, 1, 2].map(i => (inv[i] * a[0] + inv[i + 4] * a[1] + inv[i + 8] * z + inv[i + 12]) / q); }, a = f(-1), d = f(1), k = (tz - a[2]) / (d[2] - a[2]); return k > 0 && k <= 1 ? [Math.round(a[0] + (d[0] - a[0]) * k), Math.round(a[1] + (d[1] - a[1]) * k)] : null; };
  const lost = {}; for (const x of s.objects) if (x.lost) lost[x.m] = 1; await post('done', JSON.stringify({ corners: { topLeft: ray(0, 0), topRight: ray(W, 0), bottomRight: ray(W, Hh), bottomLeft: ray(0, Hh), center: ray(W / 2, Hh / 2) }, objects: seen, inFrame: total, labelsHidden: hidden, lost: Object.keys(lost), log }));
}

async function image(p) { if (!p) return null; const r = await fetch(asset(p)); if (!r.ok) return null; const b = await r.arrayBuffer(), u = new Uint8Array(b), c = document.createElement('canvas'); try { let d; if (u[0] === 66 && u[1] === 76) { const i = new L.parsers.blp.Image(); i.load(u); d = i.getMipmap(0); } else { const i = new L.parsers.tga.Image(); i.load(u); d = i.data; } for (let k = 3; k < d.data.length; k += 4) d.data[k] = 255; c.width = d.width; c.height = d.height; c.getContext('2d').putImageData(d, 0, 0); return c; } catch (e) { say(e); return null; } }
// Text with game colors: |cAARRGGBB, |r, |n.
function rich(g, s, x, y, w, size, lh, dry) {
  g.font = `${size}px Segoe UI, Arial`; let col = '#e8e8e8', X = x; for (const t of s.split(/(\|c[0-9a-fA-F]{8}|\|[rRnN]|\n|\s+)/)) { if (!t) continue; if (/^\|c/i.test(t)) { col = '#' + t.slice(4); continue; } if (/^\|r$/i.test(t)) { col = '#e8e8e8'; continue; } if (/^(\|n|\n)$/i.test(t)) { X = x; y += lh; continue; } const tw = g.measureText(t).width; if (X + tw > x + w && X > x && t.trim()) { X = x; y += lh; } if (!dry) { g.fillStyle = col; g.fillText(t, X, y); } X += tw; } return y + lh;
}
async function card(s) {
  const k = s.card, mw = s.objects.length ? 460 : 0, W = mw + 600, c = document.createElement('canvas'), g = c.getContext('2d'); let bounds = null; const icon = await image(k.icon), small = await Promise.all(k.icons.map(i => image(i.icon)));
  const paint = dry => {
    const x = mw + 24, w = W - x - 24; let y = 24; if (icon) { if (!dry) g.drawImage(icon, x, y, 72, 72); } const tx = icon ? x + 88 : x; g.font = '600 24px Segoe UI, Arial'; if (!dry) { g.fillStyle = '#ffd24a'; g.fillText(k.title, tx, y + 26); g.font = '14px Segoe UI, Arial'; g.fillStyle = '#9fb0c0'; g.fillText(k.subtitle, tx, y + 50); } y += icon ? 96 : 76;
    if (k.stats.length) { g.font = '14px Segoe UI, Arial'; k.stats.forEach(([a, b], i) => { const cx = x + i % 2 * (w / 2), cy = y + (i / 2 | 0) * 21; if (!dry) { g.fillStyle = '#9fb0c0'; g.fillText(a, cx, cy); g.fillStyle = '#fff'; g.fillText(b, cx + 130, cy); } }); y += Math.ceil(k.stats.length / 2) * 21 + 12; }
    for (const t of k.texts) { if (t.title) y = rich(g, t.title, x, y, w, 16, 22, dry); if (t.text) y = rich(g, t.text, x, y, w, 14, 19, dry); y += 10; }
    k.icons.forEach((i, n) => { const cx = x + n % 2 * (w / 2), cy = y + (n / 2 | 0) * 48; if (dry) return; if (small[n]) g.drawImage(small[n], cx, cy - 14, 40, 40); else { g.strokeStyle = i.icon || i.bad ? '#f55' : '#556'; g.strokeRect(cx + .5, cy - 13.5, 39, 39); } g.font = '13px Segoe UI, Arial'; g.fillStyle = '#fff'; let nm = i.name; while (g.measureText(nm).width > w / 2 - 52 && nm.length > 3) nm = nm.slice(0, -2); g.fillText(nm === i.name ? nm : nm + '...', cx + 48, cy + 3); g.fillStyle = '#9fb0c0'; g.fillText(i.id, cx + 48, cy + 20); }); return y + Math.ceil(k.icons.length / 2) * 48;
  };
  const Hh = Math.min(1600, Math.max(mw ? 480 : 160, paint(true) + 8)); c.width = W; c.height = Hh; g.fillStyle = '#14181f'; g.fillRect(0, 0, W, Hh);
  if (mw) {
    const o = viewer(mw, Hh), scene = o.v.addScene(), cam = scene.camera; scene.color.set([.17, .2, .25]); await place(o, scene, s.objects); const i = s.objects[0].i;
    if (i) {
      const b = i.getBounds(), sc = s.objects[0].s[0]; let to = [b.x * sc, b.y * sc, b.z * sc], d = Math.max(60, b.r * sc) * 3.2; const px = new Uint8Array(mw * Hh * 4), gl = o.gl, pitch = .3; for (let q = 0; q < 24; q++) { look(); o.v.update(1000 / 24); }
      function look() { cam.perspective(.6, mw / Hh, Math.max(1, d / 100), d * 10); cam.moveToAndFace([to[0], to[1] - d * Math.cos(pitch), to[2] + d * Math.sin(pitch)], to, [0, 0, 1]); }
      // The model fits itself into the frame: bounds in the files are often wrong.
      for (let q = 0; q < 6; q++) { look(); o.v.update(0); frame(o, scene); gl.readPixels(0, 0, mw, Hh, gl.RGBA, gl.UNSIGNED_BYTE, px); let x0 = mw, x1 = -1, y0 = Hh, y1 = -1; const r0 = px[0], g0 = px[1], b0 = px[2]; for (let y = 0; y < Hh; y += 2) for (let x = 0; x < mw; x += 2) { const p = (y * mw + x) * 4; if (Math.abs(px[p] - r0) + Math.abs(px[p + 1] - g0) + Math.abs(px[p + 2] - b0) > 24) { x0 = Math.min(x0, x); x1 = Math.max(x1, x); y0 = Math.min(y0, y); y1 = Math.max(y1, y); } }
        if (x1 < 0) { bounds = 'empty'; break; } bounds = 'ok'; const u = 2 * d * Math.tan(.3) / Hh, dx = ((x0 + x1) / 2 - mw / 2) * u, dy = ((y0 + y1) / 2 - Hh / 2) * u; to = [to[0] + dx, to[1] + dy * Math.sin(pitch), to[2] + dy * Math.cos(pitch)]; const fill = Math.max((x1 - x0) / mw, (y1 - y0) / Hh); d *= Math.max(.3, Math.min(2, fill >= .97 ? 1.6 : fill / .86)); }
      look(); o.v.update(0); frame(o, scene); g.drawImage(o.c, 0, 0);
    } else { g.fillStyle = '#f66'; g.font = '16px Segoe UI, Arial'; g.fillText('model not found', 30, 40); }
  }
  paint(false); await save(c, 'image/png'); await post('done', JSON.stringify({ size: [W, Hh], lost: s.objects.filter(x => x.lost).map(x => x.m), ...(bounds === 'empty' ? { note: 'the model draws nothing in pose stand' } : {}), icon: !!icon || !k.icon, noIcon: k.icons.filter((i, n) => !small[n] && i.icon).map(i => i.id), log }));
}
fetch('scene.json').then(r => r.json()).then(s => s.card ? card(s) : map(s));
