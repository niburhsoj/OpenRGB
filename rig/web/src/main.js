import { createScene } from './scene.js';
import { EFFECTS } from './effects.js';
import { PARTS, PART } from './parts.js';

const $ = id => document.getElementById(id);
const host = window.chrome?.webview;
const send = message => host?.postMessage(message);

const SWATCHES = [['Red', '#ff0000'], ['Orange', '#ff5a00'], ['Yellow', '#ffc800'], ['Green', '#00ff00'], ['Cyan', '#00ffff'], ['Blue', '#0000ff'], ['Magenta', '#ff00ff'], ['White', '#ffffff']];
let look = { effect: 'solid', speed: 0.4, brightness: 1, night: false, colors: {} };
let saved = [], hub = ['top', 'bottom', 'rear', 'none'];
let selected = null, hsv = [0, 1, 1];

const colorOf = id => look.colors[id] ?? '#ff0000';
const shown = PARTS.filter(p => !p.hidden);

const scene = createScene($('view'), {
  onPick: select,
  onHover: part => { $('hint').textContent = part ? PART[part].name : 'Drag to turn. Click a part to change only that part.'; },
});

// ---- state ----------------------------------------------------------------
let queued = false;
function changed() {
  scene.setLook(look);
  render();
  if (!queued) { queued = true; requestAnimationFrame(() => { queued = false; send({ type: 'look', look }); }); }
}
function select(part) {
  selected = part;
  scene.select(part);
  hsv = toHsv(colorOf(part ?? 'loop'), hsv[0]);
  $('partList').hidden = true;
  render();
}
function setColor(hex) {
  for (const p of selected ? [PART[selected]] : PARTS) look.colors[p.id] = hex;
  look.night = false;
  changed();
}

// ---- drawing the panel ------------------------------------------------------
function render() {
  const hex = colorOf(selected ?? 'loop');
  const [r, g, b] = [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16));
  const style = document.documentElement.style;
  const dark = Math.max(r, g, b) < 60;
  const plain = dark || look.effect === 'rainbow';
  style.setProperty('--accent', plain ? '#6b7186' : hex);
  style.setProperty('--accent-ink', !plain && r * 0.299 + g * 0.587 + b * 0.114 > 140 ? '#101114' : '#fff');
  $('targetName').textContent = selected ? PART[selected].name : 'Everything';
  $('night').setAttribute('aria-pressed', look.night);
  $('field').style.setProperty('--h', hsv[0]);
  $('field').firstElementChild.style.cssText = `left:${hsv[1] * 100}%;top:${(1 - hsv[2]) * 100}%;background:${hex}`;
  $('field').setAttribute('aria-valuetext', hex);
  $('hue').value = hsv[0];
  if (document.activeElement !== $('hex')) $('hex').value = hex;
  for (const el of $('swatches').children) el.setAttribute('aria-pressed', el.dataset.hex === hex);
  for (const el of $('effects').children) { const on = el.dataset.id === look.effect; el.setAttribute('aria-checked', on); el.tabIndex = on ? 0 : -1; }
  const rainbow = look.effect === 'rainbow';
  $('colorBox').hidden = rainbow; $('rainbowNote').hidden = !rainbow;
  $('speedRow').hidden = look.effect === 'solid';
  slider('brightness', look.brightness * 100); slider('speed', look.speed * 100);
}
function slider(id, value) {
  const el = $(id);
  el.value = value;
  el.style.setProperty('--v', (value - el.min) / (el.max - el.min) * 100 + '%');
  el.nextElementSibling.textContent = Math.round(value) + '%';
}
function button(text, onclick, attrs = {}) {
  const el = document.createElement('button');
  el.type = 'button'; el.textContent = text; el.onclick = onclick;
  for (const k in attrs) el.setAttribute(k, attrs[k]);
  return el;
}
function dot(color) {
  const el = document.createElement('i');
  el.className = 'dot'; el.style.setProperty('--c', color);
  return el;
}
function renderLooks() {
  $('looks').replaceChildren(...saved.map((s, i) => {
    const chip = document.createElement('span');
    const use = button(s.name, () => { look = structuredClone(s.look); hsv = toHsv(colorOf(selected ?? 'loop'), hsv[0]); changed(); });
    use.prepend(dot(s.look.colors.loop ?? '#ff0000'));
    chip.append(use, button('×', () => { saved.splice(i, 1); storeLooks(); }, { class: 'remove', 'aria-label': `Remove ${s.name}`, title: 'Remove' }));
    return chip;
  }));
}
function storeLooks() { renderLooks(); send({ type: 'saved', saved }); }

