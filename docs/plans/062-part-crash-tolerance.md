# 062-part-crash-tolerance.md — Parts break when they hit too hard, the rest of the craft survives

**Status:** DONE (2026-10-02, squash-merged to `main`). Branch `062-part-crash-tolerance`. Researched 2026-10-01. Results in Outcome.

## Goal

A hard landing breaks the parts that take the hit, not the whole craft at once, and a gentle one breaks nothing.
A pod under its chute at 7 m/s lands intact. A rocket that comes down engine-first at 10 m/s loses its engine and
the tank above it, and the pod on top survives as a landed vessel. Anything coming in at 100 m/s is destroyed
outright. Each part's limit is the `crashTolerance` its own part file gives it, so a landing leg or gear can take
an impact that would break an engine. The flight HUD says what broke.

---

## Problem

### Observed
Today you can hit the ground at 79 m/s and walk away. Chutes, braking burns and landing legs are therefore
optional, and a landing is never at risk unless it is a near-ballistic impact.

### Current state
- **One threshold for the whole vessel.** `DemoFreePlaySession.LandSpeedThresholdMetresPerSecond` = 80 m/s
  (`sim/Presentation/DemoFreePlaySession.cs`, "~80 m/s is a short hop or a braked deorbit") is used in two
  places:
  - the terrain branch of `ApplySurfaceHold`, where `SurfaceRelativeSpeed` ≤ 80 sets `IsLanded` and anything
    faster sets `IsCrashed`;
  - `ConsumePendingFacilityContacts`, which passes it to `ObstacleContactResolution.Resolve`
    (`sim/Physics/ObstacleContact.cs`) as the crash threshold for every facility contact.
- **Crashed means inert, not destroyed.** `IsCrashed` freezes the vessel on the surface (`HoldOnSurface`), and
  every part stays on it and stays drawn. No code path removes a part from a vessel except `World.DecouplerSplit`
  and undocking.
- **Per-part limits are unread.** `crashTolerance` is listed among the `PART` keys in docs/01 (PART key set) and docs/09 §1
  (`mass`, `maxTemp`, `crashTolerance`, …) but nothing in `sim/` or `data/` reads it. `PartDefinition` exposes
  `SourceNode`, so the key is one lookup away.
  - The corpus carries the key in 558 `.cfg` files. A line-anchored `PART` header search finds 121 part files,
    114 with the key. The 7 without are the flag and the crew-on-EVA prefabs, none of which an editor craft
    contains. Values run from 4 to 325 m/s. The common ones: 12 (58 files), 7 (54), 8 (49), 50 (39), 15 (38),
    6 (33). The parts on a starter craft: pod 14, Mk16 chute 12, LV-T45 and LV-T30 7, FL-T400 tank 6, TD-12
    decoupler 6, LT-1 leg 12, small gear bay 50.
- **Which part touches is known only to the facility path.** `VesselCollisionShape.Derive` builds one
  `CollisionSphere` per part (the `PartExtents` level, from `DragCube.Extent`), centres relative to CoM in
  vessel-body frame. Unity's `VesselCollisionProbe` sweeps those spheres against facility geometry and reports
  `ObstacleContact`s, but `CollisionSphere` and `ObstacleContact` carry no part id, so the session cannot tell
  which part hit. Terrain contact does not use the spheres at all: it compares the CoM radius with
  `SurfaceQuery.ContactRadius` (origin-at-contact, a documented inconsistency at `PinToRadius`).
- **Dry mass is split by part count on staging** (known-bugs, plan 061). `World.DecouplerSplit` gives each
  piece `DryMassKg × parts-in-piece / total-parts`. Part destruction needs the same "take parts off a vessel and
  keep its mass right" step, so this plan fixes it too. `CraftAssemblyPart.MassKg` cannot be used: in flight it
  is the spawn-time wet mass (061 Outcome). Catalogue dry mass is the right figure, as `FlightStageAnalysis`
  already uses.

### Why this matters
Landing is half of every flight that comes back, and the reference punishes a bad one per part. Without it, the
chute work in 050/054 and the Δv work in 061 have no consequence on the ground.

---

## Solution

### A. Read the tolerance (data)
A small reader gives each part definition a crash tolerance in m/s from its `crashTolerance` key. A part without
the key, or with an unparseable value, gets a named fallback constant.
- The meaning, "the impact speed in m/s a part survives", is the community reading and is **[P]**. It is
  consistent with the value spread (gear 50, tanks 6), but no behavioural observation has confirmed it.
