// Checks that the page's effect maths matches the values the app's tests use.
import { readFileSync } from 'fs';
import { evaluate } from './src/effects.js';
import { PARTS } from './src/parts.js';

let failed = 0;
const cases = JSON.parse(readFileSync(new URL('../effects-cases.json', import.meta.url)));
for (const c of cases) {
  const got = evaluate(c.effect, parseInt(c.rgb, 16), c.pos, c.t, c.speed, c.brightness, [0, 0, 0]).map(v => Math.round(v * 255));
  if (got.some((v, i) => Math.abs(v - c.expect[i]) > 1)) { failed++; console.error('MISMATCH', c, got); }
}
const rig = readFileSync(new URL('../RigLights/Rig.cs', import.meta.url), 'utf8');
for (const p of PARTS) {
  const m = new RegExp(`new\\("${p.id}", ([0-9.]+)`).exec(rig);
  if (!m || +m[1] !== p.phase) { failed++; console.error('PART MISMATCH', p.id, m?.[1], p.phase); }
}
console.log(failed ? `${failed} failed` : `${cases.length} effect cases and ${PARTS.length} parts match`);
process.exit(failed ? 1 : 0);
