// Rebuilds the eastern valley (Borogirotsu, see Myria.Story "Eastern Valley.md" and "Hāiyōfu.md")
// in world.json, from the layout before Royas was a valley village (commit 15b7c52):
//
//  - Royas (Hāiyōfu): no wall. The stream (Shogobōmōfu) comes down from the eastern mountains just
//    north of the village and runs north to south through it; no faces over the water, so in the
//    village it is crossed only at the footbridge. The trail from Hydea (Tsawmāh) comes in from the
//    west, reaches the shrine yard (face 0, the waypoint) by the forge and carries on south along the
//    west bank (Shonimōfu). The bridge path leads east to the few houses on the east bank. Every
//    village face is room 1.
//  - Novmito Road and Path (rooms 2, 3): the trail comes down the western mountains north-west of
//    the village instead of straight from the north; north of the village the valley is closed.
//  - South of Gerlyas: the lake shore (Ninosubirofu), a new area; the lake itself is water.
//  - "streams", "lakes" and "valleys" for the client (valley terrain, water, the trails).
//
//   git show 15b7c52:Myria.Mono.Lib/Data/world.json > old.json
//   node Myria.World/tools/eastern-valley.mjs old.json      (writes Myria.Mono.Lib/Data/world.json)
//   node Myria.World/tools/eastern-valley.mjs old.json out.json   (a dry run)
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const file = path.join(path.dirname(fileURLToPath(import.meta.url)), '..', 'Myria.Mono.Lib', 'Data', 'world.json');
const input = process.argv[2] ?? file;
const text = fs.readFileSync(input, 'utf8');
const nl = text.includes('\r\n') ? '\r\n' : '\n';
const world = JSON.parse(text);

const old = [0, 71, 72, 73].map(i => world.faces[i].v.join(','));
if (old.join('|') !== '2,3,130|0,1,130|1,2,130|3,0,130') throw new Error('Royas is not the old four-triangle layout; run on world.json from commit 15b7c52');

// ── Geometry helpers ────────────────────────────────────────────────────────
const V = (x, z) => ({ x, z });
const add = (a, b) => V(a.x + b.x, a.z + b.z), sub = (a, b) => V(a.x - b.x, a.z - b.z);
const mul = (a, s) => V(a.x * s, a.z * s), len = a => Math.hypot(a.x, a.z);
const norm = a => mul(a, 1 / len(a)), left = d => V(-d.z, d.x);
const cross = (a, b) => a.x * b.z - a.z * b.x;
// Intersection of line p + t*d with line q + s*e.
function meet(p, d, q, e) { const t = cross(sub(q, p), e) / cross(d, e); return add(p, mul(d, t)); }
const W = i => V(...world.vertices[i]);

const [A, B, C, D] = [0, 1, 2, 3].map(W);   // Royas' old outline: SW, SE, NE, NW
const onAB = p => meet(p, V(0, 1), A, sub(B, A));   // straight down onto the south edge

// ── The stream ──────────────────────────────────────────────────────────────
const StreamHalf = 2.5, PathHalf = 2.25;
// From the spring on the eastern slope, into the village from the north, south through it (straight
// at the footbridge), down the valley on the east side of the path, into the lake.
const stream = [V(30, 64), V(20, 50), V(12.5, 20), V(12, 14), V(12, -10), V(10, -40), V(8, -95),
                V(14, -140), V(20, -200), V(28, -280), V(22, -350), V(12, -420), V(18, -500), V(10, -580), V(2, -650),
                V(8, -720), V(5, -790), V(0, -850)];
const villageStream = stream.slice(3, 9);   // (20,50) north of the village .. (8,-95) south of it

// Banks: the centre line moved StreamHalf to each side (mitred), ends cut by the north and south edges.
function bank(side) {
  const line = villageStream, pts = [];
  for (let i = 0; i < line.length; i++) {
    const dPrev = i > 0 ? norm(sub(line[i], line[i - 1])) : null;
    const dNext = i < line.length - 1 ? norm(sub(line[i + 1], line[i])) : null;
    if (!dPrev) { const o = add(line[i], mul(left(dNext), side * StreamHalf)); pts.push(meet(o, dNext, D, sub(C, D))); continue; }
    if (!dNext) { const o = add(line[i], mul(left(dPrev), side * StreamHalf)); pts.push(meet(o, dPrev, A, sub(B, A))); continue; }
    const o1 = add(line[i], mul(left(dPrev), side * StreamHalf)), o2 = add(line[i], mul(left(dNext), side * StreamHalf));
    pts.push(Math.abs(cross(dPrev, dNext)) < 1e-6 ? o1 : meet(o1, dPrev, o2, dNext));
  }
  return pts;   // north to south
}
// Going south, left is east.
const eastBank = bank(+1), westBank = bank(-1);
if (!(eastBank[2].x > westBank[2].x)) throw new Error('banks the wrong way round');

