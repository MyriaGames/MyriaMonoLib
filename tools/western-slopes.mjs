// The western mountains as one landscape, after eastern-valley.mjs:
//  - Every overworld corner gets a height (a third number in "vertices"), except the valley's
//    (Borogirotsu), whose ground the client shapes itself. Novmito's bend (rooms 4, 5) climbs steeply
//    west through rooms 6 and 7 to Hydea, high up in a saddle between the mountains; the mountain
//    pass (36-49) runs south from Hydea along the mountainside, about half way up; Xarra lies lower,
//    beyond the ridge. The caves and the crypt sink into the mountain below the Hydea mines.
//  - Between the valley and the pass, new ground: Selvra (Lib room 99, off the bend's west side),
//    Kharvel (Lib room 101, a ledge off the pass at room 40, reached from the pass only) and the
//    slopes (no Lib rooms yet): reachable from the valley, the climb (room 6) and the Whispering
//    Woods, kept 12 m back from the pass, Hydea and room 7, so a cliff stands between them.
//  - "landscape": the heights the mountains reach between the faces.
//
//   node Myria.World/tools/western-slopes.mjs            (rewrites Myria.Mono.Lib/Data/world.json)
//   node Myria.World/tools/western-slopes.mjs in.json out.json
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const file = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'Myria.Mono.Lib', 'Data', 'world.json');
const input = process.argv[2] ?? file;
const text = fs.readFileSync(input, 'utf8');
const nl = text.includes('\r\n') ? '\r\n' : '\n';
const world = JSON.parse(text);
if (world.landscape) throw new Error('already has a landscape');

// ── Geometry ────────────────────────────────────────────────────────────────
const V = (x, z) => ({ x, z });
const sub = (a, b) => V(a.x - b.x, a.z - b.z);
const cross = (a, b) => a.x * b.z - a.z * b.x;
const area = p => p.reduce((s, a, i) => s + cross(a, p[(i + 1) % p.length]), 0) / 2;
const ccw = p => (area(p) < 0 ? p.slice().reverse() : p);
const isConvex = p => p.every((a, i) => cross(sub(p[(i + 1) % p.length], a), sub(p[(i + 2) % p.length], p[(i + 1) % p.length])) >= -1e-6);
function inTri(p, a, b, c) { return cross(sub(b, a), sub(p, a)) > 1e-9 && cross(sub(c, b), sub(p, b)) > 1e-9 && cross(sub(a, c), sub(p, c)) > 1e-9; }
function earClip(poly) {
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
        const ra = [], rb = [];
        for (let q = 0; q < a.length; q++) ra.push(a[(k + 1 + q) % a.length]);
        for (let q = 0; q < b.length; q++) rb.push(b[(m + 1 + q) % b.length]);
        const joined = [...ra, ...rb.slice(1, -1)];
        if (!isConvex(joined.map(x => poly[x]))) continue;
        parts.splice(j, 1); parts[i] = joined; merged = true; break outer;
      }
    }
  }
  return parts;
}

// ── Vertices ────────────────────────────────────────────────────────────────
const verts = world.vertices.map(v => [v[0], v[1]]);
const keyOf = (x, z) => `${Math.round(x * 100) / 100},${Math.round(z * 100) / 100}`;
const vertexIndex = new Map();
verts.forEach((v, i) => { const k = keyOf(v[0], v[1]); if (!vertexIndex.has(k)) vertexIndex.set(k, i); });
const r2 = x => Math.round(x * 100) / 100;
function vid(p) {
  if (typeof p === 'number') return p;
  const k = keyOf(p.x, p.z);
  if (!vertexIndex.has(k)) { vertexIndex.set(k, verts.length); verts.push([r2(p.x), r2(p.z)]); }
  return vertexIndex.get(k);
}
const P = i => V(verts[i][0], verts[i][1]);
const onEdge = (a, b, x) => { const A = P(a), B = P(b); const t = (x - A.x) / (B.x - A.x); return V(x, A.z + (B.z - A.z) * t); };

// ── The new ground (see the header) ─────────────────────────────────────────
// Corners on the existing outline: room 4's west edge 7-9, room 6's south edge 9-13, room 3's west
// edge 620-7, room 2's south edge 618-608, the village 608-0, room 22's 0-44, the Whispering Woods'
// north edges 44-57-56-63-62-65 and the pass, Hydea and room 7 round the west and north.
const s2 = onEdge(9, 13, -110);                       // on room 6's south edge
const a1 = V(-130, 315);
const c1 = onEdge(65, 62, -388);                      // on the Whispering Woods' (room 34) north edge
// The cliff line: 12 m in from the pass (65-77-75-73-71-69), Hydea (23-16-15) and room 7 (15-13).
const n13 = V(-154.75, 436.45), p34 = V(-299.7, 395.55), p23 = V(-393.8, 419.8), p12 = V(-434.1, 318.9);
const q197 = V(-388.9, 197.1), q44 = V(-401, 44.5), q50 = V(-381, -50);
// Kharvel's ledge on the pass at room 40 (77-75), with the cliff round it.
const k3 = V(-316, -188), k4 = V(-316, -280);
const k176a = V(-381, -176), k176b = V(-304, -176), k292a = V(-304, -292), k292b = V(-388, -292);

