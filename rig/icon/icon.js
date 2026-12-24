// The Rig Lights icon: a fan whose blades are the light. Drawn on a 256 grid.
// 40 px and up sit on a dark glass tile; smaller sizes are the bare fan, so it stays clear in the tray.
const P = (r, a) => [128 + r * Math.cos(a * Math.PI / 180), 128 + r * Math.sin(a * Math.PI / 180)].map(v => v.toFixed(2)).join(' ');

const STOPS = [[0, [255, 46, 99]], [.17, [255, 122, 41]], [.33, [255, 205, 56]], [.5, [43, 224, 140]], [.67, [30, 184, 255]], [.83, [124, 92, 255]], [1, [255, 46, 99]]];
function hue(t) {
  const i = STOPS.findIndex(s => t <= s[0]) || 1, [a, A] = STOPS[i - 1], [b, B] = STOPS[i], k = (t - a) / (b - a);
  return `rgb(${A.map((v, j) => Math.round(v + (B[j] - v) * k)).join(',')})`;
}

function wheel() {
  let s = '';
  for (let i = 0; i < 180; i++) s += `<path d="M128 128L${P(200, i * 2 - 90)}L${P(200, i * 2 - 87.2)}Z" fill="${hue(i / 180)}"/>`;
  return s;
}

// Swept blades with an even gap between them. Each blade is traced out along one side and back along the other;
// near the rim the sides pull in to round the corners (a big one where the blade leads, a small one where it trails).
function fan({ n, hub, rim, sweep, gap, lead, trail }) {
  const DEG = 180 / Math.PI, pitch = 360 / n;
  const inset = (r, c) => r > rim - c ? c - Math.sqrt(Math.max(0, c * c - (r - rim + c) ** 2)) : 0;
  let s = '';
  for (let i = 0; i < n; i++) {
    const near = [], far = [];
    for (let j = 0; j <= 80; j++) {
      const t = 1 - (1 - j / 80) ** 2, r = hub + (rim - hub) * t;  // finer steps at the rim
      const a = i * pitch - 90 - sweep / 2 + sweep * t ** 1.3;
      near.push(P(r, a + (gap / 2 + inset(r, trail)) / r * DEG));
      far.push(P(r, a + pitch - (gap / 2 + inset(r, lead)) / r * DEG));
    }
    s += `<path d="M${near.join('L')}A${rim} ${rim} 0 0 1 ${far.reverse().join('L')}Z" fill="#fff"/>`;
  }
  return s;
}

const TILE = 'M128 6C218 6 250 38 250 128S218 250 128 250 6 218 6 128 38 6 128 6Z';

function icon(px) {
  const tiny = px <= 20, bare = px < 40, id = 'i' + px;
  const shape = tiny ? { n: 4, hub: 20, rim: 124, sweep: 62, gap: 26, lead: 34, trail: 8 }
    : bare ? { n: 5, hub: 22, rim: 122, sweep: 66, gap: 18, lead: 34, trail: 9 }
    : { n: 5, hub: 24, rim: px < 64 ? 98 : 94, sweep: 66, gap: px < 64 ? 14 : 10, lead: 28, trail: 9 };
  const lit = `<g mask="url(#${id}m)">${wheel()}</g>`;
  const defs = `<defs>
    <mask id="${id}m" maskUnits="userSpaceOnUse" x="0" y="0" width="256" height="256">${fan(shape)}</mask>
    <filter id="${id}g" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="13"/></filter>
    <radialGradient id="${id}h" gradientUnits="userSpaceOnUse" cx="128" cy="128" r="90"><stop offset="0" stop-color="#fff" stop-opacity=".75"/><stop offset=".55" stop-color="#fff" stop-opacity=".08"/><stop offset="1" stop-color="#fff" stop-opacity="0"/></radialGradient>
    <linearGradient id="${id}t" x1="0" y1="0" x2=".6" y2="1"><stop offset="0" stop-color="#2d3042"/><stop offset="1" stop-color="#0a0a11"/></linearGradient>
    <linearGradient id="${id}e" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#fff" stop-opacity=".36"/><stop offset=".45" stop-color="#fff" stop-opacity=".06"/><stop offset="1" stop-color="#fff" stop-opacity=".12"/></linearGradient>
  </defs>`;
  const hub = `<circle cx="128" cy="128" r="${tiny ? 27 : bare ? 22 : 17}" fill="#fff"/>`;
  const body = bare ? lit + hub
    : `<path d="${TILE}" fill="url(#${id}t)"/><path d="${TILE}" fill="none" stroke="url(#${id}e)" stroke-width="3"/>
       <g filter="url(#${id}g)" opacity=".8">${lit}</g>${lit}<g mask="url(#${id}m)"><circle cx="128" cy="128" r="90" fill="url(#${id}h)"/></g>${hub}`;
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="100%" height="100%">${defs}${body}</svg>`;
}
