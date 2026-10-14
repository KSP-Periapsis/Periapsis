# 070-reentry-heating.md — Parts heat up in atmospheric flight and burn up when they get too hot

**Status:** DONE (2026-10-04). Branch `070-reentry-heating`. Outcome below.

## Goal

Coming back from space is dangerous. A capsule that re-enters blunt end first, heat shield leading, glows hot and
survives. The same craft re-entering steeply, or nose-first with a tank or engine leading, loses the leading part
to heat, and the HUD says which part overheated. A normal climb to orbit never overheats anything. The flight HUD
shows how close the hottest part is to its limit. Part temperatures survive a quicksave/quickload, and time warp
neither loses heat nor destroys parts on rails.

---

## Problem

### Observed
Re-entry has no consequence. Any craft can hit the atmosphere at orbital speed in any attitude and arrive intact.
Heat shields, attitude during re-entry and re-entry angle do not matter, so returning from orbit is only a
landing problem (plan 062).

### Current state
- **`sim/Thermal/ThermalModel.cs`** is a per-vessel lumped model: one temperature, `P = k·ρ·v³·A − εσAT⁴`, explicit
  Euler, a sticky `IsFailed` flag that destroys nothing. `k = 1e-4` is a test constant with no stated basis.
  `ThermalState` / `ThermalProfile` are its records.
- **Callers:** only `PoweredPhysics.StepCoastThermal` (`sim/Physics/PoweredPhysics.cs`) and the headless tool
  (`tools/Headless/Program.cs`). The interactive session (`sim/Presentation/DemoFreePlaySession.cs`, `Step` →
  `StepPowered`) never calls either, so in the Editor no part ever has a temperature.
- **Per-part limits are unread.** `maxTemp` and `skinMaxTemp` are listed among PART keys (workshop
  `format-docs/01` §PART key set, `format-docs/09` §2.7 and the PART pairs table) but nothing in `data/` or
  `sim/` reads them. `PartDefinition.SourceNode` makes them one lookup away, exactly as `crashTolerance` was for
  062.
- **Preliminary corpus counts** (file-level `grep` over `GameData/**/*.cfg`, *not* PART-anchored — the spec step
  must redo these with a PART-anchored census and a denominator): `maxTemp` 556 files, `emissiveConstant` 218,
  `thermalMassModifier` 133, `heatConductivity` 78, `skinInternalConductionMult` 77, `heatProduction` 58,
  `skinMaxTemp` 32. The most common `maxTemp` lines carry a trailing comment such as `maxTemp = 2000 // = 3600`;
  `format-docs/01` (line ~76) already shows this form. Which number is the effective value must be settled by the
  config spec (the parser yields the value before `//`), not assumed here.
- **Global thermal configuration** exists in the install's `Physics.cfg`, documented in `format-docs/09` §2.7:
  `newtonianConvectionFactorBase`, `newtonianConvectionFactorTotal`, `machTemperatureScalar` (21),
  `machTemperatureVelocityExponent` (0.75), `thermalMaxIntegrationWarp` (100), `analyticLerpRateSkin` /
  `analyticLerpRateInternal`, `convectionFactorSplashed`. The *shape* of the shock-temperature relation is
  **[C as config documentation]**; how the reference combines it with the other keys is not documented and is
  not to be reconstructed.
- **Per-part aero exists.** `VesselAeroSampler` samples each part's drag cube and `DragOcclusion.Compute`
  (plan 048) yields per-part occlusion along the flow. That is the shielding signal: a part hidden behind
  another is not exposed to the flow.
- **Part removal exists.** Plan 062 added `World.RemoveParts` (dry mass by catalogue, debris pieces per 064/067),
  `ApplyImpactResult` in the session, and `FormatImpactMessage` for the HUD.
- **Per-vessel state persistence pattern exists.** Plan 051 saves chute state as a `PERIAPSIS_PARACHUTE_STATES`
  node (`sim/Save/FlightSave.cs`, `ExtractParachuteStates`) and `World.SetParachuteStates` keeps it on the
  `WorldVessel` record, partitioned on staging and part removal.
- **Known-bugs:** "Chute heating and destruction not modelled — [deferred, 050]" (`docs/plans/known-bugs.md`).

### Why this matters
Re-entry is the second half of every orbital flight. Without heat, attitude control on re-entry, heat shields and
re-entry angle are cosmetic, and the 062 landing work is the only thing that can go wrong on the way home.