// ---- controls -----------------------------------------------------------------
$('swatches').append(...SWATCHES.map(([name, hex]) => {
  const el = button('', () => { hsv = toHsv(hex, hsv[0]); setColor(hex); }, { title: name, 'aria-label': name });
  el.dataset.hex = hex; el.style.setProperty('--c', hex);
  return el;
}));
$('effects').append(...EFFECTS.map(e => {
  const el = button(e.name, () => { look.effect = e.id; look.night = false; changed(); }, { role: 'radio' });
  el.dataset.id = e.id;
  return el;
}));
$('effects').onkeydown = e => {
  const step = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 }[e.key];
  if (!step) return;
  e.preventDefault();
  const next = $('effects').children[(EFFECTS.findIndex(x => x.id === look.effect) + step + EFFECTS.length) % EFFECTS.length];
  next.click(); next.focus();
};
$('target').onclick = () => {
  const list = $('partList');
  list.hidden = !list.hidden;
  if (list.hidden) return;
  list.replaceChildren(...[null, ...shown].map(p => {
    const el = button(p ? p.name : 'Everything', () => { select(p?.id ?? null); $('target').focus(); }, { 'aria-current': (p?.id ?? null) === selected });
    if (p) { el.prepend(dot(colorOf(p.id))); el.onpointerenter = () => scene.hover(p.id); el.onpointerleave = () => scene.hover(null); }
    return el;
  }));
};
$('night').onclick = () => { look.night = !look.night; changed(); };
$('brightness').oninput = e => { look.brightness = e.target.value / 100; look.night = false; changed(); };
$('speed').oninput = e => { look.speed = e.target.value / 100; changed(); };
$('hue').oninput = e => { hsv[0] = +e.target.value; if (hsv[1] < 0.05) hsv[1] = 1; if (hsv[2] < 0.05) hsv[2] = 1; setColor(fromHsv(hsv)); };
const pickField = e => {
  const r = $('field').getBoundingClientRect(), c = v => Math.min(1, Math.max(0, v));
  hsv[1] = c((e.clientX - r.left) / r.width); hsv[2] = 1 - c((e.clientY - r.top) / r.height);
  setColor(fromHsv(hsv));
};
$('field').onpointerdown = e => { $('field').setPointerCapture(e.pointerId); pickField(e); };
$('field').onpointermove = e => { if (e.buttons) pickField(e); };
$('field').onkeydown = e => {
  const d = { ArrowRight: [1, .05], ArrowLeft: [1, -.05], ArrowUp: [2, .05], ArrowDown: [2, -.05] }[e.key];
  if (!d) return;
  e.preventDefault();
  hsv[d[0]] = Math.min(1, Math.max(0, hsv[d[0]] + d[1]));
  setColor(fromHsv(hsv));
};
$('hex').onchange = e => {
  const m = /^#?([0-9a-f]{6})$/i.exec(e.target.value.trim());
  if (m) { const hex = '#' + m[1].toLowerCase(); hsv = toHsv(hex, hsv[0]); setColor(hex); } else e.target.value = colorOf(selected ?? 'loop');
};
$('save').onclick = () => { $('saveForm').hidden = false; $('saveName').value = ''; $('saveName').focus(); };
$('saveForm').onsubmit = e => {
  e.preventDefault();
  const name = $('saveName').value.trim();
  if (!name) return;
  const entry = { name, look: { ...structuredClone(look), night: false } };
  const same = saved.findIndex(s => s.name.toLowerCase() === name.toLowerCase());
  if (same >= 0) saved[same] = entry; else saved.push(entry);
  $('saveForm').hidden = true;
  storeLooks();
};
$('setup').onclick = () => {
  const places = [['top', 'Top fans'], ['bottom', 'Bottom fans'], ['rear', 'Rear fan'], ['none', 'Nothing plugged in']];
  $('channels').replaceChildren(...hub.map((value, i) => {
    const row = document.createElement('div'), name = document.createElement('span'), choice = document.createElement('select');
    name.textContent = `Plug ${i + 1}`;
    choice.setAttribute('aria-label', `Where are the fans on plug ${i + 1}?`);
    choice.append(...places.map(([v, t]) => new Option(t, v, false, v === value)));
    choice.onchange = () => { hub[i] = choice.value; send({ type: 'hub', hubChannels: hub }); };
    row.append(name, button('Flash', () => send({ type: 'flash', channel: i })), choice);
    return row;
  }));
  $('fans').showModal();
};
addEventListener('keydown', e => {
  if (e.key !== 'Escape' || $('fans').open) return;
  if (!$('saveForm').hidden) $('saveForm').hidden = true;
  else if (!$('partList').hidden) $('partList').hidden = true;
  else if (selected) select(null);
});

// ---- messages from the app ---------------------------------------------------------
const STATUS = {
  online: ['Connected', ''],
  starting: ['Finding your lights', 'OpenRGB is still finding your lights. This takes about 40 seconds after it opens.'],
  offline: ['Not connected', 'OpenRGB is not running, so changes will not reach the real lights. To start it, right-click the Rig Lights icon by the clock and choose Start OpenRGB.'],
};
function receive(m) {
  if (m.type === 'state') {
    look = m.look; look.colors ??= {}; saved = m.saved; hub = m.hubChannels;
    hsv = toHsv(colorOf(selected ?? 'loop'), hsv[0]);
    scene.setLook(look); render(); renderLooks();
  } else if (m.type === 'status') {
    const [text, banner] = STATUS[m.status];
    $('status').className = m.status;
    $('status').lastElementChild.textContent = text;
    $('banner').textContent = banner; $('banner').hidden = !banner;
  }
}
host?.addEventListener('message', e => receive(e.data));

// ---- color helpers -------------------------------------------------------------------
function toHsv(hex, oldHue) {
  const [r, g, b] = [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16) / 255);
  const max = Math.max(r, g, b), d = max - Math.min(r, g, b);
  const h = d === 0 ? oldHue : max === r ? (g - b) / d % 6 : max === g ? (b - r) / d + 2 : (r - g) / d + 4;
  return [d === 0 ? oldHue : (h * 60 + 360) % 360, max ? d / max : 0, max];
}
function fromHsv([h, s, v]) {
  const f = n => { const k = (n + h / 60) % 6; return Math.round((v - v * s * Math.max(0, Math.min(k, 4 - k, 1))) * 255).toString(16).padStart(2, '0'); };
  return '#' + f(5) + f(3) + f(1);
}

scene.setLook(look); render(); renderLooks(); scene.start();
window.rig = { receive, select, info: scene.info, bench: scene.bench };
if (host) send({ type: 'ready' }); else receive({ type: 'status', status: 'online' });
