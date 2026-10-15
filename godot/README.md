# Periapsis — Godot presentation head (experimental)

A second presentation head next to `unity/`, running the same `sim/` and `data/` (ADR-016, plan 258).
Unity stays the primary head. This one currently renders a flight scene: bodies as textured spheres,
height-mapped terrain near the home body (plan 261), the vessel from its `.mu` parts, the space-centre facilities from the install (plan 262), an orbit camera, flight keys
and a text HUD.

## Engine: double-precision Godot 4.7.2 .NET, built from source

Official Godot binaries are single-precision, so the head runs on a build made with `precision=double`
and the .NET module. Build it once per machine (about 25 minutes on 16 cores):

```powershell
# Windows. Needs Python + SCons (python -m pip install --user scons), git, .NET 8 SDK and a C++ toolchain:
# MSVC, or llvm-mingw (https://github.com/mstorsjo/llvm-mingw, unzip anywhere, no admin needed).
powershell -File godot/build-engine.ps1 -WorkDir <folder outside the repo> -MingwPrefix <llvm-mingw folder>
```

```bash
# Linux / macOS (needs Godot's usual build dependencies; untested so far)
bash godot/build-engine.sh <folder outside the repo>
```

The script builds the editor, generates the C# glue, builds the `Godot.NET.Sdk`/`GodotSharp` packages and
copies them to `godot/.nuget-local/`. Set `GODOT_BIN` to the editor binary it prints.

`godot/nuget.config` takes `Godot.*` and `GodotSharp*` **only** from `.nuget-local/`, and restores into
`godot/.nuget-packages/`. nuget.org carries single-precision packages with the same version number, and
mixing the two fails at runtime, not at build time. After rebuilding the engine, the script deletes
`.nuget-packages/` so the next restore picks up the new packages.

## Build and run

```bash
dotnet build godot/Periapsis.Godot.csproj
```

```bash
"$GODOT_BIN" --path godot -- -install "<install root>" -craft "<install root>/Ships/VAB/Kerbal X.craft"
```

Arguments after `--`:

| Argument | Meaning |
|---|---|
| `-install <path>` | Reference install root. Falls back to the path saved by the Unity head's settings |
| `-craft <path>` | Craft file. Without it the session uses the probe fallback |
| `-site pad\|runway` | Launch site (default pad). For `-harness site` it is also the site measured |
| `-run <seconds>` | Quit after this much real time |
| `-shot <file.png>` / `-shot-after <seconds>` | Save one screenshot |
| `-harness <scenario>` | Run a scripted scenario and quit (below) |
| `-out <dir>` | Where harness output goes (default: Godot user data dir) |
| `-settle <seconds>` | For `-harness contacts`: how long the craft idles before the readout and (on the runway) the roll starts (default 2) |

Open the project in the editor with `"$GODOT_BIN" --path godot --editor`.

A launched craft is held at its spawn point until the space centre's collision is built (up to 180 s; the Unity host waits 20 s), then the session runs the facility contact probe after every step (plan 263, below).

Keys are fixed for now (`Scripts/FlightInput.cs`, the Unity defaults; the rules behind them are the shared `sim/Presentation/FlightInputRules`): Shift/Ctrl throttle,
Z/X full/cut, Space stage, W/S pitch, A/D yaw, Q/E roll, T SAS, R RCS, IJKLHN translate, B brake,
`,`/`.` warp down/up, `/` warp reset. Mouse drag orbits the camera, wheel zooms.

## Harness

There is no MCP bridge for Godot. Verify changes with the harness, which writes `harness-<scenario>.json`
and `harness-<scenario>.png`:

| Scenario | What it does |
|---|---|
| `selftest` | Frame-conversion checks only (`GodotFrames.SelfTest`), no window needed (`--headless` is fine) |
| `pad-idle` | 10 s on the pad, no input; altitude must not drift |
| `launch` | Full throttle, stage at 1 s, run to 30 s |
| `asymmetric` | 2 s on the pad from a fixed heading (default 0, from the north), for a craft with an off-centre radial part (e.g. `Ships/VAB/Orbiter One.craft`); the JSON `asymmetric` object compares the part's rendered screen side with the side the sim body-frame position predicts |

