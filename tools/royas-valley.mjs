// Rebuilds Royas' navmesh faces as a mountain-valley village (run once, from the old layout):
// a brook crosses the town west to east (no faces over the water, so it can only be crossed at
// the bridge), a dirt path runs from the south gate over the bridge and a plaza (face 0, room 1,
// where the shrine stands) to the north gate, and grass ground fills the rest. Adds the brook to
// world.json "streams" for the client (water, bridge, valley terrain).
//
//   node Myria.World/tools/royas-valley.mjs            (rewrites Myria.Mono.Lib/Data/world.json)
//
// The old layout is four triangles around vertex 130 (faces 0, 71, 72, 73); the script refuses to
// run on anything else. To retune, run it on the previous world.json from git.
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const file = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'Myria.Mono.Lib', 'Data', 'world.json');
const text = fs.readFileSync(file, 'utf8');
const nl = text.includes('\r\n') ? '\r\n' : '\n';
const world = JSON.parse(text);

const old = [0, 71, 72, 73].map(i => world.faces[i].v.join(','));
if (old.join('|') !== '2,3,130|0,1,130|1,2,130|3,0,130') throw new Error('Royas is not the old four-triangle layout; run on the previous world.json');

// ── Geometry helpers ────────────────────────────────────────────────────────
const V = (x, z) => ({ x, z });
const add = (a, b) => V(a.x + b.x, a.z + b.z), sub = (a, b) => V(a.x - b.x, a.z - b.z);
const mul = (a, s) => V(a.x * s, a.z * s), len = a => Math.hypot(a.x, a.z);
const norm = a => mul(a, 1 / len(a)), left = d => V(-d.z, d.x);
const cross = (a, b) => a.x * b.z - a.z * b.x;
const mid = (a, b) => mul(add(a, b), 0.5);
// Intersection of line p + t*d with line q + s*e.
function meet(p, d, q, e) { const t = cross(sub(q, p), e) / cross(d, e); return add(p, mul(d, t)); }

const [A, B, C, D] = [0, 1, 2, 3].map(i => V(...world.vertices[i]));   // the wall ring: SW, SE, NE, NW
const gateS = mid(A, B), gateN = mid(C, D);
const n = norm(sub(gateN, gateS));      // the path's direction, south to north
const e = V(n.z, -n.x);                 // across the path, west to east
const at = (o, u, v) => add(o, add(mul(e, u), mul(n, v)));   // local (across, along) around o

const PathHalf = 2.5, BrookHalf = 3, BridgeHalf = PathHalf;
const P2 = add(gateS, mul(n, (-19 - gateS.z) / n.z));        // where the path crosses the brook
const Pc = add(P2, mul(n, 17));                              // the plaza (shrine) north of the bridge

// The brook's centre line: enters on the west wall (D-A), leaves on the east wall (B-C), straight
// and square to the path at the bridge.
const W = meet(V(-80, -12), V(1, 0), D, sub(A, D));
const E = meet(V(60, -19), V(1, 0), B, sub(C, B));
const line = [W, V(-40, -9), at(P2, -BridgeHalf, 0), at(P2, BridgeHalf, 0), V(18, -25), E];

// Banks: the centre line moved BrookHalf to each side (mitred), the ends cut by the wall edges.
function bank(side) {
  const pts = [];
  for (let i = 0; i < line.length; i++) {
    const dPrev = i > 0 ? norm(sub(line[i], line[i - 1])) : null;
    const dNext = i < line.length - 1 ? norm(sub(line[i + 1], line[i])) : null;
    if (!dPrev) { const o = add(line[i], mul(left(dNext), side * BrookHalf)); pts.push(meet(o, dNext, D, sub(A, D))); continue; }
    if (!dNext) { const o = add(line[i], mul(left(dPrev), side * BrookHalf)); pts.push(meet(o, dPrev, B, sub(C, B))); continue; }
    const o1 = add(line[i], mul(left(dPrev), side * BrookHalf)), o2 = add(line[i], mul(left(dNext), side * BrookHalf));
    // The bridge's ends stay square to the path (they are the bridge face's corners).
    if (i === 2) { pts.push(o2); continue; }
    if (i === 3) { pts.push(o1); continue; }
    pts.push(Math.abs(cross(dPrev, dNext)) < 1e-6 ? o1 : meet(o1, dPrev, o2, dNext));
  }
  return pts;
}
const north = bank(+1), south = bank(-1);   // west to east: [wall, P1, bridge W, bridge E, P3, wall]