const regions = [
  { name: 'Selvra', roomId: 99, terrain: 'city', poly: [9, 7, a1, s2] },
  { name: 'Kharvel', roomId: 101, terrain: 'city', poly: [77, 75, k3, k4] },
  { name: 'Upper Slopes', roomId: null, terrain: 'forest', poly: [s2, 13, n13, p34, p23, p12, q197, 620, 7, a1] },
  { name: 'Western Slopes', roomId: null, terrain: 'grass', poly: [q197, q44, q50, 618, 620] },
  { name: 'Lower Slopes', roomId: null, terrain: 'forest',
    poly: [q50, k176a, k176b, k292a, k292b, c1, 62, 63, 56, 57, 44, 0, 608, 618] },
];
const newFaces = [];
for (const r of regions) {
  const ids = r.poly.map(vid);
  const poly = ccw(ids.map(P));
  const order = area(ids.map(P)) < 0 ? ids.slice().reverse() : ids;
  for (const part of convexParts(poly)) {
    const vs = part.map(i => order[i]);
    if (Math.abs(area(vs.map(P))) < 1) throw new Error(`degenerate face in ${r.name}`);
    newFaces.push({ v: vs, roomId: r.roomId, roomName: r.name, terrain: r.terrain });
  }
}

// ── A corner lying on another face's edge goes into that edge too (so the two faces meet) ─────
const faces = world.faces.map(f => ({ ...f, v: f.v.slice() })).concat(newFaces);
const isInterior = f => f.terrain === 'interior';
const used = [...new Set(faces.filter(f => !isInterior(f)).flatMap(f => f.v))];
let inserted = 0;
for (const f of faces) {
  if (isInterior(f)) continue;
  const out = [];
  for (let k = 0; k < f.v.length; k++) {
    const a = f.v[k], b = f.v[(k + 1) % f.v.length], A = P(a), B = P(b);
    out.push(a);
    const ab = sub(B, A), l2 = ab.x * ab.x + ab.z * ab.z;
    const mids = [];
    for (const c of used) {
      if (c === a || c === b) continue;
      const C = P(c), t = ((C.x - A.x) * ab.x + (C.z - A.z) * ab.z) / l2;
      if (t <= 1e-4 || t >= 1 - 1e-4) continue;
      const dist = Math.abs(cross(ab, sub(C, A))) / Math.sqrt(l2);
      if (dist < 0.02) mids.push([t, c]);
    }
    mids.sort((x, y) => x[0] - y[0]).forEach(([, c]) => { out.push(c); inserted++; });
  }
  f.v = out;
}
const faceConvex = vs => {
  const p = ccw(vs.map(P)), L = q => Math.hypot(q.x, q.z);
  return p.every((a, i) => {
    const u = sub(p[(i + 1) % p.length], a), w = sub(p[(i + 2) % p.length], p[(i + 1) % p.length]);
    return cross(u, w) / (L(u) * L(w)) >= -2e-3;   // corners rounded to 0.01 on a straight edge
  }) && Math.abs(area(p)) > 0.5;
};
faces.forEach((f, i) => { if (!isInterior(f) && !faceConvex(f.v)) throw new Error(`face ${i} (${f.roomName.trim()}) not convex`); });

// ── Heights ─────────────────────────────────────────────────────────────────
const valley = world.valleys[0];
const inValley = f => (f.roomId != null && valley.rooms.includes(f.roomId)) || (f.roomId == null && valley.areas.includes(f.roomName.trim()));
const valleyVertex = new Set(faces.filter(inValley).flatMap(f => f.v));
const roomsAt = new Map();
faces.forEach(f => { if (!isInterior(f)) for (const v of f.v) { if (!roomsAt.has(v)) roomsAt.set(v, new Set()); roomsAt.get(v).add(f.roomId ?? f.roomName.trim()); } });
const lerp = (a, b, t) => a + (b - a) * Math.min(1, Math.max(0, t));
const passH = (x, z) => 48 + 0.0145 * (z + 900) + Math.max(-2, Math.min(2, -(x + 470) * 0.02));
const slopeH = (x, z) => Math.max(0, 0.115 * (-x - 40)) + 0.01 * z;
// Explicit corners: the climb, a few slope corners by the climb and the cliff, Kharvel.
const fixed = new Map([
  [8, 16], [9, 16], [10, 20], [11, 22],          // room 5, the bend
  [13, 28], [12, 32],                            // room 6, the climb
  [15, 50], [14, 52],                            // room 7, steeper still
  [16, 63], [17, 64],                            // Hydea east, rising into the saddle
  [vid(s2), lerp(16, 28, (s2.x + 36) / (-158 + 36))], [vid(a1), 13.5], [vid(n13), 27], [vid(p34), 38],
  [vid(c1), lerp(passH(-400, -408), slopeH(-299, -424), 12 / 101)],
  [vid(k3), 56], [vid(k4), 55],
]);
function height(v) {
  if (fixed.has(v)) return fixed.get(v);
  const [x, z] = verts[v];
  const rooms = roomsAt.get(v) ?? new Set();
  const has = (lo, hi) => [...rooms].some(r => typeof r === 'number' && r >= lo && r <= hi);
  if (has(8, 12)) return rooms.has(12) ? 66 : 64;                    // Hydea, in its saddle
  if (has(13, 13)) return lerp(66, 72, (z - 648) / 144);            // the mines, climbing north
  if (has(14, 14)) return lerp(72, 50, (z - 790) / 130);            // the cave mouth, down into the mountain
  if (has(15, 21)) return 46 + ((x * 7 + z * 13) % 5 + 5) % 5 * 0.4;
  if (has(64, 72)) return 40;                                       // the crypt, deeper still
  if (has(49, 49) && !has(45, 45)) return 26;                       // the pass going down to Xarra
  if (has(36, 48)) return passH(x, z);
  if (has(101, 101)) return 56;
  if (has(50, 63)) return 24;                                       // Xarra, lower, beyond the ridge
  return slopeH(x, z);                                              // the slopes, the woods, the climb's other corners
}
const heights = verts.map((_, v) => (valleyVertex.has(v) || !roomsAt.has(v) ? null : Math.round(height(v) * 10) / 10));

