// Stage 0: a 3D map scene in headless Edge, data comes straight from the client MPQ 1.27b.
// node shot.mjs <game folder> <viewer.min.js> <map> <output folder> <prefix> [gpu|soft]
import http from 'http'; import fs from 'fs'; import path from 'path'; import os from 'os'; import { spawn } from 'child_process';
import { Mpq } from './mpq.mjs';
const [game, lib, mapFile, out, prefix, mode = 'gpu'] = process.argv.slice(2);
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'w3kit-')); fs.mkdirSync(out, { recursive: true });
const [patch, local, x, base] = ['War3Patch.mpq', 'war3xlocal.mpq', 'war3x.mpq', 'war3.mpq'].map(n => new Mpq(path.join(game, n)));
const nested = {};
function tileset(t) {
  return nested[t] ??= [[x, 'x'], [base, 'b']].flatMap(([a, k]) => { const d = a.read(t + '.mpq'); if (!d) return []; const f = path.join(tmp, `${t}-${k}.mpq`); fs.writeFileSync(f, d); return [new Mpq(f)]; });
}
const missing = new Map(); let served = 0;
function find(name, t) {
  const names = [name]; if (/\.mdl$/i.test(name)) names.unshift(name.slice(0, -1) + 'x'); if (/\.tga$/i.test(name)) names.push(name.slice(0, -3) + 'blp');
  for (const n of names) for (const a of [...(t ? tileset(t.toUpperCase()) : []), patch, local, x, base]) { try { const b = a.read(n); if (b) return b; } catch (e) { missing.set(n, e.message); } }
  return null;
}
const page = `<!doctype html><body style="margin:0"><canvas id=c width=1280 height=720></canvas><script src=/lib.js></script><script>
const log=[];for(const k of ['log','warn','error']){console[k]=(...a)=>log.push(k+': '+a.map(x=>x&&x.stack||(typeof x==='object'?JSON.stringify(x)?.slice(0,200):String(x))).join(' '));}
onerror=(m,s,l)=>{log.push('onerror '+m+' '+l)};onunhandledrejection=e=>log.push('reject '+(e.reason&&e.reason.stack||e.reason));
const post=(u,b)=>fetch(u,{method:'POST',body:b});const sleep=ms=>new Promise(r=>setTimeout(r,ms));
(async()=>{try{
 const t0=performance.now();const c=document.getElementById('c');const V=ModelViewer.viewer.handlers.War3MapViewer;
 const v=new V(c,(s,p)=>typeof s==='string'?'/asset?t='+(p&&p.tileset||'')+'&p='+encodeURIComponent(s.replace(/\\//g,'\\\\')):s,false);
 const dbg=v.gl.getExtension('WEBGL_debug_renderer_info');const gpu=dbg?v.gl.getParameter(dbg.UNMASKED_RENDERER_WEBGL):'?';
 for(let i=0;i<300&&!v.loadedBaseFiles;i++)await sleep(50);
 v.loadMap(await (await fetch('/map')).arrayBuffer());const m=v.map;
 for(let i=0;i<300&&!(m.terrainReady&&m.cliffsReady);i++)await sleep(50);
 let last=-1,still=0;for(let i=0;i<200&&still<6;i++){await sleep(100);const n=m.doodads.length+m.units.length;still=n===last?still+1:0;last=n;}
 await v.whenAllLoaded();const loaded=performance.now()-t0;
 const W=m.columns*128,H=m.rows*128,ox=m.centerOffset[0],oy=m.centerOffset[1],cx=ox+W/2,cy=oy+H/2;const cam=m.worldScene.camera;
 const sl=m.units.find(u=>u.row===undefined);const p=sl?sl.instance.localLocation:[cx,cy,0];
 const shots={top:()=>{const h=Math.max(H,W*9/16)/2;cam.ortho(-h*16/9,h*16/9,-h,h,1,20000);cam.moveToAndFace([cx,cy,8000],[cx,cy,0],[0,1,0]);},
  over:()=>{cam.perspective(0.9,16/9,16,60000);const d=Math.max(W,H)*0.75;cam.moveToAndFace([cx,cy-d,d*0.95],[cx,cy-H*0.05,0],[0,0,1]);},
  game:()=>{cam.perspective(0.87,16/9,16,10000);const a=56*Math.PI/180;cam.moveToAndFace([p[0],p[1]-1650*Math.cos(a),p[2]+1650*Math.sin(a)],[p[0],p[1],p[2]],[0,0,1]);}};
 const times={};for(const k in shots){shots[k]();const t=performance.now();for(let i=0;i<30;i++)v.updateAndRender();v.gl.finish();times[k]=Math.round(performance.now()-t);await post('/shot?n='+k,c.toDataURL('image/png').split(',')[1]);}
 await post('/done',JSON.stringify({gpu,loadedMs:Math.round(loaded),frames30ms:times,size:[m.columns,m.rows],doodads:m.doodads.length,units:m.units.length,focus:[...p],log:log.slice(0,25),logCount:log.length}));
}catch(e){await post('/done',JSON.stringify({fatal:e.stack,log}));}})();
</script>`;
let finish; const done = new Promise(r => finish = r);
const srv = http.createServer((q, s) => {
  const u = new URL(q.url, 'http://x'); const body = () => new Promise(r => { const b = []; q.on('data', d => b.push(d)); q.on('end', () => r(Buffer.concat(b).toString())); });
  if (u.pathname === '/') return s.writeHead(200, { 'content-type': 'text/html' }).end(page);
  if (u.pathname === '/lib.js') return s.end(fs.readFileSync(lib));
  if (u.pathname === '/map') return s.end(fs.readFileSync(mapFile));
  if (u.pathname === '/asset') { const n = u.searchParams.get('p'); const b = find(n, u.searchParams.get('t')); if (b) { served++; return s.end(b); } if (!missing.has(n)) missing.set(n, 'no'); return s.writeHead(404).end(); }
  if (u.pathname === '/shot') return body().then(b => { fs.writeFileSync(path.join(out, `${prefix}-${u.searchParams.get('n')}.png`), Buffer.from(b, 'base64')); s.end(); });
  if (u.pathname === '/done') return body().then(b => { s.end(); finish(JSON.parse(b)); });
  s.writeHead(404).end();
});
await new Promise(r => srv.listen(0, '127.0.0.1', r));
const edge = process.env.W3KIT_EDGE ?? 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe';
const child = spawn(edge, ['--headless=new', `--user-data-dir=${path.join(tmp, 'profile')}`, '--no-first-run', '--disable-extensions', ...(mode === 'soft' ? ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] : []), `http://127.0.0.1:${srv.address().port}/`], { stdio: 'ignore' });
const r = await Promise.race([done, new Promise(k => setTimeout(() => k({ fatal: 'timeout 60s' }), 60000))]);
child.kill(); srv.close(); srv.closeAllConnections();
console.log(prefix, mode, JSON.stringify({ ...r, served, missing: missing.size, missingSample: [...missing].slice(0, 12) }, null, 1));
setTimeout(() => { try { for (const a of Object.values(nested).flat()) a.close(); fs.rmSync(tmp, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 }); } catch {} process.exit(r.fatal ? 1 : 0); }, 800);
