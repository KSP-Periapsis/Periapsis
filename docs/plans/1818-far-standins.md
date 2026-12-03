# 1818: FAR (Ferram Aerospace Research) stand-in gaps from the census

**Status:** partly done (branch `1818-far-standins`, not pushed). Two of the four census items are fixed; two are traced to a
next gap and stay open.

## Problem

Plan 1815's census (`docs/plans/1815-mod-log-census.md`) lists four Ferram Aerospace Research errors that come from the native
host's stand-ins rather than from the mod: a missing `Part` transform lookup, a list index error in the settings module, null
references in the flight GUI, and an `AnimationCurve` key member the stand-in lacks.

## Reproduction (this branch's head, before any fix)

Install copy: all non-stock GameData folders enabled (`PERIAPSIS_MODHOST_NATIVE_MODS`), `PERIAPSIS_MOD_LOG=info`, `-harness launch`,
`--max-fps 30`. The launch run's harness JSON holds the grouped counts (`modExceptions`, total 174 for all mods).

| FAR error (launch JSON, before) | Count | Note |
|---|---|---|
| `FARFlightGUI.FlightGUI.FixedUpdate` NullReference | 10 (muted after 10 frames) | census said 20 |
| `FARFlightGUI.FlightGUI.LateUpdate` ArgumentNull (Linq source) | 10 | census said 20 |
| `FARFlightGUIDrawer.OnGUI` NullReference (`MainFlightGUIWindow`) | 10 | census said 20 |
| `ExactCurve..ctor` MissingMethodException (`Keyframe.get_weightedMode`) | 2 + 1 + 1 = 4 in the JSON | the log showed 38 in the census; the JSON groups show 4 |
| `FARKSPAddonMainMenuSetup.Start` ArgumentOutOfRange (`List.get_Item`, from `FARSettingsScenarioModule.OnLoad`) | 1 | census said 70 for `FARAeroPartModule.Start`; no such entry in this run |
| `Part.FindHeirarchyTransform` MissingMethodException (rebuild coroutines) | 0 | census said 110 on launch; no such entry in this run |
| `FARVesselAero.FixedUpdate` KeyNotFound | 1 | not in the census |
| `VehicleExposure.Awake` NullReference (`Exposure.Debugger.get_Material`) | 1 | not in the census |

The census counts for items 1 and 2 are not reproduced by this launch run. They may come from the editor scene (the part sweep),
which this plan did not rerun.

## Fixes

1. **`Part.FindHeirarchyTransform` (census item 1).** Added to the stand-in `Part` (`modhost/Stubs/Assembly-CSharp/World.cs`) as a
   static, with the same null guard as the original helper on `InternalProp`. Engine-public member; generic.
2. **`Keyframe` weights and `weightedMode` (census item 4).** `inWeight`, `outWeight`, `weightedMode` and the `WeightedMode` enum,
   and the six-argument constructor, in `modhost/Stubs/UnityEngine.CoreModule/Curves.cs`. Generic.
   After this fix the `weightedMode` MissingMethodException is gone from the launch run. The `ExactCurve` path then runs further and
   throws a `KeyNotFoundException` in `FARDebugAndSettings.Start`, which the census did not list (see open items).
   Test: `modhost/Tests/FarStandInTests.cs` (2 cases, both pass).

## Open (not fixed in this plan)

- **Settings module list index (census item 2).** `FARSettingsScenarioModule.OnLoad` calls `List.get_Item` from the main menu's
  default-module path with an empty node. Reading FAR's public source (call sites only) shows the preset list is built with six
  entries before `presets[index]` with the default index 4, so the index cannot be simply out of range on the list the source
  names. A runtime trace of the full inner stack is needed; the harness log caps identical exceptions at 20 and the JSON keeps only
  the top frame. Not traced in this plan.
- **Flight GUI null references (census item 3).** Three 10-frame muted entries (`FlightGUI.FixedUpdate`, `LateUpdate`,
  `FlightGUIDrawer.OnGUI`). Not traced.
- **FAR does not compute aero in the launch scene.** The launch log reads `Disabling FARVesselAero on vessel due to no
  FARGeometryModules on board` and `Voxel Volume was infinity; ending voxelization`. So the stock Kerbal X flight does not use FAR's
  aerodynamics. The install-tier test `FerramAerospaceFromDllTests.The_mod_voxelises_a_plane_and_computes_its_lift_and_drag` fails on
  this branch with two `FARVesselAero` instances in the process (`Assert.Single`), so the mod's lift and drag against ours was not
  measured here.