// ── The shrine yard, the paths and the bridge ───────────────────────────────
const Y = V(-10, 2);                          // the shrine yard (face 0: the waypoint stands at its centre)
const at = (u, v) => V(Y.x + u, Y.z + v);
const yard = [at(-2.25, -6.5), at(2.25, -6.5), at(5, -5), at(6.5, -2), at(6.5, 2), at(5, 5), at(2, 6.5), at(-2, 6.5),
              at(-5, 5), at(-6.5, 2.25), at(-6.5, -2.25), at(-5, -5)];
const [ySw, ySe] = [yard[0], yard[1]];        // south port (the trail south)
const [yEs, yEn] = [yard[3], yard[4]];        // east port (to the bridge)
const [yWn, yWs] = [yard[9], yard[10]];       // west port (the trail from Hydea)

// The footbridge: at the yard's level, square to the straight stream (x = 12).
const bridgeZ0 = yEs.z, bridgeZ1 = yEn.z;
const wbx = westBank[2].x, ebx = eastBank[2].x;
const bW0 = V(wbx, bridgeZ0), bW1 = V(wbx, bridgeZ1), bE0 = V(ebx, bridgeZ0), bE1 = V(ebx, bridgeZ1);
const stubEnd = 22;
const sE0 = V(stubEnd, bridgeZ0), sE1 = V(stubEnd, bridgeZ1);

// The trail from Hydea: in through the north-west part of the west edge (D-A), to the yard's west port.
const entryC = add(D, mul(sub(A, D), 0.25));
const bendC = V(-36, Y.z);
function ribbonSide(pts, side, startEdge) {   // offsets of a polyline, the first point cut by startEdge
  const out = [];
  for (let i = 0; i < pts.length; i++) {
    const dPrev = i > 0 ? norm(sub(pts[i], pts[i - 1])) : null;
    const dNext = i < pts.length - 1 ? norm(sub(pts[i + 1], pts[i])) : null;
    if (!dPrev) { const o = add(pts[i], mul(left(dNext), side * PathHalf)); out.push(meet(o, dNext, startEdge[0], sub(startEdge[1], startEdge[0]))); continue; }
    if (!dNext) { out.push(add(pts[i], mul(left(dPrev), side * PathHalf))); continue; }
    const o1 = add(pts[i], mul(left(dPrev), side * PathHalf)), o2 = add(pts[i], mul(left(dNext), side * PathHalf));
    out.push(meet(o1, dPrev, o2, dNext));
  }
  return out;
}
const westTrail = [entryC, bendC, V(yWn.x, Y.z)];
const wtN = ribbonSide(westTrail, +1, [D, A]);   // going east, left is north
const wtS = ribbonSide(westTrail, -1, [D, A]);
wtN[2] = yWn; wtS[2] = yWs;
const M = add(D, mul(sub(A, D), 0.5));            // room 2 meets the village from D down to here

// The trail south (Shonimōfu): from the yard's south port down the west bank to the south edge.
const southExit = onAB(V(-15, 0));
const tW = onAB(V(-15 - PathHalf, 0)), tE = onAB(V(-15 + PathHalf, 0));
const stMid = [V(ySw.x, -30), V(ySe.x, -30)];
// South trail polygon: yard port, a corner at z=-30, then the edge.
const southTrailWest = [ySw, stMid[0], tW], southTrailEast = [ySe, stMid[1], tE];

// Bank points north to south, with the bridge corners put in.
const westBankPts = [westBank[0], westBank[1], westBank[2], bW1, bW0, ...westBank.slice(3)];
const eastBankPts = [eastBank[0], eastBank[1], eastBank[2], bE1, bE0, ...eastBank.slice(3)];
const iW1 = 3, iE1 = 3;   // index of the bridge's north corner in those lists

