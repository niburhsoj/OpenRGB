// The PC, measured by eye from video. Units are decimetres.
// +x = front of the case, +y = up, +z = towards the glass side.
import * as THREE from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import { RoundedBoxGeometry } from 'three/examples/jsm/geometries/RoundedBoxGeometry.js';

const V = (x, y, z) => new THREE.Vector3(x, y, z);

export function buildRig() {
  const root = new THREE.Group();
  const glows = [];           // { part, offset, material, gain }
  const spinners = [];
  const pickables = [];

  const metal = new THREE.MeshStandardMaterial({ color: 0x17181b, metalness: 0.75, roughness: 0.42 });
  const brushed = new THREE.MeshStandardMaterial({ color: 0x1d1e22, metalness: 0.9, roughness: 0.34 });
  const matte = new THREE.MeshStandardMaterial({ color: 0x0d0e10, metalness: 0.2, roughness: 0.75 });
  const board = new THREE.MeshStandardMaterial({ color: 0x101114, metalness: 0.35, roughness: 0.6 });
  const chrome = new THREE.MeshStandardMaterial({ color: 0x9b9da3, metalness: 1, roughness: 0.25 });
  const blade = new THREE.MeshStandardMaterial({ color: 0x1a1b1f, metalness: 0.1, roughness: 0.5, side: THREE.DoubleSide });

  const mesh = (geometry, material, x = 0, y = 0, z = 0, parent = root) => {
    const m = new THREE.Mesh(geometry, material);
    m.position.set(x, y, z);
    parent.add(m);
    return m;
  };
  const box = (w, h, d, material, x, y, z, parent, r = 0.02) =>
    mesh(new RoundedBoxGeometry(w, h, d, 2, Math.min(r, w / 2.01, h / 2.01, d / 2.01)), material, x, y, z, parent);

  /** A lit surface. gain > 1 makes it bloom; opacity < 1 makes it look like lit acrylic. */
  const glow = (geometry, part, offset, { gain = 1.6, opacity = 1, x = 0, y = 0, z = 0, parent = root } = {}) => {
    const material = new THREE.MeshBasicMaterial({ color: 0, transparent: opacity < 1, opacity, depthWrite: opacity === 1, side: opacity < 1 ? THREE.DoubleSide : THREE.FrontSide });
    const m = mesh(geometry, material, x, y, z, parent);
    m.userData.part = part;
    pickables.push(m);
    glows.push({ part, offset, material, gain });
    return m;
  };
  /** An invisible, easy to click volume. */
  const hit = (w, h, d, part, x, y, z, parent = root) => {
    const m = mesh(new THREE.BoxGeometry(w, h, d), hitMaterial, x, y, z, parent);
    m.userData.part = part;
    pickables.push(m);
  };
  const hitMaterial = new THREE.MeshBasicMaterial({ colorWrite: false, depthWrite: false, transparent: true, opacity: 0 });

  // ---- case -------------------------------------------------------------
  const X = 2.24, Y = 4.4, Z = 1.36, Y0 = 0.16;
  box(2 * X, 0.1, 2 * Z, brushed, 0, Y0 + Y, 0, root, 0.03);
  box(2 * X, 0.16, 2 * Z, metal, 0, Y0 + 0.02, 0, root, 0.03);
  box(2 * X, Y, 0.05, matte, 0, Y0 + Y / 2, -Z + 0.02);
  box(0.05, Y, 2 * Z, metal, -X + 0.02, Y0 + Y / 2, 0);
  for (const [px, pz] of [[X - 0.05, Z - 0.05], [-X + 0.05, Z - 0.05], [X - 0.05, -Z + 0.05]]) box(0.1, Y, 0.1, metal, px, Y0 + Y / 2, pz);
  for (const px of [-1.6, 1.6]) for (const pz of [-1, 1]) box(0.5, 0.12, 0.26, matte, px, 0.05, pz);

  const slot = new THREE.BoxGeometry(0.13, 0.012, 0.022), slots = [];
  for (let i = 0; i < 17; i++) for (let j = 0; j < 13; j++) slots.push(slot.clone().translate(-1.5 + i * 0.185 + (j % 2) * 0.09, Y0 + Y + 0.05, -0.62 + j * 0.105));
  mesh(mergeGeometries(slots), new THREE.MeshBasicMaterial({ color: 0x040405 }));

  const glass = new THREE.MeshStandardMaterial({ color: 0x20242a, metalness: 0.9, roughness: 0.06, transparent: true, opacity: 0.13, depthWrite: false });
  mesh(new THREE.PlaneGeometry(2 * X - 0.12, Y - 0.1), glass, 0, Y0 + Y / 2, Z + 0.005).renderOrder = 10;

  // ---- motherboard wall ---------------------------------------------------
  const wall = -0.62;
  box(2 * X - 0.1, Y - 0.15, 0.05, matte, 0, Y0 + Y / 2, wall - 0.06);
  box(2.46, 3.05, 0.05, board, -0.86, 2.86, wall);
  const traces = [];
  for (let i = 0; i < 26; i++) {
    const w = 0.05 + (i * 37 % 17) / 60, h = 0.03 + (i * 53 % 11) / 90;
    traces.push(new THREE.BoxGeometry(w, h, 0.05).translate(-1.95 + (i * 61 % 100) / 46, 1.45 + (i * 29 % 100) / 35, wall + 0.04));
  }
  mesh(mergeGeometries(traces), new THREE.MeshStandardMaterial({ color: 0x24262b, metalness: 0.6, roughness: 0.45 }));

  // AORUS cover over the rear ports: the part with the reversed plug
  const cover = new THREE.Group(); cover.position.set(-1.74, 3.5, wall + 0.26); root.add(cover);
  box(0.6, 1.5, 0.42, matte, 0, 0, 0, cover, 0.05);
  for (let i = 0; i < 8; i++) glow(new THREE.BoxGeometry(0.018, 0.78 - i * 0.055, 0.012), 'aorus', i * 0.01, { x: -0.2 + i * 0.052, y: 0.28 - i * 0.027, z: 0.215, gain: 0.55, parent: cover });
  glow(textPlate('AORUS'), 'aorus', 0.08, { x: 0.02, y: -0.42, z: 0.218, gain: 1.5, parent: cover });
  glow(new THREE.BoxGeometry(0.03, 1.35, 0.03), 'aorus', 0.1, { x: 0.325, y: 0, z: 0.12, gain: 1.7, parent: cover });
  hit(0.75, 1.5, 0.5, 'aorus', -1.74, 3.5, wall + 0.28);

  // CPU water block
  const cpu = new THREE.Group(); cpu.position.set(-0.86, 3.38, wall + 0.14); root.add(cpu);
  box(0.92, 0.92, 0.1, chrome, 0, 0, 0, cpu);
  glow(chamfered(0.92, 0.92, 0.16, 0.13), 'loop', 0.05, { z: 0.06, gain: 0.95, opacity: 0.85, parent: cpu });
  box(0.36, 0.36, 0.02, board, 0, 0, 0.23, cpu, 0.01);
  for (const [bx, by] of [[-0.36, -0.36], [0.36, -0.36], [-0.36, 0.36], [0.36, 0.36]]) mesh(new THREE.CylinderGeometry(0.035, 0.035, 0.03, 12).rotateX(Math.PI / 2), matte, bx, by, 0.235, cpu);

  // Memory: four sticks
  for (let i = 0; i < 4; i++) {
    const x = -0.17 + i * 0.13;
    box(0.055, 1.33, 0.36, chrome, x, 3.38, wall + 0.2, root, 0.01);
    glow(new RoundedBoxGeometry(0.062, 1.33, 0.09, 2, 0.02), 'ram', i * 0.06, { x, y: 3.38, z: wall + 0.42, gain: 1.7 });
  }
  hit(0.46, 1.4, 0.5, 'ram', 0.03, 3.38, wall + 0.25);

  // Chipset heatsink
  box(0.74, 0.62, 0.12, metal, -0.2, 1.72, wall + 0.08);
  glow(new THREE.BoxGeometry(0.6, 0.03, 0.02), 'chipset', 0, { x: -0.2, y: 1.9, z: wall + 0.15 });
  glow(new THREE.BoxGeometry(0.36, 0.03, 0.02), 'chipset', 0.05, { x: -0.08, y: 1.55, z: wall + 0.15 });
  hit(0.8, 0.7, 0.25, 'chipset', -0.2, 1.72, wall + 0.12);

  // Graphics card: flat, backplate up, water block underneath
  const gpu = new THREE.Group(); gpu.position.set(-0.58, 2.2, 0.06); root.add(gpu);
  box(2.9, 0.04, 1.26, metal, 0, 0.14, 0, gpu, 0.015);
  box(2.9, 0.03, 1.26, board, 0, 0.07, 0, gpu, 0.01);
  glow(chamfered(1.24, 2.76, 0.12, 0.14).rotateX(-Math.PI / 2).rotateY(Math.PI / 2), 'loop', 0.12, { y: -0.11, gain: 0.6, opacity: 0.7, parent: gpu });
  glow(new THREE.BoxGeometry(2.3, 0.035, 0.02), 'gpu', 0, { y: 0.105, z: 0.635, gain: 1.7, parent: gpu });
  glow(new THREE.BoxGeometry(0.9, 0.012, 0.05), 'gpu', 0.1, { x: 0.7, y: 0.165, z: 0.3, gain: 1.4, parent: gpu });
  box(0.4, 0.34, 0.2, matte, -0.45, -0.02, 0.7, gpu, 0.03);
  hit(2.95, 0.4, 1.4, 'gpu', 0, 0.02, 0.02, gpu);

  // Braided power cables
  const cable = new THREE.MeshStandardMaterial({ color: 0x15161a, roughness: 0.9 }), strands = [];
  for (let i = 0; i < 9; i++) for (let row = 0; row < 2; row++) {
    const x = 0.02 + i * 0.05, lift = 0.05 * row;
    strands.push(new THREE.TubeGeometry(new THREE.CatmullRomCurve3([
      V(x, 2.3, 0.7 + lift), V(x + 0.02, 2.36, 0.93 + lift), V(x + 0.16, 2.05, 1.05 + lift), V(x + 0.42, 1.55, 0.8 + lift), V(x + 0.62, 1.2, -0.3)]), 28, 0.021, 6));
  }
  mesh(mergeGeometries(strands), cable);

  // ---- fans ---------------------------------------------------------------
  const blades = bladeGeometry();
  const spin = (group, z, scale = 1) => {
    const f = mesh(blades, blade, 0, 0, z, group); f.scale.setScalar(scale);
    spinners.push(f);
  };
  // Lian Li UNI FAN SL: square frame, two lit edges on each face. Local +z faces into the case.
  const slFan = (part, offset) => {
    const g = new THREE.Group(); root.add(g);
    mesh(frameGeometry(), matte, 0, 0, 0, g);
    spin(g, 0.02);
    mesh(new THREE.CylinderGeometry(0.2, 0.2, 0.2, 24).rotateX(Math.PI / 2), matte, 0, 0, 0.02, g);
    glow(new THREE.CircleGeometry(0.13, 24), part, offset, { z: 0.125, gain: 0.35, parent: g });
    let i = 0;
    for (const side of [-1, 1]) for (const face of [-0.1, 0.13]) {
      glow(edgeBar(), part, offset + 0.03 * i++, { y: side * 0.565, z: face, gain: 1.9, parent: g }).rotation.z = side < 0 ? Math.PI : 0;
    }
    hit(1.2, 1.2, 0.3, part, 0, 0, 0, g);
    return g;
  };
  for (let i = 0; i < 3; i++) {
    const x = -1.32 + i * 1.22;
    const top = slFan('top', i * 0.08); top.position.set(x, 4.3, 0.28); top.rotation.x = Math.PI / 2;
    const bottom = slFan('bottom', i * 0.08); bottom.position.set(x, 0.46, 0.28); bottom.rotation.x = -Math.PI / 2;
  }
  const rear = slFan('rear', 0); rear.position.set(-2.04, 3.42, 0.42); rear.rotation.y = Math.PI / 2;

  // Corsair ring fans beside the motherboard
  for (let i = 0; i < 3; i++) {
    const g = new THREE.Group(); g.position.set(1.0, 0.98 + i * 1.22, wall + 0.12); root.add(g);
    mesh(frameGeometry(), matte, 0, 0, 0, g);
    glow(new THREE.TorusGeometry(0.49, 0.045, 10, 56), 'loop', 0.1 + i * 0.04, { z: 0.12, gain: 1.7, parent: g });
    glow(new THREE.RingGeometry(0.19, 0.45, 48), 'loop', 0.12 + i * 0.04, { z: 0.04, gain: 0.6, opacity: 0.55, parent: g });
    spin(g, 0.07, 0.86);
    mesh(new THREE.CylinderGeometry(0.19, 0.19, 0.1, 28).rotateX(Math.PI / 2), matte, 0, 0, 0.09, g);
    hit(1.18, 1.18, 0.3, 'loop', 0, 0, 0.05, g);
  }

  // ---- front: reservoir plate, light strip, port column -----------------------
  const front = X - 0.06, plate = new THREE.Group(); plate.position.set(front, Y0 + Y / 2, 0.42); plate.rotation.y = Math.PI / 2; root.add(plate);
  // plate local: +x = away from the glass side, +y = up, +z = out of the front
  glow(new THREE.PlaneGeometry(1.62, 4.1), 'loop', 0, { gain: 0.62, opacity: 0.92, z: -0.05, parent: plate });
  glow(channelGeometry(), 'loop', 0.04, { gain: 1.25, z: 0.0, parent: plate });
  const etched = new THREE.LineBasicMaterial({ color: 0x050607, transparent: true, opacity: 0.75 });
  for (const outline of channelShapes()) plate.add(new THREE.LineLoop(new THREE.BufferGeometry().setFromPoints(outline.getPoints(10).map(p => V(p.x, p.y, 0.012))), etched));
  const wedge = new THREE.Shape([[0.78, -0.62], [0.42, -0.62], [-0.05, -1.05], [-0.05, -1.5], [0.78, -1.5]].map(p => new THREE.Vector2(...p)));
  mesh(new THREE.ShapeGeometry(wedge), new THREE.MeshStandardMaterial({ color: 0x14100c, roughness: 0.35, metalness: 0.4 }), 0, 0, 0.02, plate);
  const wheel = []; for (let i = 0; i < 10; i++) wheel.push(new THREE.BoxGeometry(0.11, 0.022, 0.01).translate(0.05, 0, 0).rotateZ(i * Math.PI / 5));
  const flow = mesh(mergeGeometries(wheel), matte, -0.55, 0.62, 0.02, plate); spinners.push(flow);
  const screws = []; for (const [sx, sy] of [[0.7, 1.9], [-0.72, 1.9], [0.7, -0.45], [-0.72, -1.95], [0.7, -1.95]]) screws.push(new THREE.CylinderGeometry(0.05, 0.05, 0.03, 16).rotateX(Math.PI / 2).translate(sx, sy, 0.01));
  mesh(mergeGeometries(screws), chrome, 0, 0, 0, plate);
  glow(new THREE.BoxGeometry(0.03, 4.16, 0.03), 'loop', 0.02, { x: 0.9, z: 0.05, gain: 2, parent: plate });
  box(0.76, 4.3, 0.1, metal, 1.34, 0, 0.0, plate);
  const ports = [];
  for (const [y, w, h] of [[1.86, 0.2, 0.32], [1.52, 0.16, 0.16], [1.26, 0.13, 0.2], [0.98, 0.13, 0.2], [0.74, 0.08, 0.08], [0.6, 0.08, 0.08], [0.43, 0.08, 0.12], [0.18, 0.13, 0.22]]) ports.push(new RoundedBoxGeometry(w, h, 0.03, 2, 0.014).translate(1.34, y, 0.05));
  mesh(mergeGeometries(ports), chrome, 0, 0, 0, plate);
  mesh(new THREE.BoxGeometry(0.13, 0.24, 0.04), new THREE.MeshBasicMaterial({ color: 0x8f86ff }), 1.34, 1.86, 0.05, plate);
  const hex = new THREE.TorusGeometry(0.15, 0.022, 4, 6); hex.rotateZ(Math.PI / 6);
  mesh(hex, chrome, 1.34, -1.5, 0.06, plate);
  mesh(new THREE.PlaneGeometry(1.74, 4.2), glass, -0.02, 0, 0.075, plate).renderOrder = 11;
  hit(1.75, 4.2, 0.2, 'loop', 0, 0, 0, plate);

  // ---- hard tubing ------------------------------------------------------------
  const tube = (offset, radius, ...points) => {
    const path = new THREE.CurvePath();
    let from = points[0];
    for (let i = 1; i < points.length - 1; i++) {
      const p = points[i], a = p.clone().lerp(from, Math.min(1, radius / p.distanceTo(from))), b = p.clone().lerp(points[i + 1], Math.min(1, radius / p.distanceTo(points[i + 1])));
      path.add(new THREE.LineCurve3(from, a)); path.add(new THREE.QuadraticBezierCurve3(a, p, b));
      from = b;
    }
    path.add(new THREE.LineCurve3(from, points.at(-1)));
    const g = new THREE.TubeGeometry(path, 90, 0.085, 16);
    g.computeVertexNormals();
    const material = new THREE.MeshStandardMaterial({ color: 0x5c5856, roughness: 0.5, transparent: true, opacity: 0.88, emissive: 0, envMapIntensity: 0.7 });
    const m = mesh(g, material);
    m.userData.part = 'loop'; pickables.push(m);
    glows.push({ part: 'loop', offset, material, gain: 0.2, emissive: true });
    for (const [end, next] of [[points[0], points[1]], [points.at(-1), points.at(-2)]]) {
      const f = mesh(new THREE.CylinderGeometry(0.125, 0.125, 0.2, 20), matte, end.x, end.y, end.z);
      f.quaternion.setFromUnitVectors(V(0, 1, 0), next.clone().sub(end).normalize());
    }
  };
  const inlet = front - 0.2;
  tube(0.03, 0.2, V(-0.98, 3.58, wall + 0.4), V(-0.98, 3.58, 0.5), V(inlet, 3.58, 0.5));
  tube(0.06, 0.2, V(-0.74, 3.16, wall + 0.4), V(-0.74, 3.16, 0.62), V(inlet, 3.16, 0.62));
  tube(0.09, 0.2, V(-1.75, 4.0, 0.86), V(inlet, 4.0, 0.86));
  tube(0.14, 0.2, V(-0.5, 2.0, 0.42), V(-0.5, 1.62, 0.42), V(inlet, 1.62, 0.42));
  tube(0.17, 0.2, V(-1.2, 2.0, 0.55), V(-1.2, 1.2, 0.55), V(inlet, 1.2, 0.55));
  tube(0.20, 0.2, V(-1.75, 0.8, 0.9), V(inlet, 0.8, 0.9));
  // pump
  mesh(new THREE.CylinderGeometry(0.27, 0.3, 0.42, 28), matte, 1.66, 0.86, 0.0);
  mesh(new THREE.TorusGeometry(0.2, 0.018, 8, 24), chrome, 1.66, 1.08, 0.0).rotation.x = Math.PI / 2;

  // ---- desk: keyboard and mouse -------------------------------------------------
  const desk = new THREE.Group(); desk.position.set(-0.1, 0, 2.75); desk.scale.setScalar(0.86); root.add(desk);
  box(4.75, 0.09, 1.5, metal, 0, 0.09, 0, desk, 0.04);
  const underglow = [], caps = [];
  for (let row = 0; row < 6; row++) for (let col = 0; col < 22; col++) {
    if ((row === 0 && (col === 1 || col === 18)) || (col === 14 || col === 18) || (row === 4 && col > 14 && col < 18 && col !== 16)) continue;
    const space = row === 5 && col > 3 && col < 10;
    if (space && col !== 4) continue;
    const w = space ? 1.13 : 0.155, x = -2.12 + col * 0.197 + (space ? 0.49 : 0), z = -0.52 + row * 0.205 + (row ? 0.03 : 0);
    caps.push({ x, z, w });
  }
  for (let i = 0; i < 8; i++) underglow.push(glow(new THREE.PlaneGeometry(0.57, 1.32).rotateX(-Math.PI / 2), 'keyboard', i * 0.03, { x: -2.0 + i * 0.571, y: 0.137, gain: 0.95, parent: desk }));
  mesh(mergeGeometries(caps.map(k => new RoundedBoxGeometry(k.w, 0.05, 0.165, 1, 0.015).translate(k.x, 0.172, k.z))), matte, 0, 0, 0, desk);
  hit(4.8, 0.25, 1.55, 'keyboard', 0, 0.12, 0, desk);
  const mouse = new THREE.Group(); mouse.position.set(3.1, 0.02, 0.05); mouse.rotation.y = 0.06; desk.add(mouse);
  mesh(new THREE.SphereGeometry(0.5, 32, 18, 0, Math.PI * 2, 0, Math.PI / 2).scale(0.66, 0.68, 1.22), matte, 0, 0, 0, mouse);
  glow(new THREE.TorusGeometry(0.1, 0.022, 8, 24, 4.6).rotateX(-Math.PI / 2 + 0.55), 'mouse', 0, { y: 0.305, z: 0.32, gain: 1.8, parent: mouse });
  glow(new THREE.BoxGeometry(0.03, 0.02, 0.2), 'mouse', 0.05, { x: -0.2, y: 0.275, z: -0.12, gain: 1.8, parent: mouse });
  hit(0.75, 0.45, 1.3, 'mouse', 0, 0.2, 0, mouse);

  // Coloured light spilling from the parts
  const lights = [
    ['loop', V(1.5, 2.4, 0.3), 3], ['loop', V(2.9, 2.2, 0.4), 2.5], ['top', V(-0.3, 3.95, 0.2), 2.2], ['bottom', V(-0.3, 0.9, 0.2), 2.2],
    ['aorus', V(-1.6, 3.4, 0.3), 1.2], ['ram', V(0.05, 3.3, 0.3), 1.5], ['keyboard', V(0, 1.1, 2.7), 0.8],
  ].map(([part, at, power]) => {
    const light = new THREE.PointLight(0, power, 5, 1.8);
    light.position.copy(at); root.add(light);
    return { part, light, power };
  });

  root.traverse(o => { o.matrixAutoUpdate = false; o.updateMatrix(); });
  for (const s of spinners) s.matrixAutoUpdate = true;
  return { root, glows, spinners, pickables, lights };
}