---

## Solution

### Design stance
This is an **engineering model, not a reproduction.** The reference's thermal behaviour is not documented in the
shipped data beyond `Physics.cfg` comments and per-part keys. We design our own model, read every per-part number
we can from the files, and tune the few designed constants against acceptance cases measured in the Editor.
Every number in code carries a label:

| Number | Source | Label |
|---|---|---|
| Part temperature limit (`maxTemp`, `skinMaxTemp`) | part `.cfg` | value **[C]** once specced; meaning "destroyed above this, in K" **[P]** |
| `emissiveConstant`, `thermalMassModifier`, `heatConductivity`, `heatProduction` | part `.cfg` | values **[C]**; how we use them **[H]** |
| `machTemperatureScalar`, `machTemperatureVelocityExponent`, `thermalMaxIntegrationWarp` | `Physics.cfg` | values **[C]**; shock-temperature shape **[C as config documentation]** |
| Convective coefficient scale, specific heat per tonne, conduction scale, engine heat scale, fallbacks | designed | **[H]**, tuned by acceptance |
| Ambient / starting temperature | designed (atmosphere temperature where available, else a space floor) | **[H]** |

### A. Spec step (workshop, before code)
The thermal PART keys get a short specification section in the workshop's `format-docs/` (extending the PART key
set in `01` and the PART pairs table in `09`), written under `04-specification-standard.md`:
- PART-anchored census with denominators: how many part files carry each key, value distributions, how many
  carry the trailing `// = N` comment, and the parser's effective value for those lines.
- Key presence per key, the parts lacking `maxTemp` (expected: flag / crew prefabs, as with `crashTolerance`).
- Derived only from the bytes of the shipped `.cfg` files via `census.ps1` / a small `muprobe`-style mode. No loader
  reading, no decompiled source. Meanings stay **[P]/[H]**; an observation entry goes in
  `docs/observations/QUEUE.md` (heat a part in the reference until it breaks, record the temperature shown).
- The implementer copy under `Periapsis/docs/` is refreshed afterwards.

### B. Read the thermal keys (data)
A reader gives each `PartDefinition` a thermal description: limit, skin limit if present, emissivity, thermal mass
modifier, conductivity, heat production. Missing or unparseable keys fall back to named constants:
- **Limit fallback:** 2000 K **[H]**, the corpus's most common `maxTemp` value; a test reports "N of M catalogue
  parts use the fallback".
- **Effective limit:** the lower of `maxTemp` and `skinMaxTemp` when both are present, since we keep one
  temperature (see C). Labelled **[H]**.
- Emissivity fallback 0.4, modifiers fallback 1.0 **[H]**.

### C. Per-part thermal model (pure sim, rework `sim/Thermal/`)
One temperature per part (a lumped skin). Two temperatures per part (skin + internal, `format-docs/09` §2.7) is a
deliberate deferral: it doubles state and tuning for no gameplay difference we can observe yet.

Per part, per physics step:
- **Heat capacity** = part mass (catalogue wet mass at the instant, or dry mass if simpler) × designed specific
  heat × `thermalMassModifier`.
- **Convective heating** toward a recovery temperature. The recovery temperature is the ambient temperature at low
  speed and approaches the `Physics.cfg` shock temperature (`machTemperatureScalar · v^machTemperatureVelocityExponent`)
  at high speed, blended over a mach band (`format-docs/09` §2.7 item 2 names 2–5; we use that band, **[H]**).
  Heat flow = designed coefficient × f(density, speed) × exposed area × (recovery − T). Using a recovery
  temperature means a part can never be heated past it, which keeps the model bounded and stable at large steps.
- **Exposed area** per part = its drag-cube area facing the flow × (1 − occlusion) from `DragOcclusion` / the
  sampler. Leading parts are exposed; parts in their shadow are shielded. This is the same data the 048 drag
  already uses, so heating and drag agree on which part leads.
- **Radiative cooling** εσA(T⁴ − T_amb⁴), with A the part's total drag-cube area.
- **Conduction** between parts connected in the assembly tree: designed coefficient × mean `heatConductivity` ×
  (T_a − T_b). This smooths heat from a hot leading part into its neighbours. Integrated so that the total heat
  exchanged sums to zero (a test pins this).
