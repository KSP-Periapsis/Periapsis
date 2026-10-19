# 377 - Aerospike plume, booster flame and smoke, one plume per active bell

**Status:** DONE (2026-10-19). Godot head and shared `sim/Presentation` (Unity frozen, ADR-017). Branch `377-aerospike-flame`. Plans 322 (width from the bell), 357 (per-mode EFFECTS, nozzle-neighbour cap) and 361 are the code this changes.

## Problem (owner)

1. The toroidal aerospike shows a tiny flame; it should have its own look: leaving the ring at the engine's width, bowing in to a waist about one diameter behind the spike, then a long near-constant column, white-hot with a red-orange sheath; in thin air the waist relaxes and the column widens (altitude compensation).
2. Solid boosters should be very bright with a thick, long-lived, billowing grey-white trail.
3. The two-bell engine (variants `SingleBell` / `DoubleBell`) drew three plumes.

## Findings

- **The aerospike's cfg has no `EFFECTS` block.** Its exhaust is the part's legacy `fx_exhaustFlame_blue` line, so `EngineEffects.Resolve` falls back to the propellant style (the rocket look). Nothing in the cfg names an aerospike flame.
- **The model has one thrust transform, not a ring** (harness: 1 nozzle), so the plan 357 neighbour cap was not the cause. The cause is plan 322's bell measure: the thrust transform sits at the base of the spike (0.155 m wide, tapering to 0.046 m at 0.3 m below), and the widest vertex below it was taken as the bell exit, so the flame was 0.155 m wide on an engine whose ring is 0.594 m in radius (0.4 to 0.5 m above the transform, measured from the model).
- **Poodle:** the model carries both variants' bells: two `thrustTransform`s under `EngineFixed` (double bell) and one under `Shroud/Gimbal/Engine` (single bell). `PartVisibility.Apply` hides the other variant's objects (`Visible = false`) but `PlumeNodes.Capture` collected transforms by name without looking. Census before: base 3, DoubleBell 3, SingleBell 3. The Wheesley (`JetEngine`) and Goliath (`turboFanSize2`) each have two transforms at the same point (distance under 1e-6 m), which drew every flame twice and halved the thrust share used for sizing.

## Solution