- File the observation as a new queue entry in `docs/observations/QUEUE.md`: drop a pod at measured speeds
  either side of 14 m/s in the reference and record which break.
- Fallback: 9 m/s, labelled **[H]**, a design constant close to the corpus median. No craft built from the
  editor catalogue should hit it, and a test reports the denominator of catalogue parts that do.

### B. Impact resolution (pure sim, new)
One pure function decides what an impact destroys. It has no Unity and no session state.
- **Inputs:**
  - the vessel's parts and their per-part collision spheres (now carrying the part instance id);
  - the attitude;
  - the surface-relative velocity and the angular velocity;
  - the impact normal: local up for terrain, the contact normal for a facility;
  - each part's tolerance;
  - ~~optionally, the instance id of the part a facility contact reported~~ (dropped, see Layers).
- **Per part:** the sphere's lowest point along the normal (height h), and its closing speed: the normal
  component of the CoM velocity plus ω × r at the sphere centre.
- **Layers.** Parts are grouped bottom-up along the normal into layers. A layer is every part whose h lies within
  a band of the lowest remaining h. The band is a named constant, 0.3 m, **[H]**, tuned by the acceptance cases.
  ~~For a facility contact, the first layer is the reported part's layer.~~ **Correction (2026-10-02, Editor
  roof drop):** the probe reports whichever sphere it swept first, not the part that touches. A stack dropped on
  the assembly building's roof at 11.1 m/s reported the tank; starting there skipped the engine below it, so the
  6 m/s tank broke while the 7 m/s engine survived and fell away as debris. The cascade now always starts at the
  lowest part along the contact normal, which already picks out the touching part for a roof or a wall.
- **Cascade.** Each layer, starting from the bottom:
  - Every part in the layer whose closing speed exceeds its tolerance is destroyed.
  - If any part in the layer survives, the survivors take the landing and the cascade stops.
  - If the whole layer is destroyed, the next layer is tested at the same closing speed, and so on.
  - Destroyed parts are treated as absorbing nothing. This is deliberately pessimistic and labelled **[H]**.
- **Output:** the destroyed instance ids, each with its closing speed and tolerance (for the HUD), and a verdict:
  nothing broke, partial, or total.
- Destroying a part does not destroy its children. It detaches them, and step C decides what they become.

### C. Remove parts from a vessel (World)
A new World operation removes a set of parts from one vessel and splits what is left into connected pieces.
- Its tree cut and component search share one helper with `DecouplerSplit`. The difference is that destroyed
  nodes are dropped instead of cut at an edge.
- **Primary piece:**
  - if the root part survives, the piece containing it;
  - otherwise, the surviving piece with the most catalogue dry mass. Ties are broken by root-first part order,
    for determinism.
- Tanks owned by destroyed parts are dropped, with their propellant. All other tanks follow their owner, as in
  `DecouplerSplit`. The activated-part ids and the chute state are partitioned the same way.
- **Dry mass by catalogue, for both operations.** The caller passes a dry-mass-by-instance-id lookup, built by
  the session from the part catalogue. Each piece's dry mass is the sum over its parts. When the lookup is
  absent (tests, placeholder craft), the old part-count share remains as the fallback, so existing callers keep
  working.
  - This closes the known-bugs entry "`World.DecouplerSplit` shares dry mass by part count".
- **Surviving non-primary pieces** keep the parent's position offset by their CoM, as in `DecouplerSplit`, with
  surface co-rotating velocity and situation `LANDED`. Block 4 first checks how a landed non-primary vessel is
  held today. If such a vessel cannot be held on the surface, it is removed rather than left to fall through the
  body, and that is recorded in known-bugs.

### D. Wire it into touchdown (session)
Both touchdown points call step B instead of comparing against the single threshold:
- the terrain branch of `ApplySurfaceHold`, with local up as the normal;
- `ConsumePendingFacilityContacts`, with the contact normal and the reporting part.

The outcomes:
- **Nothing broke:** today's landed path, unchanged.
- **Partial:** remove the parts (step C), rebuild the flight state from the new primary (the same rebuild staging
  does after `DecouplerSplit`), recompute the thruster, then take the landed path for the survivors.
- **Total:** today's `IsCrashed` path. The wreck still draws as today; hiding it is a Future Enhancement.