- **Engines:** an active engine adds throttle × `heatProduction` × designed scale to its own part **[H]**. Kept in
  the plan because a full-tank burn must not overheat anything (acceptance case), and that is only testable if
  engine heat exists. A named switch lets it be zeroed if tuning fails; that outcome is recorded, not hidden.
- **Integration:** semi-implicit per part (implicit in the convective and conductive linear terms, explicit
  radiation), substepped if the step exceeds a designed maximum, so physics warp ×4 is stable.
- **Output per step:** new temperatures plus the list of parts whose temperature exceeds their limit.

The existing `ThermalModel.Step` / `StepCoastThermal` stay for the headless tool and its tests; the new per-part
model sits beside them. Retiring the vessel-lumped model is a future enhancement, not this plan.

### D. State and persistence
- `WorldVessel` gains an optional per-instance-id temperature map, partitioned by `DecouplerSplit` and
  `RemoveParts` the same way chute state is (destroyed parts dropped).
- Missing map ⇒ every part at ambient. A new vessel spawns at ambient.
- `FlightSave` writes a `PERIAPSIS_PART_TEMPERATURES` node per vessel and reads it back, mirroring
  `PERIAPSIS_PARACHUTE_STATES` (plan 051). Old saves without the node load at ambient.

### E. Session wiring and destruction
- `StepPowered` runs the per-part thermal step after aero is sampled, using that step's per-part exposure, the
  atmosphere sample and the active engines.
- Overheated parts are destroyed through the 062 path: a thermal analogue of `ApplyImpactResult` formats the
  message first, calls `World.RemoveParts`, rebuilds flight state, recomputes the thruster. Debris pieces follow
  the 064/067 rules. A destroyed root follows the existing "heaviest surviving piece" rule.
- If every part overheats, the vessel is destroyed exactly as a total impact is.
- At most one destruction batch per step; parts crossing in the same step go together.
- **HUD message:** "<Part title> overheated" (plural form for several parts), using the same message channel and
  `maxParts` truncation as `FormatImpactMessage`, via a sibling formatter.

### F. Time warp
- **Physics warp:** the thermal step runs on the warped step with substeps (C). Destruction behaves as at ×1.
- **Rails warp** (vacuum only, since rails handoff is already forbidden in atmosphere): temperatures relax
  analytically toward ambient (exponential approach, using `analyticLerpRateSkin` as the rate **[H]** on how the
  key is used). **No part is destroyed on rails**; a part above its limit when going on rails is clamped below
  it. Above `thermalMaxIntegrationWarp` the analytic path is used even if physics would allow stepping.
- Non-active vessels (debris) are not heated in this plan; they keep their stored temperatures. Recorded as a
  future enhancement.

### G. Readout
- **HUD:** a compact "Heat" indicator showing the hottest part's temperature as a fraction of its limit, hidden
  below 50 %, amber from 50 %, red from 80 %. One line, in the flight HUD near the existing messages.
- **Debug overlay** (`DebugOverlay`): per-part list of temperature, limit and exposed fraction, hottest first.
- Part glow / re-entry plasma visuals are out of scope (future enhancement; `format-docs/09` §2.7 notes the
  shader bindings).

### H. Harness additions
`PeriapsisHarness` gains:
- **`PlaceOnReentry(altitudeMetres, speedMetresPerSecond, flightPathAngleDegrees, attitude)`** — put the active
  craft on a trajectory with the given surface-relative speed and descent angle above the current body, attitude
  one of retrograde / prograde (nose first) / as-is.
- **`DescribeThermal()`** — per part: title, instance id, T, limit, exposed fraction, net heat flow; plus the
  hottest part and its ratio.
- **`RunUntil(...)`-style helper or a loop over `StepSim`** that records peak temperature per part and the list
  of overheat events until landed/crashed/a time limit, returned as text.
- **`SetPartTemperature(instanceId, kelvin)`** — for save/load and HUD checks.

### Chutes
Chute parts heat like any other part using their own `maxTemp`. The canopy-specific keys (`chuteMaxTemp` and
friends) stay unread; the known-bugs entry stays open and is updated to say the part body now heats.

