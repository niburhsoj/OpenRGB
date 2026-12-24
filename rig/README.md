# Rig Lights

A small Windows app that shows this PC in 3D and controls every light in it. It talks to the OpenRGB engine built from this same repository.

- Click a part to color only that part, or change everything at once
- Effects: Solid, Breathe, Flow, Rainbow, Ember
- Saved looks and a Night switch, also in the tray menu
- A steady color is sent twice and then nothing more (again when Windows sees a device change), and the 3D view only draws when something changes

## Layout

| Path | What it is |
| --- | --- |
| `RigLights/` | Windows app (.NET 8): tray icon, OpenRGB connection, effects |
| `icon/` | Drawing of the app icon; `make_icon.py` turns it into `RigLights/app.ico` |
| `web/` | 3D view and controls (three.js) |
| `RigLights.Tests/` | Tests, run against a pretend OpenRGB |
| `install/` | Install and uninstall scripts |

## Changes to OpenRGB itself

- `SwapRedGreenZones` in `OpenRGB.json` lists motherboard zones whose red and green wires are swapped. Colors are corrected as they are sent, so every app and menu is right.
- Quick Colors clears per-zone modes, so no zone is left behind.
- Profiles find RAM by position when its address changes after a power-off.
- The tray menu ignores a click that lands on Exit as the menu opens.

## Build

```
cd rig/web && npm ci && npm test && npm run build
dotnet test ../RigLights.Tests
dotnet run --project ../RigLights
```

GitHub Actions builds everything on each push to `custom`. Push a tag such as `rig-v1.0.0` to publish a release.

OpenRGB is GPL-2.0-or-later, and so is this folder. three.js is MIT.

## When something goes wrong

- The startup task runs `RigLights.exe --guard`, which opens OpenRGB and starts it again after a crash or a two minute freeze. Choosing Exit in OpenRGB ends it; "Start OpenRGB" in the Rig Lights tray menu brings it back.
- The engine opens the Lian Li hub again after it drops off USB, and sets its fan speed again (`LianLiUniHubFans` in `OpenRGB.json`).
- Rig Lights checks every 15 seconds that OpenRGB still answers, and connects again if not.
- What happened is in `%APPDATA%\RigLights\log.txt`; the engine writes its own logs to `%APPDATA%\OpenRGB\logs`.
- The Lian Li hub drops off USB when it gets a steady stream of colors, even three a second. It therefore runs moving effects itself (`HubEffects.cs`), out of step with the other lights.
