// Xarra on terraces, after western-slopes.mjs:
//  - The east gate (room 62) stands as high as the upper mountain pass (room 49 no longer goes down
//    toward the city); from there the city falls steeply west in terraces, each face level ("level"),
//    down to the west gate. The narrow east is cut into more terraces: rooms 62 and 61 in two each.
//  - Every edge between two terraces of different height gets a retaining wall (world.json "walls",
//    kind "terrace", open) with stairs (an open gate) in its middle; the client draws the walls, the
//    stairs on the lower terrace and an arch at their top.
//  - The city walls: in the east across the pass at the east gate, with an open gate; in the west, a
//    large wall with a closed gate.
//
//   node Myria.World/tools/xarra-terraces.mjs            (rewrites Myria.Mono.Lib/Data/world.json)
//   node Myria.World/tools/xarra-terraces.mjs in.json out.json
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const file = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'Myria.Mono.Lib', 'Data', 'world.json');
const input = process.argv[2] ?? file;
const text = fs.readFileSync(input, 'utf8');
const nl = text.includes('\r\n') ? '\r\n' : '\n';
const world = JSON.parse(text);
if (!world.landscape) throw new Error('run western-slopes.mjs first');
if (world.faces.some(f => f.level !== undefined)) throw new Error('already has terraces');

const V = (x, z) => ({ x, z });
const sub = (a, b) => V(a.x - b.x, a.z - b.z);
const cross = (a, b) => a.x * b.z - a.z * b.x;
const r2 = x => Math.round(x * 100) / 100;
const verts = world.vertices.map(v => v.slice());
const P = i => V(verts[i][0], verts[i][1]);
function newVertex(p, h) { verts.push(h === undefined ? [r2(p.x), r2(p.z)] : [r2(p.x), r2(p.z), h]); return verts.length - 1; }
const onEdge = (a, b, x) => { const A = P(a), B = P(b); const t = (x - A.x) / (B.x - A.x); return V(x, A.z + (B.z - A.z) * t); };

const faces = world.faces.map(f => ({ ...f, v: f.v.slice() }));
const faceOf = room => faces.findIndex(f => f.roomId === room);

// ── Cut rooms 62 and 61 in two (east and west), across their long axis ───────
// 62: 91(-765,-887) 85(-637,-890) 86(-664,-779) 92(-791,-802); 61: 93(-890,-920) 91(-765,-887) 92(-791,-802) 94(-876,-791).
function cut(room, a1, b1, a2, b2, x1, x2) {
  // a1-b1 and a2-b2 are the two edges crossed (each in the face's order), at x1 and x2.
  const fi = faceOf(room), f = faces[fi];
  const m1 = newVertex(onEdge(a1, b1, x1)), m2 = newVertex(onEdge(a2, b2, x2));
  const v = f.v, i1 = v.indexOf(a1), i2 = v.indexOf(a2);
  if (v[(i1 + 1) % v.length] !== b1 || v[(i2 + 1) % v.length] !== b2) throw new Error(`cut ${room}: edges not in order`);
  const partA = [], partB = [];
  for (let k = (i1 + 1) % v.length; ; k = (k + 1) % v.length) { partA.push(v[k]); if (k === i2) break; }
  for (let k = (i2 + 1) % v.length; ; k = (k + 1) % v.length) { partB.push(v[k]); if (k === i1) break; }
  const A = [m1, ...partA, m2], B = [m2, ...partB, m1];
  faces[fi] = { ...f, v: A };
  faces.push({ ...f, v: B, isNew: true });
  return [fi, faces.length - 1];
}
// 62: across from edge 91-85 (south) to edge 86-92 (north), at x = -715.
cut(62, 91, 85, 86, 92, -715, -715);
// 61: across from edge 93-91 (south) to edge 92-94 (north), at x = -830.
cut(61, 93, 91, 92, 94, -830, -830);

// The palace's north edge (93-91) now has 61's cut corner on it; put it in (so they meet).
function putIntoEdges() {
  const used = [...new Set(faces.filter(f => f.terrain !== 'interior').flatMap(f => f.v))];
  for (const f of faces) {
    if (f.terrain === 'interior') continue;
    const out = [];
    for (let k = 0; k < f.v.length; k++) {
      const a = f.v[k], b = f.v[(k + 1) % f.v.length], A = P(a), B = P(b), ab = sub(B, A), l2 = ab.x * ab.x + ab.z * ab.z;
      out.push(a);
      const mids = [];
      for (const c of used) {
        if (c === a || c === b) continue;
        const C = P(c), t = ((C.x - A.x) * ab.x + (C.z - A.z) * ab.z) / l2;
        if (t <= 1e-4 || t >= 1 - 1e-4) continue;
        if (Math.abs(cross(ab, sub(C, A))) / Math.sqrt(l2) < 0.02) mids.push([t, c]);
      }
      mids.sort((x, y) => x[0] - y[0]).forEach(([, c]) => out.push(c));
    }
    f.v = out;
  }
}
putIntoEdges();