| `terrain` | 3 s on the pad, then the terrain measurements (plan 261): `terrain-west.png` (pad, looking west), 180 steady frame times, `terrain-high.png` (20 km up and 20 km east), and a ray cast down through the drawn triangles at three sampler points (site centre, a hill off the flatten, sea floor) against `BodyElevationSampler`. The JSON `terrain` object has expected, measured, diff and tolerance per point; the exit code is 1 if one is outside its tolerance |

| `site` | 3 s idle at `-site pad` or `-site runway` (plan 262), then waits for the space centre to finish building and measures it. JSON `site` object: `deck` (the point that must stand on the surface under the craft against the drawn surface, by ray cast: on the pad the sim's rest point, on the runway the lowest vertex; held to 0.1 m) and `runway` (the drawn `End09` marker against `ResolveRunwayBodyFixedPosition`, east/north held to 5 m; the `End09` to `End27` heading held to 090 deg +- 0.5). Writes `site-pad.png` (pad, assembly building behind) or `site-runway.png` (the plane on the strip). Exit code 1 if a held value is outside. The pad deck check is still outside after plan 263 and 264: the pad point is 0.12 m above the deck (the install's own marker). The runway one is inside since plan 264: the Aeris 4A's gear mesh now stands 0.036 m under the runway surface (it hung 0.97 m under before the wheel collider pose rule and the wheel posing) |