// ── Regions (polygons), each cut into convex faces ──────────────────────────
const yardArc = (from, to) => { const r = []; for (let i = from; ; i = (i + 1) % yard.length) { r.push(yard[i]); if (i === to) break; } return r; };
const regions = [
  { name: 'shrine yard', terrain: 'city', poly: yard },
  { name: 'bridge', terrain: 'bridge', poly: [bW0, bE0, bE1, bW1] },
  { name: 'bridge path', terrain: 'dirt', poly: [yEs, bW0, bW1, yEn] },
  { name: 'east path', terrain: 'dirt', poly: [bE0, sE0, sE1, bE1] },
  { name: 'trail west', terrain: 'dirt', poly: [wtS[0], wtS[1], wtS[2], wtN[2], wtN[1], wtN[0]] },
  { name: 'trail south', terrain: 'dirt', poly: [tW, tE, stMid[1], ySe, ySw, stMid[0]] },
  // North-west: D, along the north edge to the west bank, down it to the bridge path, round the yard's
  // north side, back along the trail's north side.
  { name: 'north-west', terrain: 'grass',
    poly: [D, ...westBankPts.slice(0, iW1 + 1), yEn, ...yardArc(5, 9), wtN[1], wtN[0]] },
  // South-west: the trail's south side, the yard's south-west, the south trail's west side, A, M.
  { name: 'south-west', terrain: 'grass', poly: [wtS[0], wtS[1], yWs, yard[11], ySw, stMid[0], tW, A, M] },
  // Between the south trail and the stream.
  { name: 'south-east', terrain: 'grass', poly: [ySe, yard[2], yEs, ...westBankPts.slice(iW1 + 1), tE, stMid[1]] },
  // The east bank.
  { name: 'east bank', terrain: 'grass', poly: [eastBankPts[0], C, B, ...eastBankPts.slice(iE1 + 1).reverse().slice(0, -1), bE0, sE0, sE1, bE1, ...eastBankPts.slice(1, iE1).reverse()] },
];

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
const vertexIndex = new Map();
world.vertices.forEach((v, i) => { const k = `${v[0]},${v[1]}`; if (!vertexIndex.has(k)) vertexIndex.set(k, i); });
const newVerts = [];
const r2 = x => Math.round(x * 100) / 100;
function vid(p) {
  const key = `${r2(p.x)},${r2(p.z)}`;
  if (!vertexIndex.has(key)) { vertexIndex.set(key, world.vertices.length + newVerts.length); newVerts.push([r2(p.x), r2(p.z)]); }
  return vertexIndex.get(key);
}

const village = [];
for (const r of regions) {
  const poly = ccw(r.poly.map(p => V(r2(p.x), r2(p.z))));
  for (const part of convexParts(poly)) {
    const pts = part.map(i => poly[i]);
    if (Math.abs(area(pts)) < 0.5) throw new Error(`degenerate face in ${r.name}`);
    village.push({ v: pts.map(vid), roomId: 1, name: 'Royas', terrain: r.terrain, region: r.name });
  }
}
const yardFace = village.findIndex(f => f.region === 'shrine yard');
const order = [village[yardFace], ...village.filter((_, i) => i !== yardFace)];
console.log(`Royas: ${order.length} faces:`, order.map(f => `${f.region}(${f.v.length})`).join(', '));

// The trail from the west: rooms 2 and 3 come down the western mountains to the village's west edge.
const R = V(-175, -20), P = V(-165, 95), Q = V(-70, 80);
const room2 = [R, M, wtS[0], wtN[0], D, Q, P].map(vid);
const room3 = [P, Q].map(vid).concat([6, 7]);
// The lake shore south of Gerlyas, and the lake (water, no faces) beyond it.
const L1 = V(-70, -830), L2 = V(70, -830);
const shore = [L1, L2].map(vid).concat([55, 54]);
const lakeRing = [L2, V(85, -880), V(80, -960), V(55, -1040), V(10, -1075), V(-40, -1060), V(-75, -990), V(-85, -900), L1];

// ── Checks: convex, no overlaps ─────────────────────────────────────────────
const allV = () => world.vertices.concat(newVerts);
function faceConvex(vs) { const pts = ccw(vs.map(i => V(...allV()[i]))); return pts.every((a, i) => cross(sub(pts[(i + 1) % pts.length], a), sub(pts[(i + 2) % pts.length], pts[(i + 1) % pts.length])) >= -0.05) && Math.abs(area(pts)) > 0.5; }
for (const f of [...order.map(f => f.v), room2, room3, shore]) if (!faceConvex(f)) throw new Error(`not convex: ${f}`);