---

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `../format-docs/01-config-container-format.md`, `../format-docs/09-simulation-core.md`, `../format-docs/00-project-plan.md` | Modify (workshop) | Thermal PART key census and spec (A) |
| `docs/` implementer spec copy | Modify | Refresh from workshop after A |
| `docs/observations/QUEUE.md` | Modify | Observation entry for the meaning of `maxTemp` |
| `data/Parts/PartThermal.cs` | New | Read thermal keys with fallbacks (B) |
| `data/Config/` physics-config reader (existing or new small type) | Modify/New | Read the `Physics.cfg` thermal values (A/C) |
| `sim/Thermal/PartThermalModel.cs` | New | Per-part heating, cooling, conduction, engine heat, integration (C) |
| `sim/Thermal/ThermalModel.cs` | Modify (doc only) | Point to the per-part model; state it is the headless lumped model |
| `sim/World/World.cs` | Modify | Temperature map on `WorldVessel`, partition in split/remove, setter |
| `sim/Save/FlightSave.cs` | Modify | `PERIAPSIS_PART_TEMPERATURES` read/write |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Thermal step in `StepPowered`, overheat destruction, rails relax, accessors for HUD |
| `unity/Assets/Periapsis/Scripts/FlightMessage.cs` (or HUD script that shows impact messages) | Modify | Heat indicator |
| `unity/Assets/Periapsis/Scripts/DebugOverlay.cs` | Modify | Per-part thermal list |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | H harness members |
| `tests/…/PartThermalTests.cs`, `PartThermalModelTests.cs`, `WorldThermalStateTests.cs`, `FlightSaveThermalTests.cs` | New | Unit tests |
| `docs/plans/known-bugs.md` | Modify | Update chute heat entry; add any deferrals |

---

## Implementation Order

1. Spec step A in the workshop (census, spec text, project-plan update). Blocks 2+ may start in parallel only on
   the assumption that the effective `maxTemp` value is the one before `//`; block 2 is revisited if A disagrees.
2. Data reader B with tests, including the catalogue fallback denominator.
3. Pure model C with unit tests (no session).
4. World state + save/load D with tests.
5. Session wiring E and warp F.
6. HUD, overlay and harness G/H; `sync-plugins.ps1`.
7. Tune the designed constants in the Editor against the acceptance cases; record final values and the measured
   numbers in an Outcome section of this plan.

---

## Verification

### Unit (sim, no Unity)
- **Reader:** key read; missing → fallback; `skinMaxTemp` lower than `maxTemp` wins; corpus-backed denominator
  of fallback users ("N of M"), skipped without a corpus.
- **Bounded:** a part in a constant flow never exceeds the recovery temperature, at any step size up to the
  designed maximum.
