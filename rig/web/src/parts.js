// Ids and phases must match Rig.Parts in RigLights/Rig.cs.
export const PARTS = [
  { id: 'loop', name: 'Reservoir and water loop', phase: 0.00 },
  { id: 'top', name: 'Top fans', phase: 0.55 },
  { id: 'bottom', name: 'Bottom fans', phase: 0.10 },
  { id: 'rear', name: 'Rear fan', phase: 0.80 },
  { id: 'aorus', name: 'AORUS cover', phase: 0.72 },
  { id: 'ram', name: 'Memory', phase: 0.60 },
  { id: 'gpu', name: 'Graphics card', phase: 0.25 },
  { id: 'chipset', name: 'Chipset', phase: 0.35 },
  { id: 'header', name: 'Extra light header', phase: 0.45, hidden: true },
  { id: 'keyboard', name: 'Keyboard', phase: 0.90 },
  { id: 'mouse', name: 'Mouse', phase: 0.95 },
];
export const PART = Object.fromEntries(PARTS.map(p => [p.id, p]));