// The plaza, in (across, along) around Pc: its south and north sides are the path's width.
const plazaLocal = [[-PathHalf, -8], [PathHalf, -8], [7, -5.5], [9, 0], [7, 5.5], [PathHalf, 8], [-PathHalf, 8], [-7, 5.5], [-9, 0], [-7, -5.5]];
const plaza = plazaLocal.map(([u, v]) => at(Pc, u, v));
const [Q1a, Q1b] = [plaza[0], plaza[1]], [Q2b, Q2a] = [plaza[5], plaza[6]];
const onEdge = (p, a, b) => meet(p, n, a, sub(b, a));
const Gna = onEdge(Q2a, D, C), Gnb = onEdge(Q2b, D, C);       // the path at the north gate
const Gsa = onEdge(south[2], A, B), Gsb = onEdge(south[3], A, B);   // and at the south gate

// ── Regions (polygons), each cut into convex faces ──────────────────────────
const plazaWest = [plaza[9], plaza[8], plaza[7]], plazaEast = [plaza[2], plaza[3], plaza[4]];
const regions = [
  { name: 'plaza', terrain: 'city', poly: plaza, room: 1 },
  { name: 'bridge', terrain: 'bridge', poly: [south[2], south[3], north[3], north[2]] },
  { name: 'path to plaza', terrain: 'dirt', poly: [north[2], north[3], Q1b, Q1a] },
  { name: 'path north', terrain: 'dirt', poly: [Q2a, Q2b, Gnb, Gna] },
  { name: 'path south', terrain: 'dirt', poly: [Gsa, Gsb, south[3], south[2]] },
  { name: 'north-west', terrain: 'grass', poly: [D, Gna, Q2a, ...plazaWest.slice().reverse(), Q1a, north[2], north[1], north[0]] },
  { name: 'north-east', terrain: 'grass', poly: [Gnb, C, north[5], north[4], north[3], Q1b, ...plazaEast, Q2b] },
  { name: 'south-west', terrain: 'grass', poly: [A, south[0], south[1], south[2], Gsa] },
  { name: 'south-east', terrain: 'grass', poly: [Gsb, south[3], south[4], south[5], B] },
];

const area = p => p.reduce((s, a, i) => s + cross(a, p[(i + 1) % p.length]), 0) / 2;
const ccw = p => (area(p) < 0 ? p.slice().reverse() : p);
const isConvex = p => p.every((a, i) => cross(sub(p[(i + 1) % p.length], a), sub(p[(i + 2) % p.length], p[(i + 1) % p.length])) >= -1e-6);

function inTri(p, a, b, c) { return cross(sub(b, a), sub(p, a)) > 1e-9 && cross(sub(c, b), sub(p, b)) > 1e-9 && cross(sub(a, c), sub(p, c)) > 1e-9; }
function earClip(poly) {   // poly: ccw list of points -> triangles as index triples
  const idx = poly.map((_, i) => i), tris = [];
  while (idx.length > 3) {
    let cut = false;
    for (let k = 0; k < idx.length; k++) {
      const i0 = idx[(k + idx.length - 1) % idx.length], i1 = idx[k], i2 = idx[(k + 1) % idx.length];
      const [a, b, c] = [poly[i0], poly[i1], poly[i2]];
      if (cross(sub(b, a), sub(c, b)) <= 1e-9) continue;
      if (idx.some(j => j !== i0 && j !== i1 && j !== i2 && inTri(poly[j], a, b, c))) continue;
      tris.push([i0, i1, i2]); idx.splice(k, 1); cut = true; break;
    }
    if (!cut) throw new Error('ear clipping failed');
  }
  tris.push(idx);
  return tris;
}
// Hertel-Mehlhorn: merge triangles across shared diagonals while the result stays convex.
function convexParts(poly) {
  if (isConvex(poly)) return [poly.map((_, i) => i)];
  let parts = earClip(poly);
  for (let merged = true; merged;) {
    merged = false;
    outer: for (let i = 0; i < parts.length; i++) for (let j = i + 1; j < parts.length; j++) {
      const a = parts[i], b = parts[j];
      for (let k = 0; k < a.length; k++) {
        const u = a[k], v = a[(k + 1) % a.length];
        const m = b.findIndex((x, q) => x === v && b[(q + 1) % b.length] === u);
        if (m < 0) continue;
        // a: ... u v ...; b: ... v u ...  -> walk a from v round to u, then b from u round to v.
        const ra = [], rb = [];
        for (let q = 0; q < a.length; q++) ra.push(a[(k + 1 + q) % a.length]);   // v ... u
        for (let q = 0; q < b.length; q++) rb.push(b[(m + 1 + q) % b.length]);   // u ... v
        const joined = [...ra, ...rb.slice(1, -1)];
        if (!isConvex(joined.map(x => poly[x]))) continue;
        parts.splice(j, 1); parts[i] = joined; merged = true; break outer;
      }
    }
  }
  return parts;
}

