# 346 - The island airfield, the anomalies and the other launch sites

**Status:** DONE (2026-10-18). Godot head and shared `data/`, `sim/` (Unity frozen, ADR-017). Branch `346-sites-anomalies`.
**Fixes:** nothing in `known-bugs.md`.

## Goal (owner)

Load the other launch sites and the anomalies: find where the placed scenery lives in the install for the island airfield, the other launch sites and the monoliths, arches, statues and other easter-egg
objects on every body, write it into the spec, draw it at its position with collision and with the ground levelled where the data says to, offer the launch sites in the craft picker (spawning correctly), and
let the debug window visit them. What cannot be decoded in reasonable time is listed here with its evidence.

## What the research found (spec: `docs/17` §13, tool `docs/analysis-tools/placedscan`)

- **Where.** All of it is children of the bodies' PQS objects in `sharedassets9.assets`, the same place the space centre's roster is. 55 placed records on 15 bodies (45 of the static-object family, 10 of the
  geodetic one); every one is ordinary scene data (meshes, colliders, materials, textures) that the facility extractor reads unchanged. 55 of 55 extract; two have nothing to draw.
- **The record layout past the vector** (§13.2): a radial offset, an initial up (0, 1, 0 on 45 of 45), a heading angle, and a flag that says whether the vector or the object's own `Transform` is the place.
  The flag is 0 on exactly the eight Mun objects with a body-sized `Transform`. That closes the three residuals §3.1 had left open (the `RockArch` vectors are a tenth of their positions because they are not positions).
- **Heading** (§13.3): shortest rotation of the initial up onto the radial, then the stored angle about it. Checks that were not used to fit it: the space centre's stored -15 degrees turns it to north within
  0.4 degrees (the opposite sign would be 30.8 off), the island strip comes out within 0.4 degrees of east-west by its spawn marker and within 4.3 by its deck mesh, and the eight Transform-placed objects stand on the radial (8 of 8 at cosine 1.0000).
- The strongest check: the rule puts the island's spawn marker (270 m from the object's origin, through the heading) at (-1.529275, -71.885307); the reference reading of the original's spawn point is
  (-1.529275, -71.885305) (`OBS-2026-10-03`): 0.2 m, from numbers that were not fitted to it.
- **Height** (§13.4): the object stands on the ground at the direction. The eight Mun objects' stored positions are an oracle for the ground there: the sampler agrees within 10 % on 8 of 8.
- **The island** (§13.5): a 36,525-vertex tree; a perfectly flat deck (2,248 of 2,617 vertices at 17.87 m) 1.26 km by 0.42 km; a coarse collider that covers 85 m of the take-off run one way and 275 m the other, so in play
  the terrain, levelled by the island's decal, carries the rest. The decal's rule is not decoded. The spawn marker is on the apron in front of the hangars, 135 m from the strip's centreline, facing 89.6 degrees.
- **Launch markers** (§13.6): a runway marker's +x axis is the take-off heading (the space centre's `End09`/`End27`: (1, 0, 0) and (-1, 0, 0)). `ZZZZZZZship_spawn` is the second centre's launch pad marker,
  0.1 m from the pad's own position (closes §7.4 and §10 item 11). The four mobile pads share one prefab and one marker; no collider covers their deck.

## Solution

- `data/Scene/SurfaceObjectCatalogue` reads the records (both families, body, `Transform`, children), cached per install; `SurfaceObjectSource` extracts a record's tree and finds a marker's composed pose;
  `SpaceCentreSiteFrame.FromBasis` generalises the site frame to any object; `BodyElevationSampler.TryGetNaturalElevationMetres` gives the ground with the site flattens left out.
- `sim/Frames/SurfaceObjectFrames` is §13.3 and §13.4 (place and heading), `sim/Presentation/SurfaceSites` the launch sites, the ground levelling and the constants with their sources.
- **Levelling** (project-authored, §13.8): the island airfield (the deck's plane, pinned to the measured deck altitude 114.69 m, inner 800 m, outer 1,100 m), the second space centre and the four mobile pads (the ground at
  the object). Registered on the sampler in `FlightSessionBootstrap` beside the space centre's, so terrain mesh, collision and spawns read one ground. Objects stand on the unlevelled ground, so a site does not depend on its own flatten.