## Tests

- `FarStandInTests` (2 cases) pass.
- Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` with the reference install: Data 1335 passed, ModHost
  Native 133 passed, Sim 6188 passed with 1 skipped. Three `Passed!` lines, no failures.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `FerramAerospaceFromDllTests` (install tier, mod corpus = install copy): 10 of 11 pass; `The_mod_voxelises_a_plane_and_computes_its_lift_and_drag` fails (above). Not fixed here.

## Outcome

Mod exceptions on the launch run: 174 before, 171 after (FAR entries: the four `ExactCurve` MissingMethodException groups are gone;
one KeyNotFoundException appears behind them). The editor scenario was not rerun.

## Round 2: FAR flies (branch `1818-far-standins`, commits 9ec5f871, 50548af4, e371de3d, 210ecf74)

**The geometry gap was the run setup, not the stand-ins.** FAR's `FOR[FerramAerospaceResearch]` patch (`_FARPartModule.cfg`) adds
`GeometryPartModule` and `FARAeroPartModule` to every part, and the database applies it (`e371de3d`: 555 of 565 stock parts carry
`GeometryPartModule` after the patch). The flight's part definitions had no such node, because the database's mod set comes from
`-mods` (or the saved set, `BootFlow.Mods`), and a run that sets only `PERIAPSIS_MODHOST_NATIVE_MODS` leaves the patch gated out. The
launch log's "Disabling FARVesselAero ... no FARGeometryModules" and "Voxel Volume was infinity" were that. With `-mods <all non-stock>`
the geometry modules attach, FAR voxelises the craft and no "Disabling" line appears.

**Voxel test.** The census base fails the same way (`Assert.Single` over `FARVesselAero`: the editor's stand-in vessel, with no parts,
carries its own instance). The test now selects the instance on the active vessel (`50548af4`, `210ecf74`).

**Wing outline.** FAR's `WingGroup.ModelOutline` reads `Mesh.isReadable`, which the stand-in lacked; it threw MissingMethodException and
no wing panels were made. `Mesh.isReadable` is `true` for a stand-in mesh (`9ec5f871`). The voxel test's exception count fell from 42 to 2.

**Voxel test numbers** (install copy, 1,000 m, 100 m/s, AoA 0 / 5 / 10, the same craft as ours; FAR's force split as the test does):

| AoA | FAR lift kN | FAR drag kN (test sign) | FAR body (non-wing) lift kN | ours lift kN | ours drag kN |
|---|---|---|---|---|---|
| 0 | 0.3 | -13.7 | 0.2 | 30.7 | 21.1 |
| 5 | 6.4 | -71.8 | 0.5 | 164.1 | 38.7 |
| 10 | 22.6 | -129.0 | 1.5 | 293.4 | 79.3 |

FAR voxelises the craft (250,000 voxels, 48 aero sections). **FAR does not match ours yet:** its lift is about 8 % of ours at AoA 10 and
its drag has the opposite sign to ours at the test's convention, with a larger magnitude. The wing panels still contribute little
(body lift near zero). Not resolved here.

**Still open:**
- A `NullReferenceException` in `KSPCommunityFixes.KSPObjectsExtensions.HasModuleImplementingFast<T>(Part)`, called from
  `FARVesselAero.VesselUpdate` (2 occurrences per voxel test). The KSPCommunityFixes source is not reachable from here; not traced.
- The settings-module index error (`FARSettingsScenarioModule.OnLoad` -> `List.get_Item`) and the flight-GUI null references: not
  traced in this round. A new one: `FARAeroStress.DetermineStressTemplate(Part)` -> `List.get_Item` (70 in the launch JSON, the census's
  `FARAeroPartModule.Start` item); FAR's source for that method is not reachable from here.
- A `GeometryPartModule` rebuild coroutine index error (`DoRebuildMeshFlight`, 21 + 21) and TweakScale null references inside it.

**Launch numbers, census setup (`-mods <all non-stock>`):** 421 mod exceptions in total (the earlier run without `-mods` had 171). The
FAR groups now include the census's `FARAeroPartModule.Start` (70), the GUI nulls (20 + 20 + 10) and the rebuild coroutines (21 + 21 +
8 + 5 + 5 + 4 Restock/TweakScale). The `FindHeirarchyTransform` coroutines of the census do not appear, so the earlier fix is in force.

**Tests:** `FarStandInTests` 3 cases pass. Quick tier with the reference install: Data 1335, ModHost.Native 134, Sim 6188 (1 skipped),
all `Passed!`. `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors
(the solution build had one xUnit analyzer warning from the test edit, fixed in `210ecf74`). `FarGeometryPatchTests` (install tier,
mod copy) passes.

