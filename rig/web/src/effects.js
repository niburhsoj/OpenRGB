// Same formulas as RigLights/Effects.cs. Change both together.
const TAU = Math.PI * 2;
const clamp = v => Math.min(1, Math.max(0, v));
const fract = v => v - Math.floor(v);
const hue = (h, o) => clamp(Math.abs(fract(h + o) * 6 - 3) - 1);

export const EFFECTS = [
  { id: 'solid', name: 'Solid' },
  { id: 'breathe', name: 'Breathe' },
  { id: 'flow', name: 'Flow' },
  { id: 'rainbow', name: 'Rainbow' },
  { id: 'ember', name: 'Ember' },
];

export const now = () => (Date.now() / 1000) % 86400;

/** Writes 0..1 r,g,b into out. */
export function evaluate(effect, rgb, pos, t, speed, brightness, out) {
  let r = (rgb >> 16 & 255) / 255, g = (rgb >> 8 & 255) / 255, b = (rgb & 255) / 255;
  const s = 0.05 + speed * 0.75;
  let k = 1;
  if (effect === 'breathe') k = 0.12 + 0.88 * Math.pow(0.5 + 0.5 * Math.cos(t * s * TAU), 1.6);
  else if (effect === 'flow') k = 0.10 + 0.90 * Math.pow(0.5 + 0.5 * Math.cos((t * s - pos) * TAU), 3);
  else if (effect === 'rainbow') {
    const h = fract(pos - t * s * 0.5);
    r = hue(h, 0); g = hue(h, 2 / 3); b = hue(h, 1 / 3);
  } else if (effect === 'ember') {
    const n = 0.5 + 0.25 * Math.sin(t * s * 9 + pos * 41) + 0.25 * Math.sin(t * s * 15.7 + pos * 97);
    k = 0.25 + 0.75 * n * n;
  }
  k *= brightness;
  out[0] = clamp(r * k); out[1] = clamp(g * k); out[2] = clamp(b * k);
  return out;
}