- **Collision.** One `FacilityCollisionWorld` per placed object (built with the existing builder, inactive subtrees skipped), attached to the session per body; `DemoFreePlaySession` measures a craft against the world with the
  smallest gap to its bounding sphere on the craft's body (`FacilityCollisionWorld.GetBoundingSphere`). The space centre's own world is untouched. The mobile pads' deck, which the install gives no collider, gets a ground slab (`SurfaceSites`).
- **Godot.** `SurfaceObjectNodes` (budgeted build, one node tree and one world per object), `Boot.Surface.cs` (built while the camera is within 40 km of a body, freed 8 s after; held-craft wait; spawn resolution; the debug window's
  site list), `CraftPicker` gains a Launch site choice, `Boot.Hub` resolves the place and launches, `DebugWindow` gains Go to site, `-site island|secondary|cove|glacierlake|mahimahi|crater`, and the `surface-objects` harness scenario.
- `SpawnSite` gains `IslandRunway`, `SecondaryPad`, `CovePad`, `GlacierLakePad`, `MahiMahiPad`, `CraterPad`; `IsRunway()` replaces the comparisons with `Runway`; the revert returns to the site it left.

## File changes

| File | Change |
|---|---|
| `data/Scene/SurfaceObjectCatalogue.cs`, `SurfaceObjectSource.cs` | New: records, trees, markers |
| `data/Scene/SpaceCentreSiteFrame.cs`, `BodyElevationSampler.cs` | `FromBasis`; natural elevation |
| `sim/Frames/SurfaceObjectFrames.cs`, `sim/Presentation/SurfaceSites.cs` | New: place, heading, launch sites, levelling |
| `sim/Presentation/DemoFreePlaySession.Site.cs`, `RevertRule.cs`, `DemoFreePlaySession.FacilityCollision.cs`, `FlightSessionBootstrap.cs` | Sites, per-body worlds, flatten registration |
| `sim/Collision/FacilityCollisionWorld.cs`, `FacilityCollisionWorldBuilder.cs` | Bounding sphere; skip inactive |
| `godot/Scripts/SurfaceObjectNodes.cs`, `Boot.Surface.cs`, `SurfaceObjectsCheck.cs` | New |
| `godot/Scripts/Boot.cs`, `Boot.Vessels.cs`, `Boot.Debug.cs`, `Harness.cs`, `Hub/Boot.Hub.cs`, `Ui/CraftPicker.cs`, `Ui/DebugWindow.cs` | Wiring |
| `docs/17-ksc-facility-data.md`, `docs/analysis-tools/placedscan/`, `godot/README.md`, `docs/00-project-plan.md` | Spec section 13, the tool, docs |
| `tests/Periapsis.Data.Tests/SurfaceObjects346Tests.cs`, `tests/Periapsis.Sim.Tests/SurfaceObjectFrames346Tests.cs`, `SurfaceObjectWorld346Tests.cs`, `SurfaceSites346Tests.cs` | New |

## Not done, with the evidence (follow-ups)

1. **The island's spawn.** The marker stands on the apron, 135 m south of the strip's centreline (§13.5), facing east; 62 m ahead a 0.65 m raised line (`_structures`, a mesh collider) crosses the centreline,
   and the hangars are 71 m west. The Aeris 4A rolls to 16 m/s and meets the line (`harness contacts -site island`). Whether the original spawns here and how the player gets to the strip is not in the bytes; a reading of the
   game would settle it.