## Round 3: FAR's force frame (commit `ea85cbd6`)

**Frame and sign.** The stand-in world is the inertial frame with Y and Z swapped (`NativeWorld.ToWorld`: (x, y, z) to (x, z, y)); the
active vessel's transform carries its attitude in that world. FAR's `srf_velocity` (the provider's `ToWorld(SurfaceVelocity)`) is that swap:
world (-86.1, 0.0, -50.8) against the sim's inertial airflow (-86.1, -50.8, 0.0) at 100 m/s. So FAR's airflow is right. The test mapped
FAR's world forces through the craft's attitude instead of the swap, which turned them by a rotation; that is the cause of the negative
drag and the 8 % lift. Fixed in the test (`ToInertial` is the swap). `atmDensity` 1.0846 kg/m³ and `dynamicPressure` 5.42 kPa agree with ours.

**Numbers after the fix** (1,000 m, 100 m/s; FAR lift and drag, kN, with drag positive when opposing motion; ours from the same breakdown):

| AoA | FAR lift | FAR drag | ours lift | ours drag | FAR/ours lift | FAR/ours drag |
|---|---|---|---|---|---|---|
| 0 | 14.8 | 1.9 | 30.7 | 21.1 | 0.48 | 0.09 |
| 5 | 80.1 | 5.9 | 164.1 | 38.7 | 0.49 | 0.15 |
| 10 | 142.8 | 15.5 | 293.4 | 79.3 | 0.49 | 0.20 |

Wing panels carry most of the lift (total minus the non-wing body: 14.5 / 75.7 / 134.7 kN at AoA 0 / 5 / 10); the earlier "wings add
nothing" was the frame error. FAR's wing modules get the airflow and density (`rho` 1.0846, `S` 1.82 m² on the first panel, `Cl` and `Cd`
non-zero). **Target not met:** FAR lift is about half of ours (factor 2.0) and FAR drag is 5 to 7 times below ours. Not resolved; the
remaining causes are not traced (FAR's source for the wing coefficients is not reachable from here).

**Does FAR's force reach the sim?** Not by default. The sim applies a hosted aerodynamics mod's load only with
`ExternalModules.ReplaceAerodynamics` on (opt-in, `DemoFreePlaySession.cs` near 6108); the craft flies on our numbers. With that switch
on, `NativeModuleProvider.CollectAeroForces` hands the mod's world-space force to the sim as if it were assembly-frame (`ForceAssembly`),
and the sim maps it from assembly to body. Since the world is the swap of inertial, not the assembly frame, that path has a frame error
of its own. Not fixed in this round.

**Stress and rebuild index errors (captured stacks):**
- `FARAeroPartModule.Start` -> `FARAeroStress.DetermineStressTemplate(Part p)` -> `List<T>.get_Item` (ArgumentOutOfRange). The census's
  70. FAR's source for this method is not reachable; the cause is not traced. Its stress templates come from `FARAeroStress.cfg`.
- `GeometryPartModule.DoRebuildMeshFlight` coroutine: `List<T>.get_Item` (21) and `TweakScale.IsPartMatchesPrefab` NullReference (21). The
  host's digest logs only the top frame of a repeated coroutine exception, so the inner frames of the rebuild are not in the log. Capturing
  them needs a change to the host's logging (not made here).
- `FARSettingsScenarioModule.OnLoad` -> `List<T>.get_Item` and the flight-GUI nulls: not traced in this round.

**Tests:** the voxel test's numbers as above (`exceptions 2`: the KSPCommunityFixes `HasModuleImplementingFast` null reference and a
test-fixture file). Quick tier with the reference install: Data 1335, ModHost.Native 134, Sim 6188 (1 skipped), all `Passed!`.
`dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Round 4: the mod's loads reach the sim (commits `d3a57d39`, `de85b6fc`)

**Frame (`NativeModuleProvider.CollectAeroForces`).** The provider passed the mod's world-space force and torque to the sim as
assembly-frame loads. The stand-in world is the inertial frame with Y and Z swapped, so they now go to inertial by that swap and then to
assembly (`ExternalVesselState.InertialToAssembly`); the sim maps them back to the body. The torque takes the same map (the swap is a
reflection, and the sim negates the torque after its own map, as for every torque).

**Switch.** `ExternalModules.ReplaceAerodynamics` was set only by `PERIAPSIS_MODHOST_NATIVE_AERO=1`. It is now on while the native
layer runs, and `PERIAPSIS_MODHOST_NATIVE_AERO=0` turns it off. This is generic: a step with no mod load keeps our aerodynamics, so a mod
set with no aerodynamics mod flies as before. The test-created providers never set it, so the earlier FAR tests flew our aerodynamics;
the flight test sets it explicitly.

**No double forces.** `VesselAeroSampler` returns the external load before it samples ours when one is present (the branch at its top),
so the craft gets the mod's forces and not ours on top.

**Take-off flight (`FarFlightTests`, install tier, both ways).** Aeris 4A on the runway, full throttle (the stage press first), stability
assist on, the nose pulled from 60 m/s:

| run | lift-off speed | altitude above start | what happens after |
|---|---|---|---|
| our aerodynamics (reference) | 153 m/s | 1.4 m | lands on the ground at 76 s (altitude -38 to -69 m, speed to 3.5 m/s) |
| FAR's forces (replace on) | 222 m/s | 1.5 m | at 66 s the craft is at 0.5 m; at 68 s -9 m at 246 m/s; at 70 s -67 m with speed 0, frozen to 90 s |

Loads were applied in the FAR run (`loads applied True`). FAR lifts off at a higher speed, which fits its lower lift. **The climb is not
achieved in either run.** The pull release at 5 m never triggered (the craft did not reach 5 m); the loss at 68 to 70 s is not traced: the
speed reads zero and the altitude is fixed, which looks like a crash or a removed vessel rather than aero. Open.

**Not measured this round:** level-flight AoA at 150 m/s (the craft did not hold a level flight in either run).

**Tests:** `FarStandInTests` 3 pass. Quick tier with the reference install: Data 1335, ModHost.Native 134, Sim 6188 (1 skipped), all
`Passed!`. `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Round 5: level flight and take-off on the fixtures (commit `566db974`)