Some cases skip the per-part path:
- A vessel with no assembly parts, or no catalogue, keeps the 80 m/s rule. The constant stays, renamed in its
  doc comment as the fallback.
- The rails path (`AdvanceRailsCheckingContact`) goes through `ApplySurfaceHold`, so it is covered, with ω = 0.
- Pad spawn and the pad-deck hold are never impacts. They start landed, and the per-part path runs only on the
  transition from airborne to touchdown.

`CollisionSphere` and `ObstacleContact` each gain the part instance id. `VesselCollisionProbe` already knows
which sphere it swept, so it reports that sphere's id.

### E. Tell the player
On a partial or total outcome, `FlightMessage` shows one line, e.g. "Impact 10.2 m/s: LV-T45 engine, FL-T400
tank destroyed". The line uses part titles, falling back to part names, and has a "+N more" tail past three
parts. The debug overlay and `PeriapsisHarness.Describe` list the last impact's destroyed parts, closing speeds
and tolerances.

### F. Harness drop test
A new `PeriapsisHarness` entry places the active craft upright a given height above the terrain at the space
centre, with a given downward speed and zero ω. The acceptance cases are then reproducible, and measured
through the Unity MCP rather than by hand.

### Not changed
- **Origin-at-contact terrain pinning (`PinToRadius`).** The per-part path uses the spheres to decide *which*
  parts hit. *When* touchdown happens is still the CoM crossing the contact radius. The speed is the same at
  both moments on a vertical descent, so classification is unaffected. The burial inconsistency stays, as its
  own future plan.
- **Breaking force and torque, overheating, and splashdown-specific rules.** None of these is in scope.

---

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Parts/PartCrashTolerance.cs` | New | Read `crashTolerance` from a part definition, fallback constant |
| `sim/Physics/ImpactResolution.cs` | New | Pure layer cascade: destroyed ids, closing speeds, verdict |
| `sim/Physics/VesselCollisionShape.cs` | Modify | `CollisionSphere` carries the part instance id |
| `sim/Physics/ObstacleContact.cs` | Modify | `ObstacleContact` carries the part instance id of the swept sphere |
| `sim/World/World.cs` | Modify | Shared split helper; new remove-parts operation; dry mass by catalogue in both |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Both touchdown points use the cascade; dry-mass lookup passed to staging; last-impact record |
| `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs` | Modify | Report the hitting sphere's part id |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` (or the HUD owner) | Modify | `FlightMessage` line on a partial or total impact |
| `unity/Assets/Periapsis/Scripts/DebugOverlay.cs` | Modify | Last-impact lines |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | Drop-test entry; last impact in `Describe` |
| `sim.Tests/…/PartCrashToleranceTests.cs` | New | Reader and catalogue denominator |
| `sim.Tests/…/ImpactResolutionTests.cs` | New | Cascade cases |
| `sim.Tests/…/WorldRemovePartsTests.cs` | New | Split, primary choice, tanks, dry mass |
| `sim.Tests/…` (existing `DecouplerSplit` tests) | Modify | Dry-mass expectations by catalogue |
| `docs/observations/QUEUE.md` | Modify | New entry: `crashTolerance` meaning |
| `docs/plans/known-bugs.md` | Modify | Close the dry-mass entry; file anything Block 4 finds |

---

## Implementation Order

1. **Tolerance reader** and its tests, including the catalogue denominator.
2. **Part id on spheres and contacts**, then the probe change. Behaviour is unchanged at this step.
3. **`ImpactResolution`** and its tests (pure).
4. **World shared split helper.** Both operations use it, with dry mass by catalogue, and `DecouplerSplit`
   tests stay green after the dry-mass update. Then the remove-parts operation and its tests. Check how landed
   non-primary vessels are held (see C).
5. **Session wiring** at both touchdown points, the staging dry-mass lookup, and the last-impact record. Session
   tests cover the four outcomes.
6. **HUD message, overlay, harness drop test.** Run the plugin sync.
7. **In-Editor acceptance** with the harness and the MCP, then save/load of a partially destroyed craft.
8. **Docs:** the queue entry, known-bugs, and this plan's Outcome section.

---

## Verification

### Acceptance (harness drop test, upright, ω = 0, at the space centre on terrain)

