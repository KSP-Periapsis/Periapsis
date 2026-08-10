# Periapsis — Unity 6 presentation host

## Unity version

**Unity 6.0 (6000.0.35f1)** — recorded in `ProjectSettings/ProjectVersion.txt`.
Upgrades are deliberate (ADR-003).

## Opening the project

1. Run the plugin sync (see below).
2. Open `unity/` folder in Unity Hub → Unity 6.0 LTS.
3. Open the `FreePlay` scene (or create one with the scripts below).

## Sync plugins

The sim and data DLLs are built from source and copied into the Unity project
as precompiled plugins. No Unity Editor required for the build step.

```powershell
# From repo root
powershell -File unity/sync-plugins.ps1
```

```bash
# Linux / macOS
bash unity/sync-plugins.sh
```

Output: `unity/Assets/Periapsis/Plugins/Periapsis.Data.dll` + `Periapsis.Sim.dll`.

## Scene setup

Attach these MonoBehaviours to a GameObject (e.g. an empty "SimHost"):

| Component | Role |
|---|---|
| `DemoFreePlayHost` | Bootstrap: creates `DemoFreePlaySession`, steps sim each frame |
| `PlaceholderRenderer` | Reads `RenderFrameSnapshot`, draws spheres/cubes |
| `DebugOverlay` | Optional on-screen UT / body / vessel count |

Camera: attach `CameraFollow` to the Main Camera for orbit controls.

## Scale policy

Sim operates in metres (float64 world positions). Unity display is float32.

- **Vessels:** 1:1 metre-to-Unity-unit. Camera-local positions are small
  (origin follows primary vessel), so float32 precision is fine.
- **Bodies:** raw radii are huge (e.g. 600 km planet). Display applies
  `log10(1 + radius * displayScale) * 10` with a minimum floor. This keeps
  planets visible without filling the screen. Adjust
  `bodyRadiusDisplayScale` and `minBodyDisplayRadius` on `DemoFreePlayHost`.

## ADR-002 boundary

- `sim/` and `data/` contain **zero** `UnityEngine` types.
- Unity scripts live under `unity/Assets/Periapsis/Scripts/` and may reference
  `UnityEngine` + the Periapsis DLLs.
- `dotnet test Periapsis.sln` does not require the Unity Editor.

## Scope

**Demo free-play only.** No reference-install load (U4), no path picker UI (U3),
no stock parts/textures. See `NEXT.md` for the roadmap.