`FarFlightTests` now flies the Aeris 4A the way the existing fixtures do: `Plane355` placement (gear up, the stability assist, a
speed-holding throttle) for level flight, and `Brakes357`'s runway session (the stage press, full throttle) for the roll. Each run prints
its numbers and the session's crash record (`IsCrashed`, `LastImpact`).

**Level flight, 150 m/s at 1,000 m, 60 s (replace aero off / on):**

| aero | trim AoA (12 to 60 s) | altitude over 12 to 60 s | sink rate, ends |
|---|---|---|---|
| ours | 2.9 deg | 520 to 894 m (falls 375 m) | about 8 m/s |
| FAR | 5.1 deg | 107 to 778 m (falls 671 m) | about 15 m/s |

Neither holds altitude. FAR needs about 2.2 degrees more AoA for the same trim, consistent with its lower lift. The speed held at 156 to
168 m/s in both.

**Take-off roll (full throttle, stage press, pitch pull 0.2 from 70 m/s, release at 2 m):**

| aero | lift-off speed | after lift-off | end state |
|---|---|---|---|
| ours | 151 m/s | climbs to 15 m at 82 s (217 m/s), then accelerates to 338 m/s at full throttle, dives | impact at about 88 to 94 s, tumbles, rests 68 m below the start |
| FAR | 199 m/s | at 70 s 1.6 m, 237 m/s; 72 s -12 m; 74 s -40 m at 330 m/s; 76 s tumbles (AoA 158 deg) | impact (closing 35.5 m/s, nothing broke) at about 74 to 76 s, rests at -68 m from 86 s |

**The 68 to 70 s loss, traced:** not a vessel removal. The sim records a ground impact (`LastImpact`: closing 35.5 m/s, "nothing
broke") and the craft tumbles and comes to rest 68 m below its start height. `IsCrashed` stays false: the craft is not destroyed, only
on the ground at rest. The cause of the dive is the test's pilot: full throttle with no pitch hold after lift-off, so the craft
accelerates and the nose drops. Our aero does the same (the first impact at about 88 s). The pilot is not yet a good one; the take-off
needs a throttle and pitch hold after lift-off before its numbers mean more.

**Tests:** quick tier with the reference install: Data 1335, ModHost.Native 134, Sim 6188 (1 skipped), all `Passed!`.
`dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