function frameGeometry() {
  const s = new THREE.Shape(); const a = 0.59, c = 0.09;
  s.moveTo(-a + c, -a); s.lineTo(a - c, -a); s.lineTo(a, -a + c); s.lineTo(a, a - c); s.lineTo(a - c, a); s.lineTo(-a + c, a); s.lineTo(-a, a - c); s.lineTo(-a, -a + c); s.closePath();
  s.holes.push(new THREE.Path().absarc(0, 0, 0.545, 0, Math.PI * 2, true));
  return new THREE.ExtrudeGeometry(s, { depth: 0.22, bevelEnabled: false, curveSegments: 28 }).translate(0, 0, -0.11);
}
function edgeBar() {        // the bent "wing" line of an SL fan
  const s = new THREE.Shape([[-0.58, -0.11], [-0.4, 0.02], [0.4, 0.02], [0.58, -0.11], [0.58, -0.075], [0.41, 0.06], [-0.41, 0.06], [-0.58, -0.075]].map(p => new THREE.Vector2(...p)));
  return new THREE.ExtrudeGeometry(s, { depth: 0.012, bevelEnabled: false });
}
function bladeGeometry() {
  const one = new THREE.Shape(); one.moveTo(0.16, -0.05); one.quadraticCurveTo(0.36, -0.2, 0.53, -0.08); one.quadraticCurveTo(0.55, 0.05, 0.5, 0.16); one.quadraticCurveTo(0.33, 0.02, 0.16, 0.1); one.closePath();
  const list = [];
  for (let i = 0; i < 9; i++) list.push(new THREE.ShapeGeometry(one, 6).rotateX(0.35).rotateZ(i * Math.PI * 2 / 9));
  return mergeGeometries(list);
}
function chamfered(w, h, c, depth) {
  const x = w / 2, y = h / 2;
  const s = new THREE.Shape([[-x + c, -y], [x, -y], [x, y - c], [x - c, y], [-x, y], [-x, -y + c]].map(p => new THREE.Vector2(...p)));
  return new THREE.ExtrudeGeometry(s, { depth, bevelEnabled: true, bevelSize: 0.012, bevelThickness: 0.012, bevelSegments: 1 });
}
function channelShapes() {  // the milled water channels on the reservoir plate
  const poly = pts => new THREE.Shape(pts.map(p => new THREE.Vector2(...p)));
  return [
    poly([[-0.72, 1.3], [-0.6, 1.42], [-0.44, 1.42], [-0.36, 1.3], [-0.36, 0.98], [-0.12, 0.74], [-0.12, 0.42], [-0.24, 0.32], [-0.38, 0.42], [-0.38, 0.6], [-0.6, 0.82], [-0.72, 0.96]]),
    poly([[-0.72, 0.28], [-0.62, 0.36], [-0.5, 0.36], [-0.42, 0.28], [-0.42, -0.34], [-0.52, -0.44], [-0.64, -0.44], [-0.72, -0.34]]),
    poly([[-0.3, 0.14], [-0.2, 0.2], [-0.1, 0.12], [-0.1, -0.4], [-0.4, -0.72], [-0.4, -1.42], [-0.5, -1.52], [-0.64, -1.52], [-0.72, -1.42], [-0.72, -0.72], [-0.6, -0.56], [-0.3, -0.26]]),
  ];
}
const channelGeometry = () => new THREE.ShapeGeometry(channelShapes());