// ── Vertices and faces ──────────────────────────────────────────────────────
const vertexIndex = new Map();
[0, 1, 2, 3].forEach(i => vertexIndex.set(`${world.vertices[i][0]},${world.vertices[i][1]}`, i));
const newVerts = [];
const r2 = x => Math.round(x * 100) / 100;
function vid(p) {
  const key = `${r2(p.x)},${r2(p.z)}`;
  if (!vertexIndex.has(key)) { vertexIndex.set(key, world.vertices.length + newVerts.length); newVerts.push([r2(p.x), r2(p.z)]); }
  return vertexIndex.get(key);
}

const faces = [];
for (const r of regions) {
  const poly = ccw(r.poly);
  for (const part of convexParts(poly)) {
    const pts = part.map(i => poly[i]);
    if (Math.abs(area(pts)) < 0.5) throw new Error(`degenerate face in ${r.name}`);
    faces.push({ v: pts.map(vid), roomId: r.room ?? null, terrain: r.terrain, region: r.name });
  }
}
const plazaFace = faces.findIndex(f => f.roomId === 1);
const order = [faces[plazaFace], ...faces.filter((_, i) => i !== plazaFace)];
console.log(`${order.length} faces:`, order.map(f => `${f.region}(${f.v.length})`).join(', '));

// ── Rewrite world.json as text, keeping its layout ──────────────────────────
const lines = text.split(nl);
const vEnd = lines.findIndex((l, i) => i > 1 && l.trim() === '],');           // end of "vertices"
lines[vEnd - 1] = lines[vEnd - 1].replace(/\]\s*$/, '],');
const fmt = x => String(x).padStart(6);
lines.splice(vEnd, 0, ...newVerts.map((v, i) => `    [${fmt(v[0])}, ${fmt(v[1])}]${i < newVerts.length - 1 ? ',' : ''}`));

const faceLine = f => {
  const vs = (f.v.join(', ')).padEnd(22);
  const room = f.roomId === null ? 'null' : String(f.roomId).padStart(3);
  return `    { "v": [${vs}], "roomId": ${room}, "roomName": "${'Royas'.padEnd(30)}", "terrain": "${f.terrain}" }`;
};
const faceLines = [];
lines.forEach((l, i) => { if (l.startsWith('    { "v": [')) faceLines.push(i); });

// Faces 0, 71, 72, 73 become four of the new ones; the rest go before the guild interiors, which
// must stay the last faces (GuildPlots counts its plots from the first interior face).
const reuse = [0, 71, 72, 73];
reuse.forEach((fi, k) => { lines[faceLines[fi]] = faceLine(order[k]) + ','; });
const firstInterior = world.faces.findIndex(f => f.terrain === 'interior');
if (firstInterior <= 73) throw new Error('expected the guild interiors after the overworld');
const extra = order.slice(reuse.length).map(f => faceLine(f) + ',');
lines.splice(faceLines[firstInterior], 0, ...extra);

// The neighbours keep their portals: the gate edges now run through the path's corners.
const setV = (fi, from, to) => {
  const l = lines[faceLines[fi]];
  lines[faceLines[fi]] = l.replace(`"v": [${from}`, `"v": [${to}`);
  if (lines[faceLines[fi]] === l) throw new Error(`face ${fi}: no ${from}`);
};
setV(1, '3, 2, 4, 5', `3, ${vid(Gna)}, ${vid(Gnb)}, 2, 4, 5`);
setV(21, '44, 45, 1, 0', `44, 45, 1, ${vid(Gsb)}, ${vid(Gsa)}, 0`);

// The brook, for the client: centre line, width and the bridge.
const wallsEnd = lines.lastIndexOf('  ]');
lines[wallsEnd] = '  ],';
const pt = p => `[${r2(p.x)}, ${r2(p.z)}]`;
lines.splice(wallsEnd + 1, 0,
  '  "streams": [',
  `    { "name": "Royas Brook", "width": ${BrookHalf * 2}, "points": [${line.map(pt).join(', ')}],`,
  `      "bridges": [ { "name": "Royas Bridge", "at": ${pt(P2)}, "along": ${pt(n)}, "width": ${BridgeHalf * 2} } ] }`,
  '  ]');

const out = lines.join(nl);
JSON.parse(out);   // still valid
const outFile = process.argv[2] ?? file;   // another path: a dry run
fs.writeFileSync(outFile, out);
console.log(`wrote ${outFile}:+${newVerts.length} vertices, ${order.length - reuse.length} faces added`);
