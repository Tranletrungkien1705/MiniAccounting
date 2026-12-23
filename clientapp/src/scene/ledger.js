// General ledger on an accountant's desk: every ink tube is one account group, its level follows the amount; the abacus shows the profit digit by digit.
// data: { tubes: [{ label, short, value, color }], digits: number }
import {
  BoxGeometry, BufferAttribute, BufferGeometry, CapsuleGeometry, Color, CylinderGeometry, DoubleSide, Group, InstancedMesh, LatheGeometry, Mesh, MeshPhysicalMaterial, MeshStandardMaterial,
  Object3D, PointLight, SphereGeometry, TorusGeometry, Vector2,
} from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import { RoundedBoxGeometry } from 'three/examples/jsm/geometries/RoundedBoxGeometry.js';
import { clamp, noise, normalsOf, paint, rnd } from './stage.js';
import { card, fit, paper, scratched, wood } from './props.js';

const FONT = 'Newsreader Variable'; const PW = 6.1; const PH = 8; const TH = 4.3; const TR = 0.52; const MOST = 5; const RODS = 11;
const rise = (u) => 0.1 + 0.62 * Math.sin(Math.PI * Math.pow(clamp(u, 0, 1), 0.52) * 0.93 + 0.1); // page height above the cover, u = 0 at the spine

/** Ruled ledger page: account columns, red margins and pen strokes. The writing is only strokes, no made-up figures. */
function ledgerPage(side) {
  return paint(1024, 1344, (g, w, h) => {
    g.fillStyle = '#f7efda'; g.fillRect(0, 0, w, h); const n = noise(128, 4, 4);
    for (let i = 0; i < 900; i++) { const x = rnd() * w; const y = rnd() * h; g.fillStyle = `rgba(150,112,58,${n[((y / h * 127) | 0) * 128 + ((x / w * 127) | 0)] * 0.07})`; g.beginPath(); g.arc(x, y, 4 + rnd() * 26, 0, 7); g.fill(); }
    const edge = g.createLinearGradient(side > 0 ? 0 : w, 0, side > 0 ? 170 : w - 170, 0); edge.addColorStop(0, 'rgba(94,62,24,.5)'); edge.addColorStop(1, 'rgba(94,62,24,0)'); g.fillStyle = edge; g.fillRect(0, 0, w, h);
    g.strokeStyle = 'rgba(48,106,112,.38)'; g.lineWidth = 2; for (let y = 210; y < h - 70; y += 41) { g.beginPath(); g.moveTo(50, y); g.lineTo(w - 50, y); g.stroke(); }
    g.strokeStyle = 'rgba(172,62,52,.62)'; g.lineWidth = 3; for (const x of [128, 136, 610, 770, 778, 930]) { g.beginPath(); g.moveTo(x, 150); g.lineTo(x, h - 60); g.stroke(); }
    g.fillStyle = '#23443b'; g.textAlign = 'center'; g.font = `600 62px "${FONT}", Georgia`; g.fillText(side > 0 ? 'Có' : 'Nợ', w / 2, 92); g.fillRect(w / 2 - 210, 116, 420, 4); g.fillRect(w / 2 - 210, 124, 420, 1.5);
    g.lineCap = 'round'; g.lineJoin = 'round';
    for (let y = 240, row = 0; y < h - 120; y += 41, row++) {
      const ink = row % 9 === 8 ? 'rgba(134,40,38,.8)' : `rgba(24,42,74,${0.6 + rnd() * 0.25})`; g.strokeStyle = ink;
      const word = (x, len) => { g.lineWidth = 2 + rnd() * 1.4; g.beginPath(); g.moveTo(x, y); for (let q = 0; q < len; q += 7) g.quadraticCurveTo(x + q + 2, y - 5 - rnd() * 17, x + q + 7, y - rnd() * 6); g.stroke(); };
      word(62, 44); let x = 160; const end = 330 + rnd() * 240; while (x < end) { const l = 28 + rnd() * 74; word(x, l); x += l + 18; }
      if (rnd() > 0.22) word(642 + rnd() * 34, 74); if (rnd() > 0.45) word(806 + rnd() * 20, 82);
      if (row % 9 === 8) { g.fillStyle = ink; g.fillRect(620, y + 7, 300, 2.5); g.fillRect(620, y + 13, 300, 2.5); }
    }
  });
}

