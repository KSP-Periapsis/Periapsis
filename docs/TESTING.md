# Manual testing in the Unity Editor (via MCP)

**Status:** working notes, kept current by whoever gets burned next.
**Scope:** driving the running game in the Unity Editor to answer "what is actually happening",
usually through the Unity MCP tools. Headless `dotnet test` is not covered here — that needs no
instructions. Corpus validation is `13-validation-harness.md`, a different activity.

---

## 1. Why this file exists

Most defects in the presentation and surface-handling code have been found by **measuring the
running scene**, not by reading it. Reasoning about frames, radii and anchoring in this project has
a poor track record: plan 042b shipped three fixes against wrong readings, and plan 043 was written
specifically because reproducing a flight by hand was slow enough to discourage measuring at all.

The second reason is narrower and costs just as much: **the MCP tooling around the Editor has
several ways of reporting "fine" when it means "I did not look"**. Those are in §5. A claim of
"compiles clean" that came from a filter matching nothing is worse than no claim.

---

## 2. Start with the harness, not with a probe

`PeriapsisHarness` (`unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`, plan 043) exists so that
nobody hand-rolls geometry out of mesh bounds again. Prefer it. Reach for a custom probe only when
you need something it does not report, and consider adding it to the harness instead.

| Call | What it gives you |
|---|---|
| `PeriapsisHarness.ListCraft()` | Craft `Launch` can find by bare name, newest first |
| `PeriapsisHarness.Launch(craft, site)` | `site` is `"pad"` or `"runway"`; drives the **real** launch path |
| `PeriapsisHarness.PlaceOffset(rightMetres, forwardMetres = 0, heightMetres = 0.3)` / `DescribeGroundGap()` | `PlaceOffset` moves the active vessel sideways/ahead along its own ground axes keeping heading (e.g. 60 m right puts a runway rover on the grass); `DescribeGroundGap` prints contact ground vs drawn terrain elevation, their gap, site influence and the vessel's height above contact (plan 217) |
| `PeriapsisHarness.DescribeWheelSteering(vesselIndex = 0)` / `SetWheelSteering(partNameOrId, enabled, inverted)` | Per steerable wheel: part, `steeringEnabled`, `steeringInvert`, `autoSteeringAdjust`, the resolved steering sign and its foot position along the nose axis relative to the CoM; `SetWheelSteering` sets matching wheels on the controlled vessel (plan 228) |
| `PeriapsisHarness.EditorPartWindowAction(entryId, actionId)` | Presses a part-window action button of a vessel-editor draft entry (e.g. `ToggleWheelSteering`, `ToggleWheelSteerDirection`) as the window would, without opening it; returns the label before and after (plans 227/228) |
| `PeriapsisHarness.EditorListEntries(partNameFragment = "")` | Editor draft entry ids (with part names) matching the fragment, for the entry-id harness calls (plan 227) |
| `PeriapsisHarness.EditorStageProbeBegin()` / `EditorStageProbeFill(craftPath)` | Plan 275. Swaps in an empty draft, then (in a **later** frame, a separate call) adds a craft file's parts to it, so the staging panel auto-stages them as placing would; a draft that arrives with its parts counts as staged by its file (the scripted build is one frame, so its stage dump is empty). Read the result with `EditorDescribeStages()` / `EditorDescribeReadout()` |
| `PeriapsisHarness.EditorSeatCrew(partIndex, seat, name)` / `EditorDescribeCrew()` / `EditorStageIntoNewStage(partName)` | Plan 275. Seats a person (or `(empty)`) in a crewed part's seat by cycling it as the crew window's button does and publishes the manifest; the manifest as text; a new stage with the first part of that name dropped into it (the shared `EditorStaging.DropPart`) |
| `PeriapsisHarness.EditorGizmoParityProbe(onlyCase = null)` | Plan 276. On the scripted build: puts the camera 2 m right, 1 m up and 6 m back of the first fuelTankSmall (50 degrees, 16:9), then drags one gizmo handle per case of a fixed table (three moves, a clamped move, three ring turns) from one pixel of a 1600 x 900 view to another through the gizmo's own drag code (`EditorOffsetGizmo.HarnessDrag`) and prints the booster's and its two siblings' stored poses, putting the draft back after each case. The Godot `editor-gizmo` scenario reads the printed lines (`-compare-gizmo`). The cursor rays are built from the camera's axes, not `ViewportPointToRay` (which read a stale pose in the frame the camera was moved) |
| `PeriapsisHarness.TaxiTurnReport(throttle, steer, seconds, dt = 0.02)` | Holds the **engine** throttle and the yaw/steer command, brakes off, stepping synchronously; per second prints speed, heading change and crab angle, then total turn, mean crab and turn radius, with clamp / hull-on-ground / loaded-wheel readouts (`Drive` puts its throttle on the pitch axis, which moves a motorless plane not at all; plan 227) |
| `PeriapsisHarness.SetDaytime(sunElevationDegrees = 45, morning = true)` / `DescribeSun()` | `SetDaytime` warps to the next moment the sun stands that high (rising when `morning`, setting otherwise) over the active vessel's site, or the pad with no vessel, in `StepWarp` chunks so a landed craft stays settled, and reports the time moved and the elevation measured after; `DescribeSun` gives the sun's elevation and azimuth (clockwise from north) there now (plan 219) |
| `PeriapsisHarness.GroundTexelDensityReport()` | Texels per metre of the ground asphalt per renderer (`GroundSplat` tarmac by UV0 and planar, plus asphalt/concrete main-texture paving), with min/median/max per group and the count of unreadable meshes skipped (plan 224) |
| `PeriapsisHarness.CaptureGround(tag, heightMetres = 3, pitchDeg = 30, yawDeg = 0, rightMetres = 0, forwardMetres = 0)` | Whole-scene render from a camera beside the focused craft, placed and aimed in the space-centre site frame; for ground close-ups (texture grain, seams). Writes `Temp/captures/ground-{tag}.png` (plan 224) |
| `PeriapsisHarness.CaptureSky(tag, heightMetres = 2, pitchDeg = 0, yawDeg = 0)` | Sky from the site frame, `heightMetres` above the pad, pitch positive looks down. Far plane 2000 km, and it refreshes the atmosphere shells from its own camera. Writes `Temp/captures/atmo-{tag}.png` (plan 240) |
| `PeriapsisHarness.CaptureLimb(bodyId, tag, distanceFactor = 2.2)` | Orbit limb of one body, from the side at right angles to the sun. Writes `Temp/captures/atmo-{tag}.png` (plan 240) |
| `PeriapsisHarness.CaptureAtmosphereSet(step, out next)` | The plan 240 set, **in steps, one call each**: call with 0, then with the returned `next` until it is -1. A time change only reaches the light and the shells on the next frame, so a step that set the time and captured in the same call photographed the old sun. Steps: noon set; ground noon (up/horizon/down) + sunset set; sunset at four yaws + noon set; ascent 20/40/70/100 km, a limb swatch per body, and the shell list (plan 240) |
| `PeriapsisHarness.DescribePartPower()` | Per primary-vessel part: solar output (sun %, EC/s) and the most a reaction wheel or drive motor can draw, as the part window shows them (plan 245) |
| `PeriapsisHarness.IgniteAndHold(throttle = 1)` / `DescribeSmoke()` | Stage once and hold throttle in the live loop so engines burn over real frames (smoke needs frames); on a clamped stock craft this also releases the clamps. `DescribeSmoke` gives live puffs and active plumes. Capture with `CapturePlumes(tag, 1, 1, 90, 3..6)` a few calls later (plan 242) |
| `PeriapsisHarness.SetFacilityTier(tier)` | Sets the active game's space-centre tier (1-3) in `game.json` and rebuilds the site; read the result with `DescribeSiteBuild()` a few frames later. **Set it back** afterwards: it changes the owner's game (plan 252) |
| `PeriapsisHarness.CapturePlumeRegimes(tag)` | The craft's largest plume alone, side by side at 1, 0.3 and 0 atm (sea-level cells and diamonds, straight column, vacuum bloom). Writes `Temp/captures/plume-regimes-{tag}.png` (plan 251) |
| `PeriapsisHarness.CapturePlumes(tag, throttle = 1, pressureAtm = 1, azimuthDeg = 90, distanceScale = 1)` | Forces every engine plume on at the given throttle and ambient pressure and renders the vessel from the side, framed on the plumes, in the same call. Lift the vessel first (`PlaceOffset(0, 0, 60)`) or the pad hides the plumes. Writes `Temp/captures/plume-{tag}.png` (plan 241) |
| `PeriapsisHarness.CaptureLimbSwatch(bodyId, tag)` | One body's atmosphere shell around a black sphere, isolated on layer 31 with its own camera, sun from the right. Returns the path, `shell=yes/no` and the mean lit-rim RGB. Use this, not `CaptureLimb`, for any body other than the focused one: unfocused bodies are hidden or culled (plan 240) |
| `PeriapsisHarness.DescribeAtmosphereShells()` | Which bodies own a shell in the scene (expected: atmosphere bodies only) (plan 240) |
| `PeriapsisHarness.CaptureFacility(facilityName, tag, azimuthDeg = 0, elevationDeg = 20, distanceMetres = 150)` | Whole-scene render aimed at a `KSC_Site` facility (substring match) from a site heading and elevation, e.g. to check its shadows. Writes `Temp/captures/facility-{tag}.png` (plan 229) |
| `PeriapsisHarness.SetSiteShadowCasting(shaderFragment, cast)` | Diagnostic: turn shadow casting on/off for every `KSC_Site` renderer whose shader name contains the fragment; returns the count. Lost on a site rebuild (plan 229) |
| `PeriapsisHarness.DescribeSiteShadowCasters(facilityFragment = "")` | Per shader, renderer counts by shadow-cast mode (On/Off/TwoSided/ShadowsOnly) under matching facilities, plus the shadow-proxy count; original shaders should show Off + proxies, decals Off (plan 229) |
| `PeriapsisHarness.SpoolReport(seconds, throttleFrom, throttleTo, brake = false)` | Settles the engines at `throttleFrom`, switches to `throttleTo` and logs mean spool output, thrust and propellant used every 0.5 s; `brake` holds the wheel brakes (plan 092, propellant column and brake plan 225). Ground thrust beats the brakes on jets: measure in the air via `PlaceAtAngleOfAttack(8000, 250, 2)` |
| `PeriapsisHarness.IsFlightReady()` | True once a session exists with a vessel |
| `PeriapsisHarness.DescribeSiteNodes(nameFilter = "grounds")` | Each direct child of `KSC_Site` whose name contains the filter: local position and rotation, renderer count and materials with shaders; the eight paved connector fillers should show eight distinct positions (plan 223) |
| `PeriapsisHarness.Describe()` | Where the craft is and what is holding it up, as text |
| `PeriapsisHarness.ListFacilities()` | Facilities built under the site, with collider counts |
| `PeriapsisHarness.PlaceOverFacility(name, h)` | Drop the craft onto a roof from `h` metres |
| `PeriapsisHarness.PlaceBesideFacility(name, d)` | Park it `d` metres off a facility's centre |
| `PeriapsisHarness.DropTest(h, v, lateral)` | Drop onto terrain `lateral` m off the pad, CoM `h` m up, `v` m/s down (plan 062) |
| `PeriapsisHarness.DescribeImpact()` | Vessels, parts, dry mass, spheres along local up, and the last impact |
| `PeriapsisHarness.DescribeRcsThrusters()` | Each RCS thruster: position, thrust, direction or `OMNI`, then "directional N of M" (plan 148) |
| `PeriapsisHarness.SetTranslateInputs(right, up, forward)` / `ReleaseTranslateInputs()` | Hold RCS translation in the live loop so frames render while firing (plan 150) |
| `PeriapsisHarness.DescribeRcsPuffs()` | Live RCS smoke puffs: thruster, age, duty, world start (nozzle) and end (exhaust tip) (plan 150) |
| `PeriapsisHarness.PoweredLandingReport(maxSeconds, touchdownSpeed, dt)` | Powered landing from orbit on an airless body: surface-retrograde deorbit burn, suicide burn, gear once under 2 km, auto-stage; reports touchdown speeds, tilt, parts lost, propellant left (plan 158) |
| `PeriapsisHarness.AeroNetAt(speedsCsv, aoasCsv)` | Signed lift/drag (surface and cube parts) at 500 m for chosen speeds and AoAs; retract gear first for gear-up references (plan 191) |
| `PeriapsisHarness.DescribeCargoBays()` | Per cargo/service bay of the primary: closed or open, fraction, closed position and the enclosed (shielded) part ids (plan 194) |
| `PeriapsisHarness.DescribeHibernation()` / `SetHibernation(asleep, onWarp = false)` | Per hibernation-capable command part of the primary: asleep, hibernate-in-warp, hibernating now, draw multiplier, EC/s; then control authority, pool and draw. `SetHibernation` is the Hibernate / Wake action plus the in-warp flag on every one (plan 197) |
| `PeriapsisHarness.DescribeConverters()` / `SetConverters(on)` | Per resource converter (fuel cell) of the primary: on/off, output fraction `f` of the last step, EC/s, then the pool, generation and LiquidFuel/Oxidizer amounts; `SetConverters` is the Start / Stop action on every one (plan 195) |
| `PeriapsisHarness.DescribeBodyBelow()` | Body id/name, radius, surface gravity, atmosphere yes/no, for picking a landing test body (plan 158) |
| `PeriapsisHarness.DescribeSiteBuild()` | Last space-centre site build: warm (template) vs cold nodes, ms, frames, objects, and templates now stored (plan 183) |
| `PeriapsisHarness.FlightPathClimbReport(seconds, pathDeg, maxAoaDeg=8, raiseGearAt=20, maxAirspeed=NaN)` | Cascaded climb autopilot for the low-drag planes: flight-path error to pitch rate to pitch input scaled by q_ref/q, AoA limit, gear up; rows every 2 s, lift-off speed, max AoA (plan 166); `maxAirspeed` (m/s) throttles back proportionally to hold that speed, rows show `thr`, summary adds final AoA (plan 186) |
| `PeriapsisHarness.LevelFlightReport(altitudeM, seconds, gearUp=true, dt=0.02, rowEvery=5)` | Altitude-hold level-flight autopilot at full throttle for top-speed measurement: altitude error to flight-path angle (+-5 deg) into the FlightPathClimbReport pitch cascade; call after `PlaceAtAngleOfAttack(alt, speed, aoa)`; rows every `rowEvery` s (alt, speed, Mach, AoA, thrust, drag, intake supply/demand, pitch input, integral trim, pitch rate); summary: final and mean speed, max altitude error over the last 20 s, whether speed is still rising (plan 230) |
| `PeriapsisHarness.SetPropellantFraction(fraction, resourceName = null)` | Sets every tank of a resource (all propellants when null; never charge or intake air) on the controlled vessel to a fraction of capacity, e.g. 0.5 to fly at half fuel; returns `ResourceAmounts()` (plan 231) |
| `PeriapsisHarness.DescribeControlSurfaces()` | One line per control surface: part id, response (pitch, yaw, roll, N·m), signs (`P- Y0 R+`), deflection in degrees; then the last command; "no surfaces / no airflow" without a measurement (plan 176) |
| `PeriapsisHarness.GroundRollReport(seconds, throttle, pitchAfterSpeed, pitchInput)` | `TakeoffReport` stepping, rows every 0.5 s: ground speed, per-contact short id and load (kN), control-frame angular velocity (rad/s), ground sideslip (deg) (plan 176) |
| `PeriapsisHarness.DescribeEvaChute()` / `DeployEvaChute()` / `CutEvaChute()` | The controlled person's chute (plan 196): phase and progress, pressure against the 0.04 atm opening threshold, radar altitude against the 1,000 m full-open height, vertical speed against the air; deploy and cut are the C key. To drop one: `Eva`, then `PlaceAboveVessel(<their index>, h, 0)`, `DeployEvaChute`, and poll `DescribeEvaChute` to touchdown |
| `PeriapsisHarness.ExtendLadders(extend = true, settleSeconds = 6)` / `EvaNearLadder(standOff = 0.4)` / `EvaGrab()` / `EvaClimb(direction, seconds)` / `EvaRelease(jump = false)` / `EvaReport()` | A person outside and a vessel's ladders (plan 214, `28`): `ExtendLadders` extends or retracts every telescopic ladder of the controlled craft and steps the 5 s transition (do it before `Eva`: a person outside does not control the craft's parts); `EvaNearLadder` puts the person beside the nearest usable ladder of any craft, 0.4 m up its axis and `standOff` out, moving with the craft; `EvaGrab` is the F key; `EvaClimb(1, 2)` holds W for 2 s and reports the axis position, ladder index and radial height before and after; `EvaRelease` lets go (`jump` adds 1 m/s away from the ladder); `EvaReport` lists the hold, every ladder (part, shape, usable, centre and axis in the craft's drawn body frame, distance from the person) and `DescribeEva`. Live sequence: `Launch("Crater Crawler", "runway")`, `ExtendLadders()`, `Eva()`, `EvaNearLadder()`, `EvaGrab()`, `EvaClimb(1, 3)`, `EvaClimb(-1, 3)`, `Board()` or `EvaRelease()` |
| `PeriapsisHarness.DescribeFlightRecord()` / `FlightReportState()` / `ClickFlightReportButton(name)` / `ForceFlightEnd(cause = "destroyed")` | The flight-end report (plan 234): the live record (duration, max speed, Mach, altitude, q, felt g, ground distance, parts, end cause and event count); whether the report window is open, its title, cause line, rows and whether the sim is paused; press `revert-launch`, `revert-building`, `space-center` or `continue`; `ForceFlightEnd` (`destroyed` or `commandlost`) raises the end without destroying anything so the window opens. Real triggers: `SetPartTemperature` above a part's limit, or `DropTest` into the ground |
| `PeriapsisHarness.Quicksave()` / `Quickload()` | The F5 / F9 paths, into the active game |

Two properties worth knowing:

- **`Launch` does not reimplement launching.** It calls `EditorLaunchHandoff.RequestLaunch` and
  loads the world scene — exactly what the assembly building's button calls. A harness that spawned
  craft its own way would be testing itself.
- **`Launch` returns before the craft exists**, because it reloads the scene. Poll `IsFlightReady()`
  or just read `Describe()`, which says the session is null rather than reporting numbers from a
  craft that is not there yet.
- **Step a drop test in the same MCP call.** `DropTest` then `StepSim(100, 0.005)` in one `RunCommand`
  gives the requested impact speed to ±0.05 m/s. Letting real Editor frames run instead adds 1–3 m/s of
  gravity before touchdown, worst right after a scene load. Facility (roof) contacts need real frames,
  because the Unity probe produces them; read the measured speed from `DescribeImpact()` there.

`Describe()` reports mode, requested site, UT, vessel count, landed/crashed, `restingOnPad`,
`aftClearance`, facility-collision readiness, the resting surface, contact radius, vessel radius and
their difference, collision-sphere count, and the craft's geometry against the nearest facility
surface **measured along the space centre's true local up**.

Read `restingOnPad`, not `spawnedOnPad` — the latter is true for runway launches too.

### Built players

`<player> -craft <path> [-site pad|runway]` skips the menu and the assembly building. `<player>` is
`Periapsis.exe` (Windows), `Periapsis.app/Contents/MacOS/Periapsis` (macOS) or `./Periapsis.x86_64` (Linux).
`BootArguments` reads the *process* command line, so **in the Editor it does nothing** — it sees the
Editor's own arguments. Inside the Editor, call `Launch` instead.

**Shadow benchmark (plan 189).** Add `-shadow-benchmark <seconds>` to a `-craft` launch, optionally with
`-shadow-benchmark-rounds <n>` (default 3) and `-shadow-benchmark-view map`. Example:
`Periapsis.exe -craft "Aeris 4A" -site pad -shadow-benchmark 6 -screen-fullscreen 0 -logFile bench.log`.
It turns vsync and the frame cap off and settles for 15 s. Then it cycles Off, Low, Medium and High, interleaved, for n rounds. Each level is applied
through `GraphicsSettingsApplier.ApplyShadows`, left 2 s, then sampled for the given seconds of unscaled frame time.
Per round and level it logs `[Periapsis.ShadowBench] level=<name> round=<r> frames=<n> mean_ms=<x> median_ms=<m>
p95_ms=<y>`. At the end it logs one `SUMMARY level=<name> ... median_of_round_medians_ms=<v>` per level, then the
player quits. Player only. Run nothing else meanwhile (a test suite in parallel doubled frame times). Build the
player with `BuildPipeline.BuildPlayer` to the gitignored `unity/Build/Win/`.

---

## 3. Running code in the Editor over MCP

`Unity_RunCommand` compiles and runs a snippet. The template is fixed:

```csharp
using UnityEngine;
using UnityEditor;
using Periapsis.UnityIntegration;

internal class CommandScript : IRunCommand
{
    public void Execute(ExecutionResult result)
    {
        result.LogWarning("[Probe] {0}", PeriapsisHarness.Describe());
    }
}
```

Constraints that will bite:

- The class **must** be named `CommandScript` and be `internal`. `public` fails with an
  inconsistent-accessibility error.
- **It cannot reference `Periapsis.Sim` or `Periapsis.Data`.** The dynamic compiler does not
  reference those assemblies even though they are loaded at runtime. Anything typed `Vec3`, `Pose`,
  `BodyElevationSampler`, `DemoFreePlaySession` is off limits — including `var` bindings of them.
  `Periapsis.UnityIntegration` **is** available, which is why the harness returns `string`.
  Workaround when you genuinely need sim math: inline it over `Vector3`/`double`.
- **`System.Reflection` is rejected outright** ("unauthorized namespaces").
- **Use `result.LogWarning`, not `Debug.Log`.** Log-level entries are frequently not retrievable
  (§5). The tool then reports `UNEXPECTED_ERROR: Command was executed partially, but reported
  warnings` — that is **not a failure**; your output is in the message.

If you truly need sim types or reflection, a throwaway `#if UNITY_EDITOR` `[MenuItem]` script under
`unity/Assets/Periapsis/Scripts/_Scratch*.cs` compiles normally and can be invoked with
`Unity_ManageMenuItem`. **Delete it (and its `.meta`) before committing.** Note this triggers a
domain reload — see §4.

---

## 4. The change → test loop

After changing `sim/` or `data/`:

```powershell
powershell -File unity/sync-plugins.ps1     # Windows
./unity/sync-plugins.sh                     # macOS / Linux (or Git Bash)
```

then reimport `Assets/Periapsis/Plugins` in the Editor. **Skipping the sync is the classic mistake**
— the Editor keeps compiling against stale DLLs and your change simply is not there
(`unity/README.md` says the same thing; plan 039d lost a session to it).

Things that stall or lie in this loop:

- **Play mode paused blocks compilation.** `IsCompiling` stays true forever. Stop play mode.
- **Editing a `.cs` file during play mode triggers a domain reload**, which destroys the session.
  If someone paused the game so you could inspect it, *do not edit scripts* — measure first.
- **Reimporting a folder does not reliably trigger a recompile.** Import the individual `.cs` file,
  or force it:

  ```csharp
  AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
  UnityEditor.Compilation.CompilationPipeline.RequestScriptCompilation();
  ```

- **A DLL-only reimport is much less disruptive than a script edit**, so prefer sync + Plugins
  reimport when the user is mid-session.

---

## 5. Reading the console without fooling yourself

These are the failures that have actually produced false "it's clean" claims:

- **`Unity_ReadConsole`'s `FilterText` can match nothing and return zero rows**, which reads exactly
  like "no errors". A check that cannot fail is worthless. Fetch unfiltered and grep the output
  yourself.
- **`logTypes: "Log"` has returned zero entries while `Debug.Log` messages were plainly present** in
  an unfiltered fetch. Do not trust the type filter either.
- **The console returns only the most recent few hundred entries.** Early `Start()` logs scroll off,
  so *absence of your log line is not evidence it did not run*. This cost a full round trip chasing
  a flatten that had no log — the log existed, it had simply aged out.
- **Stale entries survive and keep their original timestamps.** After a reimport that did not
  recompile, the previous run's errors are still sitting there. **Clear the console before forcing a
  recompile** so fresh and stale are distinguishable.
- Prefer a **positive** check over an empty error list: run a snippet that constructs the new type or
  reads the new field. If the API is missing, it fails loudly.

---

## 6. Measuring geometry when the harness does not cover it

If you must measure by hand, the traps below are all ones this project has hit.

**Get the body transform from the site, not by name.** There is a `Spin` transform *per body*;
`FindObjectsByType` will hand you the wrong one. The chain is:

```
KSC_Site  <-  KSC (anchor)  <-  Spin  <-  <Body>  <-  SimHost
```

so `site.parent.parent` is the body. Taking the first `Spin` produced a pad radius of 31,209,010 m
instead of 600,140 m.

**World units near the focused vessel are true metres, but the body transform is not at a metric
distance** — the scene rescales with `WorldScale.Factor`. The focused vessel renders at the origin.
Do not derive "up" from the body transform's position; take it from the terrain patch normal, or
from the site.

**Convert world ↔ body-fixed with the existing helpers**: `BodyRenderer.BodyFixedToMeshLocal` and
`MeshLocalToBodyFixed`. Do not hand-roll the axis swap.

**Longitude has two conventions in this codebase** and they differ by 90°
(`BodyFixedFrame`'s own remarks warn about it; plan 039a hit it once and the runway work hit it
again). Measuring through the mesh frame, the sim's value is:

```
lon_sim = 90 - atan2(X, Y)      // degrees
```

**Always verify against a known value before trusting derived numbers.** The pad is the free one: if
your method does not reproduce `StockPadLatitudeDegrees` / `StockPadLongitudeDegrees`, your method is
wrong, not the data. That single check is what turned a week of wrong runway coordinates into a
correct one — and `docs/17 §7.1`'s tabulated 2427.8 m runway length served the same purpose as an
independent cross-check.

**Transforming the 8 corners of a local AABB over-estimates extent** for rotated or elongated meshes
(a runway "reached" 25 m below itself this way). Sample vertices instead when the number matters.

---

## 7. Before concluding "it is broken"

- **The space-centre build is progressive** (8 ms/frame, plus texture decoding). Only a few
  buildings exist for the first seconds. Wait for `BuildStructures done` in the console before
  reporting missing facilities — pausing immediately after launch shows 3 of 19.
- **The surface hold runs every frame.** A craft can be spawned at a perfectly correct radius and be
  pulled elsewhere before you look. If spawn and observation disagree, suspect the hold, not the
  spawn — plan 042b raised a spawn constant on a theory the hold overwrote every frame.
- **`Describe()` states when the session is null.** Numbers read before that are the raw spawn
  placement and mean nothing.

## Pitfall: `SetPrimaryAttitude` resets contact state (plan 159)

`DemoFreePlaySession.SetPrimaryAttitude` is a placement tool: it clears the hold and calls `ResetContactState`
(friction anchors, the settled pose and the landed/lift-off dwell timers). A harness autopilot that points the nose
with it every step keeps `IsLanded` false for as long as it does so, while the craft visibly stands on its legs.
Stop setting attitude once any contact is loaded (`LastContactSummary.LoadedContactCount + HullContactCount > 0`),
or steer through the controls instead.

## Sweeps: fly stock craft through the harness reports (plans 153–163)

Sweeping the stock craft through the end-to-end reports found more real defects in one night than targeted tests
did: engine groups cutting out at a booster burnout (153), a jetpack sinking a person through the pad (156), a
landed craft reloading at orbital speed (160) and coming back underground after a switch (161), solid motors
burning liquid fuel (162), dry engines lending gimbal torque (163). The recipe:

- `Launch(<stock name>, "pad"|"runway")`, then `AscentToOrbitReport()` (rockets), `TakeoffReport` / `Drive`
  (planes, rovers), `DeorbitAndLandReport` (chutes home), `SpawnVesselInOrbit(name, bodyId, alt, 0)` + `SwitchTo` +
  `PoweredLandingReport()` (landers on airless bodies), `Eva` + `MeasureEva`, `Quicksave` / `Quickload`, `SwitchTo`
  away and back across warps.
- Read the event lines, not just the outcome: a flame-out naming an engine that keeps burning, a planned thrust that
  does not match the engines left, a speed that equals the circular speed at that radius, parts lost without a stage.
- Rule out the craft before the game: several stock craft are payloads (`Orbiter 1A`, `Rover + Skycrane`) or carry
  reduced tank loads in the craft file itself; `Kerbal 2` is a sounding rocket by design.
- A miss in an orbital approach of ~6 m over 48 s is relative-orbit drift, not a docking fault.


## Terrain relief census (plan 256)

`PeriapsisHarness.TerrainRelief()` — in flight, after launch (the site flatten registers the procedural relief):
scans the home body on a 0.5° grid (lat ±80°) and returns the highest point and its location, counts of points
above 3 / 5 / 6.7 km, and the KSC slab height. Takes a few seconds. Use it to check any change to
`TerrainDetail` or the elevation map; pair with `BiomeCensus()` for the coastline (water vs below-sea-level).