| `contacts` | `-site pad` or `-site runway` (plan 263): waits for the facility collision, idles `-settle` seconds (default 2), then writes the contact and wheel-load readout (`SessionDiagnostics.DescribeContacts`, the same text the Unity harness's `DescribeContactParity` prints: contact radius, vessel radius, per-wheel load and the surface it stands on). On the runway the run then goes on for 20 s at full throttle with one stage request; the JSON `contacts` object has `settled`, `end` (the same readout, plus the offset from the End09-End27 centreline, the nose and velocity headings, the ground speed) and a one-second `trace` |

| `gimbal` | Kerbal X, 6 s (plan 264): full throttle, stage at 1 s, nose-up held through the shared input rules. For every burning engine's gimbal node the angle from its rest pose, read back into the model's own axes, against the snapshot's deflection clamped to that nozzle's range (built here with Godot quaternions, not through the rule): held to 0.1 deg in angle and in orientation. JSON `partState`; `harness-gimbal.png` is a close shot of the engines. Exit code 1 outside |
| `wheels` | Aeris 4A, run with `-site runway` (plan 264): 2 s settle, then full throttle, one stage request and yaw held for 8 s. JSON `partState`: `gearGap` (lowest rendered vertex of the vessel against the runway surface under it at the end of the settle, held to 0.1 m; the lowest vertex per part and the wheel parts are listed), steering (node angle against `WheelSteeringAngleRadians`, held to 0.1 deg, the largest angle seen must exceed 1 deg), spin (node against snapshot, and the snapshot's spin advance against the distance rolled in the frames where that wheel was in contact divided by its radius, held to 10 %). `harness-wheels.png` is a close shot of the gear. Exit code 1 outside |

`pad-idle` also measures the launch clamps (plan 264): each clamp's foot (the lowest vertex of its truss) against the first drawn surface under it, held to 0.1 m, and `harness-pad-idle.png` is a close shot of a clamp tower.

`pad-idle`, `launch`, `asymmetric`, `terrain`, `site`, `contacts`, `gimbal` and `wheels` need a window, because they take screenshots. Every report also carries `facilityProbeMeanMs` and `facilityProbeMaxMs`, the wall time of the session's probe per step.

## Facility collision (plan 263)

The head has no physics engine for the facilities. `SpaceCentreNodes` hands each extracted facility tree to
`sim/Collision/FacilityCollisionWorldBuilder`, which builds the colliders the Unity head builds (the set and the ground tags come
from `data/Scene/FacilityCollisionClassification`, one call for both heads) into a body-fixed triangle world with a BVH
(`FacilityCollisionWorld`). When the whole roster is built `Boot` attaches it with `DemoFreePlaySession.AttachFacilityCollision`; from
then on `Step` runs `FacilityContactProbe` (the Unity probe's algorithm: wheel rays with a lead ray, hull-point rays, swept collision
spheres, the support cast) and reports to the session as the Unity probe does. Capsule colliders are tessellated; there are no sphere
colliders in the install.

## Part state (plan 264)

Gimbal nozzles, wheels (steer, spin, suspension) and launch clamp towers are posed from the snapshot. The rules are shared and engine-free:
`sim/Presentation/PartPoseRules` (deltas in the model's own Unity-authored axes: pitch about X, yaw about Y, clamped to the nozzle's range; wheel steer
about Y, spin about X, suspension travel along -Y clamped to the stroke) and `sim/Presentation/LaunchClampRule` (tower scale from head height, release time).
`Scripts/PartPoseNodes.cs` captures each node's rest transform at build and composes the delta onto it every frame through
`GodotFrames.ModelRotationDelta` (F·D·F⁻¹, the delta conjugated by the import map; self-tested, check 13 of `selftest`).
`Scripts/LaunchClampNodes.cs` unfolds a clamp as the Unity presenter does, against the drawn facility surfaces (`SpaceCentreNodes.TryRayCast`) along the
site's up. Deploy animation is not applied yet (plan 265; `PartPoseNodes.DeployPosedRest` is the hook), and a released clamp is not spawned as a
fixture. `data/Parts/WheelColliderPose` is the wheel collider rule both heads share (plan 236): without it every gear hangs 0.93 m too low.
`PadGround.UpNormal` points about 166 degrees off the site's up on the runway, so head code that needs the up of the site uses the site node (`Boot.SiteUp`); logged in `docs/plans/known-bugs.md`.

## Terrain

`Scripts/TerrainNodes.cs` draws the quadtree chunks of a body that has a height map while the camera is within 1.17 body
radii of its centre (`TerrainDisplayRule`, shared with Unity). The quadtree, build queue, what is drawn, the mesh LRU and the
skirt depth are the shared `data/Geometry/TerrainChunkScheduler`; the Godot head only builds an `ArrayMesh` per chunk. Chunk
geometry is in the quadtree's mesh space and reaches Godot through one map, (X, Y, Z) to (X, Y, −Z), documented in the class
header. Not done yet: a disk cache of elevation grids, sun shadow on terrain, slope or height colouring.

## Space centre

`Scripts/SpaceCentreNodes.cs` builds the facilities (pad first, a 6 ms frame budget, one roster node at a time) under a site node that
is a child of the home body's spin root, so the body's spin carries it. Which nodes, in what order, at which tier (3) and what
they do is `data/Scene/FacilitySelection`; where the site is and which way it faces is `data/Scene/SpaceCentreSiteFrame`
(body-fixed east, up, north at the pad marker: site +X east, +Y up, +Z north), the same for both heads. The facility data comes
through `data/Scene/FacilitySiteSource`, textures through `Scripts/FacilityTextures.cs` (DXT1/DXT5 and RGBA; one crunched texture per
facility has no Godot loader and shows its flat colour), and the object trees through `Scripts/FacilityTreeBuild.cs`, with the
same single reflection on import as a part model. Texture rows are bottom first, so facility meshes flip v. Materials are
approximate: main texture and colour, alpha scissor, additive glows, and the ground splat as its grass texture. `PadGround` is
hidden once the pad is built and stays as the fallback when the install has no facility data. No collision yet (plan 263).

## Axes

Sim → Godot is `(x, y, z) → (x, z, −y)`, a rotation, not a mirror. `.mu` meshes are Unity-authored and get
one reflection on import. Everything goes through `Scripts/GodotFrames.cs`; see `docs/23` §1 and the
header of `Scripts/VesselNodes.cs` before changing either.

## C#

Modern C# (`net8.0`, nullable on). The Unity head's C# 9 limit does not apply here. Node scripts are
`public partial class`, one class per file.
