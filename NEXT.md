# NEXT.md — Textured Parts in FreePlay Scene

## Goal

Display actual textured part models (from reference install) in the FreePlay scene instead of placeholder cyan cubes.

## Current State

- `PartLoader` + `PartRegistry` can load textured parts from install
- `PlaceholderRenderer` creates cyan cubes for vessels
- `DemoFreePlaySession` loads craft but passes `partNames: null` to `AddVessel()`
- `RenderVesselSnapshot` has no part information
- DemoFreePlay scene lacks `ContentRootService` and `PartRegistry`

## Scope

### In scope
- Pass part names from craft to sim world
- Expose part names in `RenderVesselSnapshot`
- Create `PartVesselRenderer` that loads and displays parts
- Add required services to DemoFreePlay scene

### Out of scope
- Multi-part vessel assembly (show root part only for now)
- Part positioning relative to each other (attachments/joints)
- Physics, controls, animation
- Body rendering changes (keep placeholder spheres)

## Architecture

### Data flow
```
CraftDocument → CraftAssembly.Parts[].PartName
    ↓
DemoFreePlaySession.Create() → world.AddVessel(vessel, inventory, partNames)
    ↓
WorldVessel.PartNames (already exists)
    ↓
SimPresentationAdapter.Capture() → RenderVesselSnapshot.PartNames
    ↓
PartVesselRenderer.LateUpdate() → PartRegistry.LoadPart(rootPartName)
    ↓
Position/rotate part GameObject at vessel pose
```

### Root part selection
- `CraftAssembly.Parts[0]` is the root (document order)
- For now: display only the root part at vessel position
- Future: display all parts with relative positioning

## Tasks

### Task A: Pass part names in DemoFreePlaySession
Modify `sim/Presentation/DemoFreePlaySession.cs`:
- After `CraftAssembly.Build()`, extract part names: `var partNames = assembly.Parts.Select(p => p.PartName).ToList();`
- Pass to `world.AddVessel(spawn.Vessel, spawn.Inventory, partNames, sit: null);`
- Handle fallback probe case (no part names)

### Task B: Add PartNames to RenderVesselSnapshot
Modify `sim/Presentation/RenderFrameSnapshot.cs`:
- Add `PartNames` property (IReadOnlyList<string>?) to `RenderVesselSnapshot`
- Update constructor to accept partNames parameter

Modify `sim/Presentation/SimPresentationAdapter.cs`:
- In `Capture()`, pass `entry.PartNames` to `RenderVesselSnapshot` constructor

### Task C: Create PartVesselRenderer
Create `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs`:
- `[RequireComponent(typeof(DemoFreePlayHost))]`
- In `LateUpdate()`:
  - Read `_host.LastFrame`
  - For each vessel in `frame.Vessels`:
    - Get root part name: `vessel.PartNames?[0]`
    - If null/empty, skip (or fallback to placeholder)
    - Call `PartRegistry.Instance.LoadPart(rootPartName)`
    - Position part GameObject at `vessel.CameraLocalPosition`
    - Rotate according to `vessel.CameraLocalForward` and `CameraLocalUp`
- Handle part lifecycle (destroy when vessel removed)
- Fallback to cyan cube if part not found or PartRegistry unavailable

### Task D: Scene setup
The DemoFreePlay scene needs `ContentRootService` and `PartRegistry` GameObjects.

**Option 1:** Add them to the scene manually in Unity Editor (document in README)
**Option 2:** Create a bootstrap script that ensures they exist

For now: document the requirement. The scene is built by `SceneBuilder.cs` — check if it can be added there.

Check `unity/Assets/Periapsis/Scripts/SceneBuilder.cs` or similar scene setup code. If scenes are built programmatically, add the services there. Otherwise, document the manual setup.

### Task E: Documentation
Update `unity/README.md`:
- Add "Textured parts in FreePlay" section
- Document the data flow (craft → sim → renderer)
- Note limitation: root part only, no multi-part assembly
- Document scene requirements (ContentRootService, PartRegistry)

Update `STATUS.md`:
- Mark textured parts in FreePlay complete
- Update test counts

## Acceptance Criteria

```powershell
# All existing tests pass
dotnet test Periapsis.sln

# Plugins sync works
powershell -File unity/sync-plugins.ps1

# Headless still works
dotnet run --project tools/Headless -- --demo-only --steps 2 --dt 1 --no-status
```

Manual testing (requires Unity Editor + reference install):
1. Open DemoFreePlay scene
2. Ensure ContentRootService and PartRegistry exist in scene
3. Set install path via PathPicker or SettingsUI
4. Press Play → verify textured part model appears (not cyan cube)
5. Part should move with vessel (orbit around body)
6. Part should be oriented forward along velocity vector

## Commit Policy

Commit + push once at the end (all tasks done, acceptance green).

## Notes

- Root part only for now — multi-part assembly is a separate brief
- Part positioning is at vessel center — no attachment offsets yet
- If install path not set or part not found, fallback to cyan cube
- DDS textures still not supported (pink fallback from previous work)
- This is visual only — no physics, controls, or animation
