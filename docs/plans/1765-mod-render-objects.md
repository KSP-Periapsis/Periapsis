# Plan 1765: mod render objects (the KAS cable drawn between the two craft)

**Status:** done on branch `mod-kas-9` (owner's request, 2026-11-18, follows `1762`). Not yet on `experimental-native-modssupport`.

## Goal

Plan 1762 linked a KAS winch to a cable port on a second craft, and the flight held the link, but no cable was drawn. Its gap: KAS's pipe and cable
renderers build their geometry through the stand-ins, and the head draws parts from its own models, never from the stand-in meshes. This plan carries
what a mod's own code draws to the head, generically (ADR-019: no mod name in the core), and fixes the three `FlightGlobals.getGeeForceAtPosition`
exceptions KAS raised on a break.

## How KAS draws the cable (from its DLL's references, `docs/analysis-tools/modsigs`)

- `KASRendererPipe`, `KASRendererBezierPipe`, `KASRendererTelescopicPipe` (`AbstractPipeRenderer`) implement `KASAPIv2.ILinkRenderer`
  (`StartRenderer(Transform, Transform)`, `GetMeshByName`, `colorOverride`).
- The meshes are made by `KSPDev.ModelUtils.Meshes.CreateCylinder(float, float, Material, Transform, PrimitiveCollider)` and
  `Meshes.CreatePrimitive(PrimitiveType, Vector3, Material, Transform)`: a Unity primitive (a cylinder of diameter 1 and height 2) parented to a
  transform, then scaled and turned to span the two ends. Materials: `Material.color`, `SetTexture`, `EnableKeyword`.
- So the cable is a set of primitive objects with `MeshFilter` + `MeshRenderer`, whose transforms move every step. The stand-in primitive had no
  shape (`GameObject.CreatePrimitive` made an empty mesh), so nothing could be drawn from it.

## What was built

- **Primitive shapes** (`modhost/Stubs/UnityEngine.CoreModule/PrimitiveMeshes.cs`): cube (side 1), cylinder (diameter 1, height 2, centred, 16
  sides), sphere (diameter 1, 12 by 8). `GameObject.CreatePrimitive` gives its `MeshFilter` the shape. Capsule, plane and quad stay empty [H].
- **Renderer registry and line points** (`Rendering.cs`): every `Renderer` registers itself; `Renderer.PeriapsisHolding` lists the enabled mesh and
  line renderers on active objects and drops destroyed ones. `LineRenderer` keeps its points (`SetPosition`, `SetPositions`, `GetPosition`, `positionCount`).
- **Generic channel** (sim contract, `sim/World/ExternalModules.cs`): `IExternalModuleProvider.RenderObjects()` returns `ExternalRenderObject` records
  (vessel key, active flag, owner part id, object id, line or mesh, points or vertices in the owner part's frame, triangles, widths, colour). Default empty.
- **Provider** (`modhost/Runtime/NativeModuleProvider.cs`, `RenderObjects()`): read once per step (`_rendersDirty`, set beside `_cloudsDirty`). For each
  object it computes its frame in the owner part's frame (origin and three axes, as the particle channel does) and its vertices or points. A record is
  rebuilt only when its numbers, arrays or owner change; the list is returned as the same object when nothing was added, removed or changed
  (`RenderRecomputes` counts the rebuilds).
- **Head** (`godot/Scripts/ModRenderNodes.cs`, wired in `Boot.cs` beside `ModParticleNodes`): one `MeshInstance3D` per object under the owning part's
  holder, an `ArrayMesh` built when the head gets a new record for it (`Builds`), normals from the faces, a flat colour material per colour, culling
  off. A line is drawn as a six-sided tube of its half widths. A frame with an unchanged list costs one reference compare.
- **Getting the gravity call** (`modhost/Stubs/Assembly-CSharp/IvaAndFlightInfo.cs`): `FlightGlobals.getGeeForceAtPosition(Vector3d, CelestialBody)`, the
  two-argument form KAS calls (`modsigs` on `KAS.dll`: `getGeeForceAtPosition(Vector3d, CelestialBody)`). The one-argument form is kept.
- **Harness** (`godot/Scripts/Harness/Flight/KasCableCheck.cs`): after the link the log lists the render objects (count, recomputes, owner part,
  point or triangle count, box, colour); the head's build and draw counts are logged at 3 s and 4 s, so an unchanged second must build nothing.
- **Tests**: `modhost/Tests/RenderObjectStandInTests.cs` (4 facts: cylinder and cube shapes, renderer held while active and not when set off, line
  points kept). No install needed.

## Outcome

- **The cable is drawn.** `-harness kas-cable -mods KAS -site pad` with `PERIAPSIS_MODHOST_NATIVE=1 PERIAPSIS_MODHOST_NATIVE_MODS=KAS`,
  `PERIAPSIS_SITE_CLOSE=cable` (the picture framed on the winch craft, 9 m off its side, 3.5 m up; the flight camera was not framing it) and
  `-sun-elevation 80`: `kas-cable.png` (kept at `C:\tmp\kas9-shots\kas-cable.png`) shows the winch craft and the port craft four metres apart with the
  cable between them, a thin light tube of about two to three pixels. The log: `render objects 4`, all four in the controlled craft's and the port's
  part frames (three objects on `KAS_W1_101` active, one on `KAS_JS1_201` inactive); the link (`LinkToTarget` True, one session link).
- **Head work:** the picture's objects are drawn from the provider's records only (`harness-kas-cable.json` and the log carry the counts).
- **No-change cost: not met in this scene.** Over the second before the picture the provider recomputed 28 → 58 times and the head built 28 → 58
  meshes (3 per step): the KAS cable's objects move every step (the rope is a live physics object). A 1 mm tolerance (`NumbersWithin`) was added
  and did not change the count, so the motion is more than 1 mm a step. A frame with an unchanged list costs one reference compare (the code path),
  but no static measurement was made, because the link never sat still. A still link is the case the owner asked to measure; it is not measured here.
- **Gravity call:** `getGeeForceAtPosition(Vector3d, CelestialBody)` added. The install-backed `KasFromDllTests` (copy `C:\tmp\kas9-install`,
  KAS 1.12) passes 5 of 5; the count of the three break-time exceptions was not re-read in the final run (the break is in the test, not the harness).
- **Tests:** quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, no `PERIAPSIS_MOD_CORPUS`): `Data.Tests` 1313 passed,
  `Sim.Tests` 6186 passed and 1 skipped, `ModHost.Native.Tests` 83 passed (`RenderObjectStandInTests` 4 of them); 0 failed.
- **Warnings:** the Godot head builds with 0 warnings and 0 errors.

## Not done / gaps

- Only the controlled vessel's objects are drawn, as for particles [H]: the head holds part nodes of the controlled vessel only.
- Materials: the head uses the renderer's material colour only; KAS's cable texture (`ProceduralSteelCable`) is not drawn [H].
- Stand-in transforms compose the object's own scale and rotation, not the parents' scale (the stand-in's `TransformPoint` [H]).