- **Vacuum cooling:** no atmosphere ⇒ T falls monotonically toward ambient; rate matches εσAT⁴/C at T within 1 %
  (independent physics, not the code's own expression — compute from the inputs by hand in the test).
- **Shielding:** two-part stack in flow, the leading part heats faster than the occluded one; reversing the flow
  swaps them.
- **Conduction conserves heat:** Σ C·ΔT across parts from conduction alone is zero to rounding.
- **Engine heat:** zero throttle adds nothing; heat added ∝ throttle.
- **Overheat output:** a part pushed past its limit is reported; a part exactly at the limit is not.
- **Step-size convergence:** a 10-second heating run at dt 0.02 and 0.08 agree within a stated tolerance.
- **World:** `DecouplerSplit` and `RemoveParts` partition temperatures by ownership; destroyed ids dropped.
- **Save:** round trip of the temperature node; save without the node loads at ambient.

### In Editor (PeriapsisHarness over Unity MCP — not handed back to the user)
| Case | Expected |
|---|---|
| Starter craft, full-throttle launch to 70 km | No overheat; peak ratio reported, < 0.8 |
| Pod + heat shield, `PlaceOnReentry(70 km, 2300 m/s, −3°, retrograde)` | Survives; shield is the hottest part; pod below its limit |
| Same craft, `−3°`, prograde (nose first) | Pod (leading) overheats or comes near it; HUD message names the part if destroyed |
| Pod + tank + engine, engine-first, `PlaceOnReentry(70 km, 3200 m/s, −10°)` | Engine and/or tank overheated and removed; message shown; survivors continue |
| Hot craft (SetPartTemperature near limit) in vacuum | Cools; at rails warp ×100 cools faster and nothing is destroyed |
| Quicksave mid-re-entry, quickload | Temperatures within 1 K of saved values |
| Independent check | In a retrograde re-entry the hottest part is the one whose drag-cube face points along the velocity — the leading part by geometry, independent of thermal code |

### Regression
- 062 landing cases unchanged (pod under chute lands intact).
- Existing `ThermalModel` / `StepCoastThermal` tests unchanged.
- Frame time: thermal step cost per frame on a 30-part craft reported via MCP profiler; target < 0.2 ms.

---

## Risk / Trade-offs

Ranked, highest first.

| # | Concern | Impact | Mitigation |
|---|---|---|---|
| 1 | Tuning: designed constants cannot satisfy all acceptance cases at once (shield survives, nose-first burns, ascent safe) | High | Constants are few and named; tune in Editor against all cases together; if impossible, record which case fails and why in Outcome |
| 2 | No ablation: the heat shield survives only through its high `maxTemp`; without ablator the shield may be either invincible or useless | High | Accept for v1; future enhancement reads ablator resource keys. Acceptance case 2 checks it is neither |
| 3 | Effective `maxTemp` (value vs trailing comment) misread | Medium | Spec step A settles it from bytes before tuning |
| 4 | Occlusion from 048 is coarse (per-cube, not per-face shadowing), so side-mounted parts are mis-shielded | Medium | Acceptable for stacks; note radial parts in known-bugs if the overlay shows it |
| 5 | Engine heat makes ascent overheat engines | Medium | Named scale; switch to zero and record if tuning fails |
| 6 | Seam: exposure frame vs flow frame (body vs world) — the 024/025 class of defect | Medium | Shielding unit test with reversed flow; Editor independent check |
| 7 | Destruction mid-step interacting with staging/impact in the same step | Medium | One destruction batch per step; impact resolves first, thermal runs on the survivors |
| 8 | Performance with conduction over large craft | Low | Linear in parts + edges; profile |
| 9 | Provenance: tempting to model the reference's skin/internal split from memory | Low | Single temperature; only `Physics.cfg` comments and part keys used |

---

## Future Enhancements

1. Ablator resources and heat-shield ablation.
2. Skin and internal temperatures per part.
3. Re-entry glow and plasma visuals; part heat tint.
4. Heat for non-active vessels and debris.
5. Chute canopy heat limits (`chuteMaxTemp`), closing the 050 known-bugs entry.
6. Solar and body radiative heating in space; radiators.
7. Retire the lumped `ThermalModel` in favour of the per-part model in the headless tool.

---

## Outcome (2026-10-04)

Suites: sim **1421/1421** (1373 before; 48 new), data **658/658** (657 before). Editor compiles clean; plugins synced.

### A. Spec step
`format-docs/09` §2.7.1 (and the implementer copy `docs/09` §2.7.1), tool `docs/analysis-tools/thermalkeycensus.py`
(copy in `docs/`). Over **565** PART nodes: `maxTemp` 556 (421 lines carry `// = N`; effective value is the
text before `//`, `01` §2.2, 0 unparseable), `skinMaxTemp` 32 and **never below** `maxTemp` (0/32),
`emissiveConstant` 218, `thermalMassModifier` 133, `heatConductivity` 78 (0.06 ×50 commented "half
default" → default 0.12 [P]), `heatProduction` **0 as a PART pair** — it lives in `ModuleEngines` (33) /
`ModuleEnginesFX` (25) children. 9 parts lack `maxTemp`. `Physics.cfg` thermal values recorded. Observation
queued: Q-09-maxTemp. `00-project-plan.md` §3.3 updated.

### Final constants

| Constant | Value | Label |
|---|---|---|
| `ConvectiveScale` (h = scale·ρ·v) | **150** | [H], tuned below |
| `SpecificHeatJoulesPerKilogramKelvin` | 800 | [H] |
| `ConductionScaleWattsPerKelvin` (× mean conductivity) | 2000 | [H] |
| `EngineHeatScaleWatts` (× heatProduction × throttle) | 200 | [H]; switch `EngineHeatEnabled` = true |
| `SpaceAmbientKelvin` | 280 | [H] |
| `MaxSubstepSeconds` | 0.05 | [H] |
| Mach band | 2–5 | [H] use of a [C-as-documentation] band |
| Rails relaxation rate | `analyticLerpRateSkin` = 0.003 /s | [C] value, [H] use |

### Corrections found on the way (each was blocking an acceptance row)

1. **Stock craft had no drag occlusion at all.** `CraftAssembly.ReadAttachLinks` kept the whole tail of a
   stock `attN` value (`HeatShield1_4294567862_0|-0.405|0`) as the other part's id; 8,540 of the 8,900
   `attN` values in the reference craft carry such a tail, so no stock link ever matched a part and plan
   048's occlusion silently never applied to stock craft (it was measured on the Periapsis writer's
   format, which has no tail). Symptom here: a shield-first capsule showed the pod's and chute's bottom
   faces as exposed. Fixed (`CraftAssembly.OtherInstanceId`, test `CraftAttachLinkTests`). **This changes
   drag for every stock-built craft** — covered faces now really are covered.
2. **Capsules were aerodynamically unstable shield-first.** Drag acted at each part's origin; the shield's
   origin is ahead of the CoM, so a pod + shield diverged from shield-first to broadside in 8 s (spin
   0 → 0.36 rad/s, stability assist on). Parts declare `CoPOffset` (69 part files; `HeatShield1` 0, 1.0, 0;
   `mk1pod_v2` 0, 0.5, 0), which was unread. `DragOcclusion` now records it per instance and
   `VesselAeroSampler.Sample` applies drag torque there ([P] on the meaning). Lifting surfaces get the same for `CoLOffset` in plan 233. Test
   `ShieldFirst_CentreOfPressureOffset_MakesTheDragTorqueRestoring` checks the torque sign against plain
   mechanics. After: the capsule holds within 8 deg of retrograde all the way down, and a nose-first
   capsule turns itself shield-first within ~80 s.
3. `SetPrimaryAttitude` (the tool seam) left stability assist's old hold in place, which swung a
   re-placed craft back to its old attitude; it now clears the hold.

### Editor acceptance (PeriapsisHarness over MCP; test craft built in the scratchpad from stock part names:
pod + HeatShield1 (+ chute), pod + FL-T400 + LV-T30)