// The mountains between the faces: peaks (x, z, height) the ground rises toward away from them.
const peaks = [
  // The main Xārhār ridge, west of the pass; a saddle where the pass goes down to Xarra.
  [-700, 650, 135], [-690, 420, 130], [-680, 200, 122], [-665, -100, 116], [-650, -400, 112], [-650, -640, 104], [-610, -850, 72],
  // Round Hydea's saddle: north, over the mines and the caves, and south-east, over the cliff.
  [-470, 760, 125], [-300, 650, 110], [-250, 900, 115], [-60, 900, 105],
  // North of the valley, closing it; the Hōfubōi east of it, lower and rounder.
  [60, 480, 80], [170, 300, 66], [190, 0, 58], [190, -350, 55], [170, -700, 50], [120, -1000, 48],
  // South of the lake and the pass's east end; between the woods and the pass.
  [-60, -1130, 62], [-250, -1050, 75], [-350, -700, 72],
  // Round Xarra, a basin beyond the ridge.
  [-950, -300, 85], [-1250, -380, 80], [-1500, -800, 70], [-1300, -1180, 65], [-900, -1150, 70],
];

// ── Rewrite world.json as text, keeping its layout ──────────────────────────
const lines = text.split(nl);
const vStart = lines.findIndex(l => l.trim() === '"vertices": [') + 1;
const vEnd = lines.findIndex((l, i) => i > vStart && l.trim() === '],');
const fmt = x => String(x).padStart(6);
const vLines = verts.map((v, i) => `    [${fmt(v[0])}, ${fmt(v[1])}${heights[i] === null ? '' : `, ${fmt(heights[i])}`}]${i < verts.length - 1 ? ',' : ''}`);
lines.splice(vStart, vEnd - vStart, ...vLines);

const faceLine = f => {
  const vs = f.v.join(', ').padEnd(22);
  const room = f.roomId === null ? 'null' : String(f.roomId).padStart(3);
  return `    { "v": [${vs}], "roomId": ${room}, "roomName": "${f.roomName.trim().padEnd(30)}", "terrain": "${f.terrain}" }`;
};
const faceLineIdx = [];
lines.forEach((l, i) => { if (l.startsWith('    { "v": [')) faceLineIdx.push(i); });
if (faceLineIdx.length !== world.faces.length) throw new Error('face lines do not match the faces');
// Existing faces keep their order (some got corners put in); the new ones go before the guild
// interiors, which must stay the last faces.
world.faces.forEach((_, i) => { if (!isInterior(faces[i])) lines[faceLineIdx[i]] = faceLine(faces[i]) + ','; });
const firstInterior = world.faces.findIndex(isInterior);
lines.splice(faceLineIdx[firstInterior], 0, ...newFaces.map(f => faceLine(f) + ','));

const valleysAt = lines.findIndex(l => l.trim() === '"valleys": [');
const valleysEnd = lines.findIndex((l, i) => i > valleysAt && l === '  ]');
lines[valleysEnd] = '  ],';
lines.splice(valleysEnd + 1, 0,
  '  "landscape": {',
  `    "peaks": [${peaks.map(p => `[${p.join(', ')}]`).join(', ')}]`,
  '  }');

const out = lines.join(nl);
const check = JSON.parse(out);
if (check.faces.length !== world.faces.length + newFaces.length) throw new Error('face count');
const outFile = process.argv[3] ?? file;
fs.writeFileSync(outFile, out);
console.log(`wrote ${outFile}: +${verts.length - world.vertices.length} vertices, +${newFaces.length} faces`,
  `(${newFaces.map(f => f.roomName).join(', ')}), ${inserted} corners put into edges, ${heights.filter(h => h !== null).length} heights`);