1. **`sim/Presentation/AerospikeRules`** (shared, pure, `[H]` except the measured model): `TryMeasure` (a spike below the thrust transform narrowing to under half its base, inside a ring at least 2.5 times as wide within 0.8 m above: ring radius, the lip's height above the transform, the spike's length), `ShapeAt(pressure, ringRadius)` and `RadiusFactor`. The silhouette: 1 at the lip (full ring width), eased to the waist ratio at `2 R * (0.85..1.15)` along the plume, then to the column ratio and a tail ratio. Waist / column / tail ratio over the ring radius: sea level 0.28 / 0.30 / 0.27, vacuum 0.72 / 0.92 / 1.12, by `Relaxation(p) = 1 - sqrt(p)` (10 km, 0.26 atm, is half way). Length = 1.6 x `LengthFromThrust` (10.9 m at full thrust at sea level, 8.2 m in vacuum); no shock diamonds; white-hot core (1, 0.96, 0.86), red-orange sheath (1, 0.36, 0.09).
2. **Godot `PlumeNodes`**: per nozzle `AerospikeRules.TryMeasure`; a hit makes it a ring plume (`Plume.IsRing`): width = ring radius, start = ring lip (negative exit offset), exempt from the neighbour cap. The plume shader got `ring_shape` and the silhouette uniforms (`waist_t`, `k_waist`, `k_col`, `k_tail`: the same curve as `RadiusFactor`) and a tighter bright core for ring plumes; everything else draws as before. The spike's solid mesh hides the part of the tube inside it, which is the plume hugging the spike.
3. **Boosters:** `ExhaustRules.SolidIntensity` 1.8 (was 0.5; a liquid engine's is 0.22) and a near-white core (1, 0.99, 0.93) with a pale-orange sheath; `SmokeRules.SolidPuffRate` 80 per second (was 40; liquid 25), puffs 18 nozzle radii, lifetime 14 to 22 s (was 10 to 16), scatter 6 m/s, opacity 0.92, and a new `SmokePuffSpec.Growth` (4.5 for a booster, 2.5 for everything else) read by `SmokeNodes`. The pool is the shared 4,000 puffs (the Medium budget); two boosters at full throttle for a full life use 3,520. The launch cloud's strength keeps its old basis (40 per second) so only the trail is thicker. Solid boosters are the `SolidFuel` propellant style, which every stock booster and the Sepratron have; their `EFFECTS` (`SRB_Large`, ...) already map to it.
4. **One plume per active bell:** `PlumeNodes.ActiveNozzles` drops transforms with a hidden object between them and the part (a variant's or a shroud's), then transforms within 5 cm of the axis of one already kept. Done at capture, which runs after `PartVisibility.Apply` in the editor, in flight and in the harness.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/AerospikeRules.cs` | New | Plug-nozzle measure, silhouette, length, colours |
| `sim/Presentation/ExhaustRules.cs` | Modify | Solid intensity and colours |
| `sim/Presentation/SmokeRules.cs` | Modify | Booster puff rate, size, life, growth; launch cloud basis kept |
| `godot/Scripts/PlumeNodes.cs` | Modify | Ring plumes, active and distinct nozzles |
| `godot/Scripts/EffectShaders.cs` | Modify | Ring silhouette in the plume shader |
| `godot/Scripts/SmokeNodes.cs` | Modify | Per-puff growth |
| `godot/Scripts/VesselNodes.cs`, `PlumeCensus.cs`, `PlumeCensus.Aerospike.cs` | Modify, New | Variant census, aerospike gallery (`PERIAPSIS_AEROSPIKE=1`), nozzle counts in the report |
| `tests/Periapsis.Sim.Tests/Aerospike377Tests.cs`, `ExhaustRulesTests.cs` | New, Modify | Rules; booster rate |
| `docs/plans/377-*.md`, `docs/00-project-plan.md` | New, Modify | Plan, task, standing plan |

## Verification

- Tests: `Aerospike377Tests`: the measured stock profile gives ring 0.594 m, a bell is not a spike, the waist relaxes monotonically with falling pressure and stays within one diameter, the silhouette is 1 at the lip, equals the waist ratio at the waist, narrows monotonically to it and then stays a column, length and booster brightness and smoke against the liquid values.
- Harness `-harness plumes` with `PERIAPSIS_AEROSPIKE=1`: `aerospike-<pad|10km|vacuum>-<030|100>.png`. Lengths (30 % / 100 %): pad 5.99 / 10.93 m, 10 km 4.88 / 8.91 m, vacuum 4.49 / 8.20 m; radius 0.594 m throughout. `fails` empty. The "before" set (plan 357 code): 0.155 m radius, 3.7 / 6.8 m at sea level.
- Nozzles drawn per engine (census `nozzleCounts`), before to after: `liquidEngine2-2_v2` (Poodle) base 3 to 2, DoubleBell 3 to 2, SingleBell 3 to 1; `JetEngine` (Wheesley) 2 to 1; `turboFanSize2` (Goliath) 2 to 1. Unchanged: Terrier (`liquidEngine3_v2`, all 4 variants) 1, Skipper (`engineLargeSkipper_v2`, 3 variants) 1, Mainsail (`liquidEngineMainsail_v2`, 3) 1, Swivel (`liquidEngine2_v2`, 4) 1, RAPIER 4, twin-nozzle `LiquidEngineLV-TX87` 2, `Size3EngineCluster` 4. The harness fails if the Poodle variants do not draw 1 and 2.
- Boosters: `GDLV3.craft` (four boosters) at the pad and in the air, before and after (`effects-plumes-pad.png`, `-dense.png`).
- `dotnet test Periapsis.sln` once at the end with `PERIAPSIS_KSP_INSTALL` set.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Aerospike silhouette is a project choice from the owner's reference description | Low | One table of ratios in `AerospikeRules` |
| The additive orange sheath reads pale against a bright sky | Low | Shows against the dark in vacuum and at dusk; tune `Colours` |
| A part whose model has two real nozzles within 5 cm of one axis merges them | Low | None in the stock catalogue (census) |
| 80 puffs per second per booster | Medium | Shared 4,000-puff cap, oldest replaced; smoke cost 0.99 ms mean over an 87 s ascent |

## Future Enhancements

1. Shock cells in the aerospike column at sea level.
2. A model-driven flame width for a RAPIER-style multi-chamber engine.