| Craft | Speed | Expected |
|---|---|---|
| Mk1 pod + Mk16 chute | 7 m/s | Nothing breaks, landed |
| Mk1 pod alone | 13 m/s | Nothing breaks |
| Mk1 pod alone | 15 m/s | Pod destroyed, `IsCrashed` |
| Pod + FL-T400 + LV-T45 | 5 m/s | Nothing breaks |
| Pod + FL-T400 + LV-T45 | 10 m/s | Engine and tank destroyed; pod survives, landed, mass = pod dry mass |
| Same craft | 100 m/s | Total, `IsCrashed` |
| Same craft + 4 × LT-1 legs reaching below the bell | 10 m/s | Legs take it; nothing breaks |

The last row depends on the legs' spheres being lower than the engine's. If the extent-derived spheres put the
bell lowest, record the measured heights and file it; do not tune the band to hide it.

### Unit
- **Reader:** the key is read, the fallback applies when it is missing, and the catalogue denominator (how many
  editor parts use the fallback) is reported as N of M.
- **Cascade:**
  - single layer, both sides of the tolerance;
  - two-layer cascade;
  - mixed layer (one part breaks, one survives, cascade stops);
  - spin raising one side's closing speed;
  - a facility contact starting at the reported part's layer;
  - a separating velocity breaks nothing.
- **Remove parts:**
  - root destroyed → heaviest piece is primary;
  - a middle part destroyed → two pieces;
  - destroyed parts' tanks dropped;
  - dry mass sums to the survivors' catalogue dry mass;
  - activated ids partitioned.
- **`DecouplerSplit`:** a heavy upper stage with few parts gets its catalogue dry mass, not a part-count share.

### Regression
- Existing landing, crash, pad-deck, rover and facility-roof tests stay green. Craft without part data still
  use 80 m/s.
- Staging splits and 061's flight Δv rows are unchanged, except that physics mass now matches the HUD.
- Save, then load, a partially destroyed craft: the destroyed parts stay gone.
- Sim suite green; Unity compiles as C# 9.

---

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| `crashTolerance` meaning is [P], not observed | Medium | Queue entry; numbers isolated in one reader |
| Extent spheres are coarse; the wrong part may be lowest | Medium | Measure in the acceptance table and file it, do not tune the band to hide it |
| Pessimistic cascade (destroyed parts absorb nothing) | Low | [H], one place to change; matches the reference's feel of whole stacks breaking |
| Landed non-primary pieces may not be held on the surface | Medium | Checked first in Block 4; remove instead of letting them fall, and file it |
| Touchdown timing is CoM-based on terrain | Low | Speed unaffected on vertical descent; burial fix stays a separate plan |
| Changing dry-mass split alters existing staging tests | Low | Expected; update them to catalogue figures, keep the count fallback for callers without a lookup |

## Outcome

**Status:** DONE. Sim suite **1315/1315**. Every acceptance row below was run in the Editor on 2026-10-02 with
`PeriapsisHarness.DropTest` and read back with `DescribeImpact`, through the Unity MCP.