/** One half of the open book: curved top sheet, or the block of sheets below it. */
function sheet(side, lift, segs = 40) {
  const pos = []; const uv = []; const idx = [];
  for (let i = 0; i <= segs; i++) { const u = i / segs; for (const z of [-0.5, 0.5]) { pos.push(side * u * PW, rise(u) + lift, z * PH); uv.push(side > 0 ? u : 1 - u, 0.5 - z); } }
  for (let i = 0; i < segs; i++) { const a = i * 2; if (side > 0) idx.push(a, a + 1, a + 2, a + 1, a + 3, a + 2); else idx.push(a, a + 2, a + 1, a + 1, a + 2, a + 3); }
  const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(new Float32Array(pos), 3)); g.setAttribute('uv', new BufferAttribute(new Float32Array(uv), 2)); g.setIndex(idx); g.computeVertexNormals(); return g;
}
function block(side, segs = 40) {
  const pos = []; const uv = []; const quad = (a, b, c, d, ua, ub) => { for (const [p, q] of [[a, [0, ua]], [b, [0, ub]], [c, [1, ub]], [a, [0, ua]], [c, [1, ub]], [d, [1, ua]]]) { pos.push(...p); uv.push(...q); } };
  for (const z of [-1, 1]) for (let i = 0; i < segs; i++) { const u = i / segs; const v = (i + 1) / segs; const Z = z * (PH / 2 - 0.02); quad([side * u * PW, 0, Z], [side * u * PW, rise(u), Z], [side * v * PW, rise(v), Z], [side * v * PW, 0, Z], 0, 1); }
  quad([side * PW, 0, -PH / 2], [side * PW, rise(1), -PH / 2], [side * PW, rise(1), PH / 2], [side * PW, 0, PH / 2], 0, 0.3);
  const g = new BufferGeometry(); g.setAttribute('position', new BufferAttribute(new Float32Array(pos), 3)); g.setAttribute('uv', new BufferAttribute(new Float32Array(uv), 2)); g.computeVertexNormals(); return g;
}