// ── Rewrite world.json as text, keeping its layout ──────────────────────────
const lines = text.split(nl);
const vEnd = lines.findIndex((l, i) => i > 1 && l.trim() === '],');           // end of "vertices"
lines[vEnd - 1] = lines[vEnd - 1].replace(/\]\s*$/, '],');
const fmt = x => String(x).padStart(6);
lines.splice(vEnd, 0, ...newVerts.map((v, i) => `    [${fmt(v[0])}, ${fmt(v[1])}]${i < newVerts.length - 1 ? ',' : ''}`));

const faceLine = (v, roomId, name, terrain) => {
  const vs = (v.join(', ')).padEnd(22);
  const room = roomId === null ? 'null' : String(roomId).padStart(3);
  return `    { "v": [${vs}], "roomId": ${room}, "roomName": "${name.padEnd(30)}", "terrain": "${terrain}" }`;
};
const faceLines = [];
lines.forEach((l, i) => { if (l.startsWith('    { "v": [')) faceLines.push(i); });
const roomName = fi => world.faces[fi].roomName.trim();

lines[faceLines[1]] = faceLine(room2, 2, roomName(1), 'grass') + ',';
lines[faceLines[2]] = faceLine(room3, 3, roomName(2), 'forest') + ',';
lines[faceLines[21]] = faceLine([44, 45, 1, vid(eastBank.at(-1)), vid(westBank.at(-1)), vid(tE), vid(tW), 0], 22, roomName(21), 'grass') + ',';
// The valley's meadows (Gerlyas stays a town face; its own layout is still to come).
for (const fi of [22, 23, 24, 25]) lines[faceLines[fi]] = lines[faceLines[fi]].replace(/"terrain": "\w+"/, '"terrain": "grass"');

// Faces 0, 71, 72, 73 become four of the village's; the rest and the shore go before the guild
// interiors, which must stay the last faces (GuildPlots counts its plots from the first interior face).
const reuse = [0, 71, 72, 73];
reuse.forEach((fi, k) => { lines[faceLines[fi]] = faceLine(order[k].v, 1, 'Royas', order[k].terrain) + ','; });
const firstInterior = world.faces.findIndex(f => f.terrain === 'interior');
if (firstInterior <= 73) throw new Error('expected the guild interiors after the overworld');
const extra = order.slice(reuse.length).map(f => faceLine(f.v, 1, 'Royas', f.terrain) + ',');
extra.push(faceLine(shore, null, 'Ninosubirofu', 'grass') + ',');
lines.splice(faceLines[firstInterior], 0, ...extra);

// No wall round Royas. Then the water and the valley, for the client.
const pt = p => `[${r2(p.x)}, ${r2(p.z)}]`;
const wallsAt = lines.findIndex(l => l.trim() === '"walls": [');
const wallsEnd = lines.findIndex((l, i) => i > wallsAt && l === '  ]');
const tsawmah = [V(9, 370), V(0, 323.5), V(-60, 230), V(-110, 120), V(-120, 60), V(-85, 22), entryC];
const shonimofu = [southExit, V(-25, -130), V(-30, -210), V(-35, -300), V(-40, -390), V(-38, -470), V(-40, -560), V(-35, -640),
                   V(-25, -720), V(-20, -790), V(-15, -826)];
lines.splice(wallsAt, wallsEnd - wallsAt + 1,
  '  "walls": [],',
  '  "streams": [',
  `    { "name": "Shogobōmōfu", "width": ${StreamHalf * 2}, "points": [${stream.map(pt).join(', ')}],`,
  `      "bridges": [ { "name": "Royas Footbridge", "at": ${pt(V(12, Y.z))}, "along": [1, 0], "width": ${PathHalf * 2} } ] }`,
  '  ],',
  '  "lakes": [',
  `    { "name": "Ninosubirofu", "level": -8.2, "ring": [${lakeRing.map(pt).join(', ')}] }`,
  '  ],',
  '  "valleys": [',
  '    { "name": "Borogirotsu", "rooms": [1, 2, 3, 22, 23, 24, 25, 26, 27], "areas": ["Ninosubirofu"],',
  '      "paths": [',
  `        { "name": "Tsawmāh", "points": [${tsawmah.map(pt).join(', ')}] },`,
  `        { "name": "Shonimōfu", "points": [${shonimofu.map(pt).join(', ')}] }`,
  '      ] }',
  '  ]');

const out = lines.join(nl);
JSON.parse(out);   // still valid
const outFile = process.argv[3] ?? file;
fs.writeFileSync(outFile, out);
console.log(`wrote ${outFile}: +${newVerts.length} vertices, ${extra.length} faces added`);