### How the rows were measured
- Craft were written by hand as `.craft` files (pod `mk1pod_v2`, tank `fuelTank`, engine `liquidEngine2_v2`,
  chute `parachuteSingle`, four `landingLeg1` surface-attached round the tank's lower end). They were launched on
  the pad with `Launch` into a throwaway game folder, so upright with zero spin.
- `DropTest(0.05, v)` puts the CoM 0.05 m above the contact radius 300 m off the pad, moving down at `v`. Then
  `StepSim(100, 0.005)` runs inside the same MCP call. **Stepping in the same call matters:** letting real frames
  run instead added 1–3 m/s of gravity before touchdown (a 12.5 m/s request measured 15.7 m/s right after a scene
  load) because Editor frames are long.
- The speed column is the **measured** closing speed from the impact record, not the requested one.

### Terrain acceptance

| Craft | Measured | Result |
|---|---|---|
| Pod + Mk16 chute | 7.25 m/s | Nothing broke, landed |
| Pod alone | 12.55 m/s | Nothing broke |
| Pod alone | 13.85 m/s | Nothing broke |
| Pod alone | 14.35 m/s | Pod destroyed, `IsCrashed` |
| Pod + FL-T400 + LV-T45 | 5.10 m/s | Nothing broke |
| Same | 10.05 m/s | Engine (7) and tank (6) destroyed; pod landed, dry 800 kg, total 840 kg, one vessel |
| Same | 100.05 m/s | Total: all three destroyed, `IsCrashed` |
| Same + 4 × LT-1 legs | 10.05 m/s | Nothing broke; landed on the legs (wheeled path, CoM 2.47 m up) |
| Same + 4 × LT-1 legs | 13.05 m/s | Legs (12), then engine and tank destroyed; pod landed |

The tolerance edge is sharp (13.85 survives, 14.35 breaks against 14). Sphere heights for the legs row (lowest point
from CoM along local up): legs −2.57 m, engine −2.01 m, tank −1.21 m, pod +0.50 m. So the legs are the first
layer, as the plan needed. The plan's draft Outcome listed the tank at 10 m/s; the FL-T400's `crashTolerance` is 6.

### Facility (roof) acceptance
`PlaceOverFacility("VehicleAssemblyBuilding", h)`, real frames, since facility contacts come from the Unity probe.

| Drop | Measured | Result |
|---|---|---|
| ~5 m above the roof | 11.06 m/s | Engine and tank destroyed; pod landed on the roof (resting surface 600,223.3 m) |
| ~50 m above the roof | 32.49 m/s | Total, `IsCrashed`; wreck stays on the roof |

### Save/load
Stack dropped at 10.05 m/s, quicksaved (`PeriapsisHarness.Quicksave`), quickloaded: one vessel, pod only,
dry 800 kg, landed. The last-impact record is session-only.

### Defects found by the Editor runs, fixed in this plan
1. **The building-crash early return.** On a total verdict from a facility contact, a `goto` landed on the
   "nothing moved" return, so `IsCrashed` was never set. The crashed branch now runs whenever `anyCrash` is set.
2. **The impact was undone the same step.** `StepPowered` read the inventory, ran the surface hold (where parts are
   removed), then wrote the pre-impact inventory back. The first 10 m/s drop left the pod at 2,550 kg dry with the
   tank's propellant. The inventory is now written before the surface hold, on both `StepPowered` paths.
3. **Facility cascade started at the reported part.** See the correction under Solution §B.
4. **Detached debris fell through the roof.** The engine from defect 3 ended 66 m below the roof, because nothing
   holds a non-primary vessel (`WorldVessel.Sit` is bookkeeping only). Per §C, impact debris pieces are removed.
   Known-bugs carries the follow-up.
5. **A roof wreck dropped to the terrain.** The crashed hold zeroed the resting surface every step, and the
   probe's support cast (starting inside the roof) reported nothing. The crash keeps the roof as its resting
   surface, and support reports are ignored while crashed.
6. **Titles were localization keys** (`#autoLOC_500442`). The session now takes the install's dictionary and
   resolves titles through `PartNameResolver`; repeated parts collapse to "4 × LT-1 Landing Struts".
7. **No-damage touchdowns had no speed**, so the "nothing breaks" rows could not be measured. `ImpactResult`
   carries the highest closing speed and terrain touchdowns record it. The HUD message still shows only when
   something broke.

### Harness changes
- `DropTest(height, speed, lateral)`: drops onto terrain 300 m off the pad, so not onto the pad deck, with height
  measured from the contact radius there.
- `DescribeImpact()`: vessels, parts, dry mass, spheres along local up, and the last impact.
- `Quicksave()` / `Quickload()`: the F5/F9 paths.
- `Launch` now always reloads the world scene, so a second launch from flight spawns the new craft.

### Behavioural changes
- `DecouplerSplit` now always creates a `ResourceInventory` for debris pieces, even without tanks (previously null).
- `World.RemoveParts` keeps the vessel record, emptied, when all parts are destroyed, so indices do not shift.
- The 80 m/s threshold remains for vessels without part data.
- Touchdown is still decided when the CoM crosses the contact radius (origin-at-contact, `PinToRadius`). The drop
  test starts at the CoM, so it measures the speed the cascade sees; a real descent touches down later than the
  geometry does, and picks up a little more speed on the way.

## Future Enhancements
1. Hide or remove a totally destroyed wreck, and add a "vessel destroyed — revert / space centre" prompt.
2. Explosion effect and sound at destroyed parts.
3. Breaking force and torque (`breakingForce`, `breakingTorque`) for joints under load.
4. Overheat destruction through `maxTemp`, alongside chute heating (known-bugs, 050).
5. Splashdown rules, and impact on non-primary vessels (falling debris).
6. Terrain pinning by the lowest sphere instead of the origin (the `PinToRadius` inconsistency).
