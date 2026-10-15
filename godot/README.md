# Periapsis — Godot presentation head (experimental)

A second presentation head next to `unity/`, running the same `sim/` and `data/` (ADR-016, plan 258).
Unity stays the primary head. This one currently renders a flight scene: bodies as textured spheres,
height-mapped terrain near the home body (plan 261), the vessel from its `.mu` parts, a flat pad, an orbit camera, flight keys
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
| `-site pad\|runway` | Launch site (default pad) |
| `-run <seconds>` | Quit after this much real time |
| `-shot <file.png>` / `-shot-after <seconds>` | Save one screenshot |
| `-harness <scenario>` | Run a scripted scenario and quit (below) |
| `-out <dir>` | Where harness output goes (default: Godot user data dir) |

Open the project in the editor with `"$GODOT_BIN" --path godot --editor`.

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

`pad-idle`, `launch`, `asymmetric` and `terrain` need a window, because they take screenshots.

## Terrain

`Scripts/TerrainNodes.cs` draws the quadtree chunks of a body that has a height map while the camera is within 1.17 body
radii of its centre (`TerrainDisplayRule`, shared with Unity). The quadtree, build queue, what is drawn, the mesh LRU and the
skirt depth are the shared `data/Geometry/TerrainChunkScheduler`; the Godot head only builds an `ArrayMesh` per chunk. Chunk
geometry is in the quadtree's mesh space and reaches Godot through one map, (X, Y, Z) to (X, Y, −Z), documented in the class
header. Not done yet: a disk cache of elevation grids, sun shadow on terrain, slope or height colouring, and the real pad and
runway models (plan 262); `PadGround` still draws the flat 800 m plane.

## Axes

Sim → Godot is `(x, y, z) → (x, z, −y)`, a rotation, not a mirror. `.mu` meshes are Unity-authored and get
one reflection on import. Everything goes through `Scripts/GodotFrames.cs`; see `docs/23` §1 and the
header of `Scripts/VesselNodes.cs` before changing either.

## C#

Modern C# (`net8.0`, nullable on). The Unity head's C# 9 limit does not apply here. Node scripts are
`public partial class`, one class per file.