// ── Terrace heights ─────────────────────────────────────────────────────────
const centreX = f => f.v.reduce((s, i) => s + verts[i][0], 0) / f.v.length;
const level = new Map([
  [50, 10], [51, 13], [52, 8], [53, 3], [54, 5], [55, 17], [56, 15], [57, 23], [58, 21], [59, 0], [60, 12], [63, 38],
]);
faces.forEach((f, i) => {
  if (f.roomId === 62) f.level = centreX(f) > -715 ? 48 : 41;          // the gate, then down
  else if (f.roomId === 61) f.level = centreX(f) > -830 ? 34 : 27;
  else if (level.has(f.roomId)) f.level = level.get(f.roomId);
});
// The pass meets the gate at the gate's height.
for (const v of [85, 86]) verts[v][2] = 48;
// Xarra's corners: the height of the highest terrace round them (only used where a terrace meets
// other ground; a terrace's own ground is its level).
const highest = new Map();
for (const f of faces) if (f.level !== undefined) for (const v of f.v) highest.set(v, Math.max(highest.get(v) ?? -1e9, f.level));
for (const [v, h] of highest) if (v !== 85 && v !== 86) verts[v][2] = h;

// ── Retaining walls with stairs between terraces ────────────────────────────
const walls = [];
const edgeFaces = new Map();
faces.forEach((f, i) => { if (f.level === undefined) return; for (let k = 0; k < f.v.length; k++) { const a = f.v[k], b = f.v[(k + 1) % f.v.length]; const key = `${Math.min(a, b)}-${Math.max(a, b)}`; if (!edgeFaces.has(key)) edgeFaces.set(key, []); edgeFaces.get(key).push(i); } });
for (const [key, list] of edgeFaces) {
  if (list.length !== 2) continue;
  const [fa, fb] = list.map(i => faces[i]);
  if (Math.abs(fa.level - fb.level) < 0.5) continue;
  const [a, b] = key.split('-').map(Number), A = P(a), B = P(b), len = Math.hypot(B.x - A.x, B.z - A.z);
  const width = Math.min(8, len - 4);
  walls.push({ name: 'Xarra Terrace', kind: 'terrace', open: true, ring: [[A.x, A.z], [B.x, B.z]], thickness: 0.8, towerSize: 0.8,
               gates: width >= 3 ? [{ name: 'Stairs', edge: 0, at: 0.5, width: r2(width) }] : [] });
}
// The city walls.
walls.push({ name: 'Xarra East Wall', open: true, ring: [[-627, -945], [-637, -890], [-664, -779], [-674, -728]], thickness: 1.8, towerSize: 4.6,
             gates: [{ name: 'East Gate', edge: 1, at: 0.5, width: 9 }] });
walls.push({ name: 'Xarra West Wall', open: true, ring: [[-1380, -968], [-1380, -712]], thickness: 3.2, towerSize: 7.5,
             gates: [{ name: 'West Gate', edge: 0, at: 0.5, width: 10, closed: true }] });

// ── Rewrite world.json as text ──────────────────────────────────────────────
const lines = text.split(nl);
const vStart = lines.findIndex(l => l.trim() === '"vertices": [') + 1;
const vEnd = lines.findIndex((l, i) => i > vStart && l.trim() === '],');
const fmt = x => String(x).padStart(6);
lines.splice(vStart, vEnd - vStart, ...verts.map((v, i) => `    [${fmt(v[0])}, ${fmt(v[1])}${v.length > 2 ? `, ${fmt(Math.round(v[2] * 10) / 10)}` : ''}]${i < verts.length - 1 ? ',' : ''}`));
const faceLine = f => {
  const vs = f.v.join(', ').padEnd(22);
  const room = f.roomId === null ? 'null' : String(f.roomId).padStart(3);
  return `    { "v": [${vs}], "roomId": ${room}, "roomName": "${f.roomName.trim().padEnd(30)}", "terrain": "${f.terrain}"${f.level !== undefined ? `, "level": ${f.level}` : ''} }`;
};
const faceLineIdx = [];
lines.forEach((l, i) => { if (l.startsWith('    { "v": [')) faceLineIdx.push(i); });
if (faceLineIdx.length !== world.faces.length) throw new Error('face lines do not match the faces');
world.faces.forEach((_, i) => { if (faces[i].terrain !== 'interior') lines[faceLineIdx[i]] = faceLine(faces[i]) + ','; });
const added = faces.filter(f => f.isNew);
const firstInterior = world.faces.findIndex(f => f.terrain === 'interior');
lines.splice(faceLineIdx[firstInterior], 0, ...added.map(f => faceLine(f) + ','));
const wallsAt = lines.findIndex(l => l.trim() === '"walls": [],');
if (wallsAt < 0) throw new Error('expected an empty "walls"');
const pt = p => `[${r2(p[0])}, ${r2(p[1])}]`;
lines.splice(wallsAt, 1, '  "walls": [', ...walls.map((w, i) => {
  const gates = w.gates.map(g => `{ "name": "${g.name}", "edge": ${g.edge}, "at": ${g.at}, "width": ${g.width}${g.closed ? ', "closed": true' : ''} }`).join(', ');
  return `    { "name": "${w.name}"${w.kind ? `, "kind": "${w.kind}"` : ''}, "open": true, "ring": [${w.ring.map(pt).join(', ')}], "thickness": ${w.thickness}, "towerSize": ${w.towerSize}, "gates": [${gates}] }${i < walls.length - 1 ? ',' : ''}`;
}), '  ],');

const out = lines.join(nl);
const check = JSON.parse(out);
if (check.faces.length !== world.faces.length + added.length) throw new Error('face count');
const outFile = process.argv[3] ?? file;
fs.writeFileSync(outFile, out);
console.log(`wrote ${outFile}: +${verts.length - world.vertices.length} vertices, +${added.length} faces, ${walls.length} walls (${walls.filter(w => w.kind).length} terrace walls)`);
