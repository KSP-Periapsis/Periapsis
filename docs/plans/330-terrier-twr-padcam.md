# Plan 330: Terrier shell, sea-level editor TWR, pad heading and pad camera

**Status:** DONE (2026-10-17, Godot head; shared `sim/`/`data/` fixes, Unity frozen).

Owner bugs, tested by hand in the Godot head.

## 1. Terrier: a grey shell round the nozzle

`TerrierV2.mu` (dumped object by object): `Engine`, `gimbal/Bell`, the trusses, the toroid and two shrouds, **and `COL_Toroid` and `COL_BELL`, each carrying two meshes**: the collision mesh (chunk tag 25) and a second, plain mesh (tag 7) of the same 72 vertices. A collider object has no renderer and so no material list, yet `ModelBuilder` drew the tag 7 mesh with material 0 (the engine texture): a low-poly grey hull round the bell.

Census (702 `.mu`): 3,730 render meshes, 854 with no material list at all (neither object nor mesh), 770 of those on an object that also carries a collision mesh, and most of the other 84 named as colliders (`WingCOL`, `ColDoor 9`, `COLL`, `collider_circle`). Every wing, intake, heat shield, cargo bay and engine bell carried one.

**Fix.** `PartMaterialRules.IsRendered`: a mesh with no material list of its own, on an object with none, is not drawn when the object also carries a collision mesh or its name says collider. 834 meshes are now hidden; 20 renderer-less meshes (interior anchors and seats, `DrillBody`) keep the old behaviour. `ModelBuilder.AddMeshes` uses it.

**Second cause, found on the way.** `PartVisibility.Apply` returned early for a part with variants and no saved selection (every part the editor places and any craft with no `selectedVariant`), so every object of every variant showed at once (tall and short shroud, both trusses, the toroid). It now applies the default variant, as `PartVariantsData.VisibleObjects` already resolves a null name.

## 2. Editor TWR against the pad's

The editor's `EditorStageAnalysis` (`StageWalk`) summed `ThrustForceNewtons`, the **vacuum** thrust; the flight readout is the thrust at the ambient pressure times throttle. `StageWalk.StageResult` now also carries `SeaLevelThrustNewtons` (each engine at 1 atm from its atmosphere curve); `StageAnalysisRow.ThrustToWeightRatio` is the sea-level value by default (`vacuumThrust: true` for vacuum) and `VacuumThrustToWeightRatio` always holds the vacuum one. The card shows the sea-level value; no UI toggle was added (the editor UI is plan 327's).

## 3. Pad heading 270 and D tipping west

The pilot's right is `nose x up` = body -X (plan 278). The pad attitude was `LookRotation(radialOut, north)`, which puts body +X east, so the pilot's right on the pad was **west**: D tipped the rocket west and the nose read 270 once it leaned. It is now `LookRotation(radialOut, south)` (`SurfaceSpawnAttitude.PadUpHint`): a 180 degree turn about the long axis, right = east. Second part: a nose exactly vertical has no heading, and the HUD read 0. `NavReference.HeadingPitchRoll` now reads the compass heading of the pilot's right there (the direction D tips the nose), so the pad reads 090.

## 4. Pad camera

`CameraFramingRules.PadBearingDegrees` 270 to 180: the camera starts south of the craft looking north, so a launch east runs left to right. The camera's up was the **pad's** ground normal for the whole flight; 100 km downrange it differs from the vessel's vertical by 9 degrees and a rocket climbing straight up drew tilted. `Boot` now sets it to the radial up at the vessel (`_radialUp`), the pad normal only before calibration.

## Outcome

- Colliders: 853 of 3,730 render meshes hidden (collider objects, the Mk1 Cockpit's `CockpitCOL`/`CockpitCOL2` hulls included, and the interior helper boxes `Anchor`, `Seat_*`, `focus_W*`, `collisionEnhancer`); one renderer-less mesh (`DrillBody`) still drawn. Checked on the Mk1 Cockpit: `Cockpit` and `FLAG` drawn, the two COL objects not. A flight picture of Kerbal 1 (Terrier, orbit site) is pixel-identical before and after the collider rule, so those hulls sat inside the bell there; the visible grey shroud shell is the variant bug (editor and previews pass no variant name), covered by a data test on the Terrier's default variant (`TallShroud` and `LgTruss` hidden), not by a rendered picture (the editor-catalogue run did not finish in time on the loaded machine).
- TWR: Kerbal X first stage, editor sea level 1.891, editor vacuum 2.211, pad at full throttle 1.902 (`EditorPadTwr330Tests`, within 3 %). Terrier alone 0.602 sea level against 2.442 vacuum.
- Heading: pad reads `h 90` (navball scenario `-site pad` passes, tab 090 = expected 090, it read 000 before); holding D after lift-off (12 s, D from 5 s) leans the nose 0.7375 east and 0.0006 north, HUD heading 90 (`TurnDirection278Tests`). The navball check's own heading helper was reading a left-handed triple with a cross product and is fixed.
- Camera: pad flight camera bearing 180 (log `flight camera bearing 180.0`), picture viewed: tower on the right, launch east runs left to right. Diagnostic env hook `PERIAPSIS_CAM_CLOSE="<m>,<pitch>"` added.
- Tests: Data 1077 passed; Sim 2918, one failure (a vacuum TWR pin, moved to `VacuumThrustToWeightRatio`), then green.