| Case | Result |
|---|---|
| Starter craft (`orbit.craft`, 13 parts), full throttle straight up, auto-staging, to 70 km | **Pass.** Reached 70 km in 118 s; peak ratio **64.2 %** (pod, leading); engines ≤ 16.5 % |
| Pod + shield, 70 km, 2300 m/s, -3 deg, retrograde | **Pass.** Holds ≤ 8 deg off retrograde; shield hottest **2159 K / 3300 (65 %)**, pod 380 K (32 %); survives |
| Same, prograde (nose first) | **Pass (comes near).** Pod leads for ~60 s, reaches **1046 K / 1200 (87 %)**, then the capsule rights itself shield-first. At scale 10 (before tuning) the pod overheated and the HUD message read "Mk1 Command Pod overheated" |
| Pod + tank + engine, engine first, 70 km, 3200 m/s, -10 deg | **Partial.** Engine leads first (exposed 1.21 m², pod 0), then the stack turns broadside at ~30 s; pod overheats at 48 s, engine at 61 s, tank at 72 s — a total loss, each with its message; survivors keep flying between losses. Plan expected the pod to survive (known-bugs entry). Same at 2600 m/s, -5 deg |
| Hot pod (1150 K) in vacuum orbit, rails ×100 for 600 s | **Pass.** 1150 → 627 K, nothing destroyed |
| Quicksave mid-flight, quickload | **Pass.** Saved node exact (`mk1pod.v2_100,987.654`, `HeatShield1_102,1543.21`); loaded non-ambient and continued cooling from those values; round trip to 1e-9 K in `FlightSaveThermalTests` |
| Independent check: hottest part is the geometric leader | **Pass.** Shield-first: only the shield is exposed (1.27 m², pod/chute 0) and it is the hottest part throughout |
| HUD | Hidden at 33 %, amber "Heat 58 % Mk1 Command Pod 700 K", red at 83 % |
| Regression: pod under chute from 3 km | **Pass.** Lands, 3/3 parts, not crashed |
| Performance (33-part Science Jr) | **Pass.** Thermal step **0.159 ms** mean per step (target 0.2); isolated Editor spikes to ~24 ms |

### Deviations from the plan
- `PartThermal` reads `heatProduction` from the engine module, not the PART (the census showed where it is).
- The three tuning scales are settable statics (harness `SetThermalScales`) so a sweep needs no recompile;
  only the harness writes them.
- `ThermalModel` (lumped, headless) is unchanged apart from a doc pointer to the per-part model.