2. **The decal rules** (§13.8): the island's, the second centre's, and `Pyramid`, `_Crater1`, `_Crater2`, `Sagan`. Without them `Pyramids` (the whole mesh 31 to 104 m under its origin, in the decal's pit) is not drawn, and the
   `Face`, `Cave` and similar terrain-shaped anomalies stand on plain ground.
3. **The geodetic records' heading** (§13.9): three of four launch sites face north by default; the fields past the triple are not decoded.
4. **The expansion's own launch sites** (two named in its readme) live in its AssetBundles; not read for scene objects.
5. **Which of the four mobile pads the original launches from** is not in the bytes; the data supports a pad with a marker, so all four are offered.
6. **Anomalies on bodies without a height map** (`Minmus`, `Ike`, `Bop`...) stand on the datum sphere, as their terrain is drawn.

## Outcome

Built and measured 2026-10-18.

- **Verified placement:** the island spawn marker computed through the rule lands at (-1.529275, -71.885307) against the reference reading (-1.529275, -71.885305): 0.2 m. The space centre's heading comes out 0.4 degrees from north.
- **Harness `surface-objects`** (normal quality, ten views then the Go to site tour; exit 0, every view held): the Kerbin objects build in 17 worlds (143 collision shapes, 62,406 triangles) and the Mun's in 9 (11 shapes, 13,725), freed 8 s after the camera
  leaves and built again when it returns. Collision against the drawn mesh, a ray cast straight down onto each object: island strip 17.873 against 17.918 m (gap 0.045), island from above 0.002, monolith 16.000 against 15.948 (0.052), UFO 5.088 against 5.048
  (0.041), the memorial on the Mun 19.882 against 19.804 (0.078), the Mun arch -7.720 against -7.732 (0.011), a mobile pad's deck (the added slab) 1.230 against 1.259 (0.029), the second centre's platform -0.030 against -0.055 (0.025); limit 0.5 m.
  Go to site: 3 of 3 (island airfield runway, the memorial on the Mun, a mobile pad) land the craft, 0.0 m from the spot.
- **Pictures** (`h11/out` of the session's scratch folder): `surface-island-air.png`, `surface-island-top.png`, `surface-island-strip.png`, `surface-monolith.png`, `surface-ufo.png`, `surface-memorial.png`, `surface-arch.png`, `surface-mobile-pad.png`,
  `surface-second-centre.png`, `surface-goto-*.png`; the picker with its Launch site choice and the Aeris 4A standing on the island deck (HUD heading 090, "Landed, Island Airfield", the biome there): `h12/out/hub-runway-picker.png`, `hub-runway-flight.png`.
- **Launch from the island** (`-harness hub` with `PERIAPSIS_HUB_SITE=IslandRunway`, `failures: []`): the runway picker lists Space centre runway and Island airfield runway; the pick spawns Aeris 4A at `IslandRunway`, landed, heading 89.88 degrees, vessels 1.
  `-harness contacts -site island` (Aeris 4A, full throttle after 3 s): the three wheels stand on `col_model_island_ap_exterior_v46_ground_collider` (radius steady at 600116.37 m, contact 600114.76 m), the craft reaches 15.8 m/s in 4 s and meets the raised line 62 m ahead (follow-up 1).
  The control run on the space centre's runway in the same build is unchanged in kind (276.7 m/s at 27 s over 2.55 km, wheels on `End09_Mesh` to `Section1_Mesh`).
- **Tests:** `dotnet test Periapsis.sln` with the install: Data 1118 passed; Sim 3100, of which one existing theory failed on the first run and is fixed here: `RevertRule.ResolveSite` took `"7"` for the eighth site once the enum had eight (it now takes names only), then 3100 passed.
  New: `SurfaceObjects346Tests` (8), `SurfaceObjectFrames346Tests` (3), `SurfaceObjectWorld346Tests` (3), `SurfaceSites346Tests` (6).
- **Regression:** Godot `launch` 30 s: 3895.5005 m, 264.8439 m/s (plan 337: 3895.4951, 264.8435: 5 mm and 0.0004 m/s of earlier drift); `site` pad: deck gap 0.1187 m against 0.1208 +- 0.005 (within), runway threshold unchanged, exit 0; `hub` passes with the island pick (above); the space centre's facility world is untouched (258 shapes, 146,879 triangles, attached after 2.9 s).

