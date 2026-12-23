// Renders the rig. Draws only when something changed, and drops quality by itself if frames are slow.
import * as THREE from 'three';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import { RoomEnvironment } from 'three/examples/jsm/environments/RoomEnvironment.js';
import { EffectComposer } from 'three/examples/jsm/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/examples/jsm/postprocessing/RenderPass.js';
import { UnrealBloomPass } from 'three/examples/jsm/postprocessing/UnrealBloomPass.js';
import { OutputPass } from 'three/examples/jsm/postprocessing/OutputPass.js';
import { buildRig } from './model.js';
import { evaluate, now } from './effects.js';
import { PART } from './parts.js';

export function createScene(canvas, { onPick, onHover }) {
  const renderer = new THREE.WebGLRenderer({ canvas, antialias: true, powerPreference: 'high-performance' });
  renderer.toneMapping = THREE.NeutralToneMapping;
  renderer.toneMappingExposure = 1.0;
  const scene = new THREE.Scene();
  scene.background = new THREE.Color(0x0c0d10);
  scene.fog = new THREE.Fog(0x0c0d10, 14, 26);
  const pmrem = new THREE.PMREMGenerator(renderer);
  scene.environment = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;
  scene.environmentIntensity = 0.5;
  pmrem.dispose();

  const camera = new THREE.PerspectiveCamera(32, 1, 0.5, 60);
  const controls = new OrbitControls(camera, canvas);
  controls.enableDamping = true; controls.dampingFactor = 0.08; controls.enablePan = false;
  controls.minDistance = 6; controls.maxDistance = 17; controls.maxPolarAngle = 1.54; controls.minPolarAngle = 0.35;
  controls.target.set(0.25, 1.8, 0.75);
  camera.position.set(7.9, 5.0, 10.6);

  const floor = new THREE.Mesh(new THREE.CircleGeometry(14, 64).rotateX(-Math.PI / 2), new THREE.MeshStandardMaterial({ color: 0x0e0f12, roughness: 0.5, metalness: 0.2, envMapIntensity: 0.4 }));
  scene.add(floor);
  const key = new THREE.DirectionalLight(0xdfe6ff, 1.1); key.position.set(4, 9, 6); scene.add(key);
  const rig = buildRig();
  scene.add(rig.root);

  const composer = new EffectComposer(renderer, new THREE.WebGLRenderTarget(1, 1, { type: THREE.HalfFloatType, samples: 4 }));
  composer.addPass(new RenderPass(scene, camera));
  const bloom = new UnrealBloomPass(new THREE.Vector2(1, 1), 0.3, 0.5, 0.34);
  composer.addPass(bloom);
  composer.addPass(new OutputPass());

  let look = null, selected = null, hovered = null, dirty = 3, running = false, last = 0, quality = 0;
  const rgb = [0, 0, 0], colors = {};
  /** Eyes see green as far brighter than red or blue. Even that out so every color glows alike. */
  const even = c => {
    const lum = 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b, peak = Math.max(c.r, c.g, c.b);
    return peak ? Math.min(1.35, 0.47 / Math.sqrt(lum / peak)) : 1;
  };

  function paint(t) {
    const night = look.night;
    for (const g of rig.glows) {
      const part = PART[g.part];
      if (night) rgb[0] = rgb[1] = rgb[2] = 0;
      else evaluate(look.effect, colors[g.part], part.phase + g.offset, t, look.speed, look.brightness, rgb);
      const focus = selected && selected !== g.part ? 0.3 : hovered === g.part ? 1.25 : 1;
      const target = g.emissive ? g.material.emissive : g.material.color;
      target.setRGB(rgb[0], rgb[1], rgb[2], THREE.SRGBColorSpace);
      target.multiplyScalar(g.gain * focus * even(target));
      if (!g.emissive) { target.r += 0.012; target.g += 0.012; target.b += 0.014; }        // unlit plastic is not pure black
    }
    for (const l of rig.lights) {
      if (night) { l.light.intensity = 0; continue; }
      evaluate(look.effect, colors[l.part], PART[l.part].phase, t, look.speed, look.brightness, rgb);
      l.light.color.setRGB(rgb[0], rgb[1], rgb[2], THREE.SRGBColorSpace);
      l.light.intensity = l.power * even(l.light.color) * (selected && selected !== l.part ? 0.3 : 1);
    }
  }

  // If frames are slow, try one step less quality. If that does not help, the screen itself is
  // the limit (Remote Desktop shows about 30 frames a second), so put the quality back.
  let settled = false, before = 0, sum = 0, count = 0, skip = 20;
  function tune(ms) {
    if (settled || ms > 250 || skip-- > 0) return;
    sum += ms;
    if (++count < 40) return;
    const average = sum / count;
    sum = count = 0;
    if (before && average > before * 0.85) { quality--; settled = true; resize(); return; }
    if (average < 22 || quality === 3) { settled = true; return; }
    before = average; quality++; skip = 10; resize();
  }

  function frame(time) {
    if (!running) return;
    requestAnimationFrame(frame);
    const dt = Math.min(0.1, (time - last) / 1000);
    const moved = controls.update();
    const animated = look && !look.night && look.effect !== 'solid';
    if (moved) dirty = Math.max(dirty, 2);
    if (!look || (!animated && !dirty)) { last = time; return; }
    if (last && animated) tune(time - last);
    last = time;
    if (dirty) dirty--;
    if (animated || moved) for (const s of rig.spinners) s.rotation.z -= dt * 5;
    paint(now());
    if (quality < 2) composer.render(dt); else renderer.render(scene, camera);
  }

  function resize() {
    const w = canvas.clientWidth, h = canvas.clientHeight;
    if (!w || !h) return;
    const ratio = Math.min(devicePixelRatio, [1.75, 1.25, 1.25, 0.8][quality]);
    renderer.setPixelRatio(ratio); renderer.setSize(w, h, false);
    composer.setPixelRatio(ratio); composer.setSize(w, h);
    camera.aspect = w / h;
    camera.fov = w / h < 1 ? 46 : 32;
    camera.updateProjectionMatrix();
    dirty = 3;
  }
  new ResizeObserver(resize).observe(canvas);

  const ray = new THREE.Raycaster(), pointer = new THREE.Vector2();
  const partAt = e => {
    const r = canvas.getBoundingClientRect();
    pointer.set((e.clientX - r.left) / r.width * 2 - 1, 1 - (e.clientY - r.top) / r.height * 2);
    ray.setFromCamera(pointer, camera);
    return ray.intersectObjects(rig.pickables, false)[0]?.object.userData.part ?? null;
  };
  let down = null, hoverPending = null;
  canvas.addEventListener('pointerdown', e => { down = [e.clientX, e.clientY]; });
  canvas.addEventListener('pointerup', e => {
    if (down && Math.hypot(e.clientX - down[0], e.clientY - down[1]) < 5) onPick(partAt(e));
    down = null;
  });
  const setHover = part => { if (part !== hovered) { hovered = part; dirty = 2; canvas.style.cursor = part ? 'pointer' : 'grab'; onHover(part); } };
  canvas.addEventListener('pointermove', e => {
    if (e.buttons) return;
    if (!hoverPending) requestAnimationFrame(() => { setHover(partAt(hoverPending)); hoverPending = null; });
    hoverPending = e;
  });
  canvas.addEventListener('pointerleave', () => setHover(null));

  canvas.addEventListener('webglcontextrestored', () => { dirty = 3; });     // after a graphics driver reset
  const start = () => { if (!running) { running = true; last = 0; dirty = 3; requestAnimationFrame(frame); } };
  document.addEventListener('visibilitychange', () => { if (document.hidden) running = false; else start(); });

  return {
    start,
    setLook(next) {
      look = next;
      for (const id in PART) colors[id] = parseInt((next.colors[id] ?? '#ff0000').slice(1), 16);
      dirty = 3;
    },
    select(part) { selected = part; dirty = 3; },
    hover: setHover,
    /** Average ms to draw one frame, waiting for the graphics card each time. */
    bench(frames = 60) {
      const gl = renderer.getContext(), pixel = new Uint8Array(4);
      const draw = () => { paint(now()); composer.render(0.016); gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, pixel); };
      draw(); draw();
      const start = performance.now();
      for (let i = 0; i < frames; i++) draw();
      const ext = gl.getExtension('WEBGL_debug_renderer_info');
      return { ms: +((performance.now() - start) / frames).toFixed(2), gpu: ext && gl.getParameter(ext.UNMASKED_RENDERER_WEBGL), size: [canvas.width, canvas.height] };
    },
    info: () => ({ calls: renderer.info.render.calls, triangles: renderer.info.render.triangles, quality }),
  };
}