/** Letters made of strokes, so no font file is needed. */
function textPlate(text) {
  const strokes = {
    A: [[0, 0, .5, 1], [.5, 1, 1, 0], [.2, .38, .8, .38]], O: [[0, 0, 0, 1], [0, 1, 1, 1], [1, 1, 1, 0], [1, 0, 0, 0]],
    R: [[0, 0, 0, 1], [0, 1, 1, 1], [1, 1, 1, .5], [1, .5, 0, .5], [.4, .5, 1, 0]], U: [[0, 1, 0, 0], [0, 0, 1, 0], [1, 0, 1, 1]],
    S: [[1, 1, 0, 1], [0, 1, 0, .5], [0, .5, 1, .5], [1, .5, 1, 0], [1, 0, 0, 0]],
  };
  const list = [], w = 0.066, h = 0.1, gap = 0.028, total = text.length * (w + gap) - gap;
  [...text].forEach((c, i) => {
    for (const [x1, y1, x2, y2] of strokes[c]) {
      const dx = (x2 - x1) * w, dy = (y2 - y1) * h;
      list.push(new THREE.BoxGeometry(Math.hypot(dx, dy) + 0.012, 0.014, 0.01).rotateZ(Math.atan2(dy, dx))
        .translate(-total / 2 + i * (w + gap) + (x1 + x2) / 2 * w, (y1 + y2) / 2 * h - h / 2, 0));
    }
  });
  return mergeGeometries(list);
}