export function build({ scene, key, redraw }) {
  key.color.set('#ffe8c4'); key.intensity = 1.55; key.position.set(-8, 12, 9); scene.environmentIntensity = 0.34;
  const solid = (geo, mat, parent = scene) => { const m = new Mesh(geo, mat); m.castShadow = m.receiveShadow = true; parent.add(m); return m; };
  const walnut = new MeshStandardMaterial({ ...wood('#8d5a34', '#3c2113', [1.6, 0.7]), roughness: 0.5 }); const cherry = new MeshStandardMaterial({ ...wood('#b0683a', '#5f2d17'), roughness: 0.42 });
  const brass = new MeshStandardMaterial({ color: '#dcaa52', map: scratched([2, 2]), metalness: 1, roughness: 0.27 });
  const grain = noise(128, 24, 3); const leather = new MeshStandardMaterial({ color: '#0b4a3b', roughness: 0.58, normalMap: normalsOf(grain, 128, 2.4, { repeat: [7, 5] }) });

  // desk top
  solid(new RoundedBoxGeometry(16.6, 0.55, 8.4, 4, 0.16).translate(0, -0.28, 0.9), walnut); solid(new RoundedBoxGeometry(16.1, 0.3, 7.9, 3, 0.1).translate(0, -0.66, 0.9), cherry);

  // open book leaning on a stand
  const book = new Group(); book.position.set(0, 0.75, -2.3); book.rotation.x = 1.13; scene.add(book); const pages = new Group(); pages.position.z = -PH / 2; book.add(pages);
  solid(new RoundedBoxGeometry(PW * 2 + 0.55, 0.16, PH + 0.5, 3, 0.07).translate(0, -0.1, 0), leather, pages); solid(new CylinderGeometry(0.3, 0.3, PH + 0.46, 24).rotateX(Math.PI / 2).translate(0, -0.12, 0), leather, pages);
  for (const x of [-1, 1]) for (const z of [-1, 1]) solid(new RoundedBoxGeometry(0.95, 0.2, 0.95, 2, 0.06).rotateY(0).translate(x * (PW - 0.12), -0.1, z * (PH / 2 - 0.12)), brass, pages);
  const edges = paint(16, 256, (g, w, h) => { for (let y = 0; y < h; y++) { const v = 196 + rnd() * 46; g.fillStyle = `rgb(${v},${v - 12},${v - 40})`; g.fillRect(0, y, w, 1); } });
  const side = new MeshStandardMaterial({ map: edges, roughness: 0.9, side: DoubleSide }); const left = new MeshStandardMaterial({ map: ledgerPage(-1), roughness: 0.86, side: DoubleSide }); const right = new MeshStandardMaterial({ map: ledgerPage(1), roughness: 0.86, side: DoubleSide });
  solid(block(-1), side, pages); solid(block(1), side, pages); solid(sheet(-1, 0.012), left, pages); solid(sheet(1, 0.012), right, pages);
  const ribbon = solid(new BoxGeometry(0.2, 0.012, 2.2, 1, 1, 12).translate(0, 0, 1.1), new MeshStandardMaterial({ color: '#a3322c', roughness: 0.6 }), pages); ribbon.position.set(0.16, 0.42, PH / 2 - 0.6); ribbon.rotation.x = 0.28;
  // two sheets that keep turning
  const SEG = 26; const turning = [0, 1].map((n) => { const geo = sheet(1, 0, SEG); const m = solid(geo, n ? right : left, pages); m.castShadow = false; return { m, geo, start: n * 7.5 }; });
  const turn = ({ m, geo, start }, t) => {
    const cycle = (t + 6 - start) % 15; const p = clamp(cycle / 2.6, 0, 1); const k = p * p * (3 - 2 * p); m.visible = p > 0 && p < 1; if (!m.visible) return;
    const at = geo.attributes.position; let x = 0; let y = rise(0); const air = Math.sin(k * Math.PI);
    for (let i = 0; i <= SEG; i++) {
      const u = i / SEG; const lag = air * (0.95 - 1.5 * u); const a = k * Math.PI + lag * 0.75; if (i) { x += (Math.cos(a) * PW) / SEG; y += (Math.sin(a) * PW) / SEG; }
      const w = Math.pow(air, 0.6); const flat = (1 - 2 * k) * u * PW; const px = flat * (1 - w) + x * w; const py = (rise(u) + 0.03) * (1 - w) + Math.max(y, rise(Math.abs(px) / PW) + 0.03) * w;
      at.setXYZ(i * 2, px, py, -PH / 2); at.setXYZ(i * 2 + 1, px, py, PH / 2);
    }
    at.needsUpdate = true; geo.computeVertexNormals();
  };

  // ink tubes in a turned rack
  const rack = new Group(); rack.position.set(-1.05, 0, 2.3); scene.add(rack); let shelf; const glass = new MeshPhysicalMaterial({ color: '#f2fbf8', transparent: true, opacity: 0.17, roughness: 0.04, clearcoat: 1, envMapIntensity: 3.4, side: DoubleSide, depthWrite: false });
  const shell = new LatheGeometry([[0, 0], [TR * 0.72, 0.02], [TR * 0.95, 0.12], [TR, 0.32], [TR, TH - 0.06], [TR + 0.09, TH], [TR + 0.09, TH + 0.06], [TR - 0.03, TH + 0.06]].map((q) => new Vector2(...q)), 44);
  const marks = []; for (let i = 1; i < 14; i++) marks.push(new BoxGeometry(i % 5 ? 0.12 : 0.24, 0.018, 0.01).translate(TR * 0.5, i * 0.29 + 0.3, 0).applyMatrix4(new Object3D().matrix)); const scale = mergeGeometries(marks);
  const tubes = Array.from({ length: MOST }, (_, i) => {
    const g = new Group(); g.userData.i = i; rack.add(g); const ink = new MeshPhysicalMaterial({ roughness: 0.12, clearcoat: 1, clearcoatRoughness: 0.05, sheen: 0.4 });
    const body = solid(new CylinderGeometry(TR * 0.88, TR * 0.88, 1, 36).translate(0, 0.5, 0), ink, g); body.position.y = 0.2; solid(new SphereGeometry(TR * 0.88, 36, 14, 0, 7, Math.PI / 2, Math.PI / 2).scale(1, 0.3, 1), ink, g).position.y = 0.2;
    const top = new Mesh(new CylinderGeometry(TR * 0.89, TR * 0.86, 0.05, 36), new MeshPhysicalMaterial({ roughness: 0.08, clearcoat: 1 })); g.add(top);
    const outer = new Mesh(shell, glass); outer.renderOrder = 2; g.add(outer); const line = new Mesh(scale, new MeshStandardMaterial({ color: '#fffbe9', transparent: true, opacity: 0.8 })); line.position.z = TR * 0.88; g.add(line);
    const collar = solid(new TorusGeometry(TR + 0.06, 0.07, 12, 40).rotateX(Math.PI / 2), brass, g); collar.position.y = 0.92;
    const tag = card(1.84, 1.06, null, { px: 180, roughness: 0.85 }); tag.position.set(0, 0.24, 1.03); g.add(tag); const drops = Array.from({ length: 5 }, () => { const b = new Mesh(new SphereGeometry(0.035 + rnd() * 0.03, 10, 8), new MeshStandardMaterial({ color: '#ffffff', transparent: true, opacity: 0.5, roughness: 0.1 })); g.add(b); return { b, x: (rnd() - 0.5) * 0.6, z: 0.3 + rnd() * 0.14, s: 0.2 + rnd() * 0.25, o: rnd() * 9 }; });
    return { g, ink, body, top, tag, drops, want: 0.04, now: 0.04, lift: 0 };
  });
  const paintTag = (s, it) => s.tag.redraw((g, w, h) => {
    g.fillStyle = '#fbf4e2'; g.fillRect(0, 0, w, h); g.strokeStyle = it.color; g.lineWidth = 0.03; g.strokeRect(0.05, 0.05, w - 0.1, h - 0.1); g.textAlign = 'center'; g.fillStyle = '#2b2a22'; fit(g, it.label, w / 2, 0.42, w - 0.16, 0.31, 'Be Vietnam Pro', 700); g.fillStyle = it.color; fit(g, it.short, w / 2, 0.86, w - 0.16, 0.42, FONT, 700);
  });

  // abacus: 1 upper and 4 lower beads per rod
  const aba = new Group(); aba.position.set(4.75, 0.1, 3.2); aba.rotation.set(-1.05, -0.2, 0, 'YXZ'); scene.add(aba); const AW = 5.1; const AH = 2.5; const step = (AW - 0.5) / RODS;
  for (const [w, h, x, y] of [[AW + 0.34, 0.26, 0, AH / 2], [AW + 0.34, 0.26, 0, -AH / 2], [0.26, AH, AW / 2, 0], [0.26, AH, -AW / 2, 0], [AW, 0.13, 0, AH * 0.2]]) solid(new RoundedBoxGeometry(w, h, 0.42, 3, 0.06).translate(x, y, 0), cherry, aba);
  const rodGeo = []; for (let i = 0; i < RODS; i++) rodGeo.push(new CylinderGeometry(0.028, 0.028, AH, 10).translate((i - (RODS - 1) / 2) * step, 0, 0)); solid(mergeGeometries(rodGeo), brass, aba); solid(mergeGeometries([-1, 1].flatMap((x) => [-1, 1].map((y) => new SphereGeometry(0.1, 14, 10).translate(x * (AW / 2), y * (AH / 2), 0.2)))), brass, aba);
  const beadGeo = new LatheGeometry([[0.04, -0.13], [0.1, -0.13], [0.205, -0.015], [0.205, 0.015], [0.1, 0.13], [0.04, 0.13]].map((q) => new Vector2(...q)), 22); const beads = new InstancedMesh(beadGeo, new MeshPhysicalMaterial({ color: '#ffffff', roughness: 0.28, clearcoat: 0.8 }), RODS * 5); beads.castShadow = beads.receiveShadow = true; beads.frustumCulled = false; aba.add(beads);
  const o = new Object3D(); const digit = Array.from({ length: RODS }, () => 0); const bead = Array.from({ length: RODS * 5 }, () => 0); const shade = new Color(); for (let i = 0; i < RODS * 5; i++) beads.setColorAt(i, shade.set(i % 5 === 0 ? '#0f5a48' : ((RODS - 1 - ((i / 5) | 0)) / 3 | 0) % 2 ? '#22201c' : '#7c2f1f'));
  let total = 0; let since = 0;

  // inkwell with a dip pen, blotter roll, loose coins of brass weights
  const well = new Group(); well.position.set(-6.75, 0, 3.1); scene.add(well);
  solid(new LatheGeometry([[0, 0], [0.78, 0], [0.85, 0.08], [0.85, 0.62], [0.7, 0.86], [0.36, 0.95], [0.34, 1.12], [0.44, 1.16], [0.44, 1.24], [0.3, 1.24], [0.28, 0.5], [0, 0.5]].map((q) => new Vector2(...q)), 44), new MeshPhysicalMaterial({ color: '#123f38', roughness: 0.1, clearcoat: 1, metalness: 0.15 }), well);
  const quill = new Group(); quill.position.set(0.12, 0.62, 0); quill.rotation.set(0.12, 0, -0.5); well.add(quill); solid(new CylinderGeometry(0.07, 0.045, 3.3, 16).translate(0, 2.05, 0), cherry, quill); solid(new CylinderGeometry(0.085, 0.085, 0.36, 16).translate(0, 0.62, 0), brass, quill); solid(new CapsuleGeometry(0.075, 0.12, 6, 14).translate(0, 3.75, 0), brass, quill);
  const slips = new MeshStandardMaterial({ map: paper('#f4ead0'), roughness: 0.9 }); for (let i = 0; i < 7; i++) { const s = solid(new BoxGeometry(2.05, 0.022, 1.3), slips); s.position.set(-5.75 + rnd() * 0.12, 0.02 + i * 0.024, 4.05 + rnd() * 0.1); s.rotation.y = 0.26 + (rnd() - 0.5) * 0.16; }
  const warm = new PointLight('#ffc879', 9, 14, 1.7); warm.position.set(0, 4, 5); scene.add(warm); 

  let items = []; const refresh = () => { items.forEach((it, i) => paintTag(tubes[i], it)); redraw(); }; document.fonts?.load(`700 20px "${FONT}"`).then(() => { left.map.dispose(); right.map.dispose(); left.map = ledgerPage(-1); right.map = ledgerPage(1); refresh(); });
  return {
    eye: [0.2, 6.4, 21.4], look: [0.1, 2.75, 0], fov: 31, aspect: 1.62, sway: 1.7, hot: tubes.map((s) => s.g),
    setData(d) {
      items = (d?.tubes || []).slice(0, MOST); const max = Math.max(1, ...items.map((x) => Math.abs(x.value))); total = Math.min(10 ** RODS - 1, Math.abs(Math.round(d?.digits || 0))); since = -1; const gap = 1.9; const n = items.length;
      if (shelf) { rack.remove(shelf); shelf.geometry.dispose(); shelf = null; } if (n) shelf = solid(new RoundedBoxGeometry(n * gap + 0.25, 1.1, 2, 4, 0.12).translate(0, 0.55, 0), cherry, rack);
      tubes.forEach((s, i) => { s.g.visible = i < n; if (i >= n) return; s.g.position.x = (i - (n - 1) / 2) * gap; s.g.position.y = 0.32; s.want = Math.max(0.03, (Math.abs(items[i].value) / max) * (TH - 0.55)); s.ink.color.set(items[i].color); s.top.material.color.set(items[i].color).lerp(shade.set('#ffffff'), 0.12); });
      refresh();
    },
    update(t, dt, { open, mouse, ground, live }) {
      const e = (r) => 1 - Math.pow(1 - r, dt); turning.forEach((s) => turn(s, t));
      tubes.forEach((s, i) => {
        if (!s.g.visible) return; s.now += (s.want - s.now) * e(0.035); s.lift += ((open === i ? 1 : 0) - s.lift) * e(0.13); s.g.position.y = 0.32 + s.lift * 0.42; s.g.rotation.z = Math.sin(t * 2.2 + i) * 0.02 * s.lift;
        const level = s.now + Math.sin(t * 1.5 + i * 1.3) * 0.02; s.body.scale.y = level; s.top.position.y = 0.2 + level; s.top.rotation.x = Math.sin(t * 1.9 + i) * 0.035 + mouse.y * 0.05; s.top.rotation.z = Math.cos(t * 1.6 + i) * 0.035 - mouse.x * 0.06; s.ink.emissive.copy(s.ink.color); s.ink.emissiveIntensity = 0.02 + s.lift * 0.5;
        for (const d of s.drops) { const k = ((t * d.s + d.o) % 1); d.b.visible = level > 0.3; d.b.position.set(d.x, 0.25 + k * level, Math.sqrt(Math.max(0, 0.2 - d.x * d.x))); }
      });
      // the abacus counts up to the profit, rests, then counts again
      since = since < 0 ? 0 : since + dt / 60; const k = clamp(((since % 16) - 0.4) / 3.4, 0, 1); const shown = Math.round(total * (1 - Math.pow(1 - k, 3)));
      for (let r = 0; r < RODS; r++) {
        digit[r] = Math.floor(shown / 10 ** (RODS - 1 - r)) % 10; const x = (r - (RODS - 1) / 2) * step;
        for (let b = 0; b < 5; b++) { const n = r * 5 + b; const on = b === 0 ? digit[r] >= 5 : digit[r] % 5 >= b; bead[n] += ((on ? 1 : 0) - bead[n]) * e(0.22); const y = b === 0 ? AH * 0.44 - bead[n] * 0.27 - 0.07 : AH * 0.05 - (b - 1) * 0.262 - (1 - bead[n]) * 0.28; o.position.set(x, y, 0); o.updateMatrix(); beads.setMatrixAt(n, o.matrix); }
      }
      beads.instanceMatrix.needsUpdate = true;
      quill.rotation.z = -0.5 + Math.sin(t * 0.8) * 0.02 - mouse.x * 0.05; const lx = live ? clamp(ground.x, -8, 8) : Math.sin(t * 0.4) * 5; warm.position.x += (lx - warm.position.x) * e(0.08); warm.position.z = 4.6 - mouse.y; redraw();
    },
  };
}
