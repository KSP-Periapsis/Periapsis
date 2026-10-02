# 053-mass-units.md — One property, one unit: mass in tonnes vs kg

**Status:** DONE (squash-merged to `main` as `f7128ec`; status line corrected in plan 063 — it was never updated from the approval stage). Depends on 052 (merged to `main` as `3523ef8`). Branch
`053-mass-units`, cut from `main` after 052.

## Goal

Every mass-carrying property and parameter holds exactly one unit, and its name says which. A reader
who sees `entry.MassTonnes * densityKgPerUnit` can tell it is wrong without opening another file. No
behaviour change in flight: the game already computes in kg, and this plan keeps it that way while
removing the ways to get it wrong.

---

## Problem

### `PartDefinition.Mass` has no fixed unit
The install's configs store part `mass` in tonnes. `PartDefinition.Mass` holds that value 1:1. But
the flight session and the headless tool rebuild the whole catalogue with every mass multiplied by
1,000 (`DemoFreePlaySession.ConvertStockPartMassesToSi`, `tools/Headless/Program.cs` ~line 1540). So
the same property holds **tonnes** in the raw catalogue (editor, most tests) and **kg** in the
converted copy (flight, headless). Nothing in the type or the name says which copy a caller has.

Everything downstream inherits the ambiguity:
- `CraftAssembly.Build` adds `PartDefinition.Mass` to resource mass from kg-per-unit densities. With
  the converted catalogue that is kg + kg; with the raw one it is **tonnes + kg**, and CoM and moment
  of inertia come out weighted almost entirely by fuel.
- `CraftMassEstimate.EstimateDryMass` → `CraftResourceBuilder.BuildInventory` → `ResourceInventory`
  dry mass: tonnes or kg depending on the catalogue passed in, while the tanks are always kg.
- `EditorAssemblyDraftEntry.Mass` and `CraftAssemblyPart.Mass` are filled from whichever catalogue
  the caller had.

### Incidents so far (all presented as physics or Δv bugs)
1. A flight test fixture tank with `amount = 800` held 4 kg; the engine burned dry instantly
   (`AGENTS.md`, "Give tanks real fuel mass").
2. Plan 052's editor Δv read `EditorAssemblyDraftEntry.Mass` (tonnes, raw catalogue) as kg: a
   ~1,700 m/s stage showed 10,906 m/s.
3. While investigating the rename, a measurement through `CraftResourceBuilder` with the raw
   catalogue produced dry 1.465 + fuel 1,040 = 1,041.5 "kg" for a 2,505 kg craft, and was briefly
   reported as a flight bug. It is not one (flight uses the converted catalogue), but any test or tool
   that builds from the raw catalogue gets exactly that mixed number today.

### Density helper switches units by argument
`ResourceDefinitionConfig.DensitiesFromDirectory(dir, tonnesPerUnit = 1.0)` returns tonnes per unit by
default and kg per unit with `tonnesPerUnit: 1000.0`. All 11 callers pass `1000.0`. The default is a
trap with no users.

---

## Solution

**Rule:** config-facing values stay in the config's unit (tonnes, tonnes per unit) and are named so.
Sim-facing values are kg and named so. Conversion happens once, at a named boundary helper, never by
rebuilding a catalogue.

### Unit table (after this plan)

| Property / parameter | Unit | Notes |
|---|---|---|
| `PartDefinition.MassTonnes` (was `Mass`) | t | Always the config value. Never converted in place |
| `EditorAssemblyDraftEntry.MassTonnes` (was `Mass`), draft `mass`/`childMass` params → `massTonnes`/`childMassTonnes` | t | Editor-side, mirrors the config and `.craft` |
| `CraftDryMassEstimate.TotalMassTonnes` (was `TotalMass`) | t | Data layer sums config values |
| `CraftWetMassEstimate` fields | split by name: `DryMassTonnes`, `ResourceMassKg`… | check each at implementation; a field that mixes units is fixed, not just renamed |
| `CraftAssemblyPart.MassKg` (was `Mass`) | kg | Sim-side. `CraftAssembly.Build` and `EditorAssemblyDraft.Snapshot` convert |
| `ResourceInventory.DryMassKg` / `TotalMassKg`; ctor `dryMassKg`; `WithDryMassKg` | kg | |
| `ResourceTank.ContentsMassKg` | kg | |
| `ResourceDefinition.DensityKgPerUnit` (was `Density`) | kg/unit | |
| `ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(dir)` | kg/unit | Replaces `DensitiesFromDirectory`; no unit argument |
| `CraftInventoryBuild.DryMass`/`PropellantMass`/`TotalMass` | kg → suffix `Kg` | |
| Physics state `Mass` (`PhysicsState`, `FlightSession`, `PoweredPhysics`) | kg | **Out of scope**: already single-unit SI everywhere. Documented, not renamed |

### Boundary helper
One static in `sim/` (e.g. `sim/Units/MassUnits.cs`):
`TonnesToKg(double t)` and `PartMassKg(PartDefinition def) → double?`. `CraftAssembly.Build`,
`CraftResourceBuilder`, `EditorAssemblyDraft.Snapshot`, `EditorStageAnalysis` and the Unity editor
HUDs call it. Grep for `* 1000.0` on masses after the change should find only this file.

### Removing the catalogue conversion
Delete `ConvertStockPartMassesToSi` and the headless equivalent. Flight passes the raw catalogue;
the conversion moves into the boundary calls above. Net flight masses are unchanged, which is the
main acceptance check (see Verification).

### Save format
Flight saves write assembly part `mass` and inventory dry mass. Both are kg today (flight used the
converted catalogue), and stay kg. Key names are not changed, so existing saves load unchanged. The
writer code gets a comment naming the unit. The editor `.craft` writer, if it writes mass at all,
stays tonnes.

### Test fixtures
Fixtures reach masses two ways:
- **Through the flight session** (`DemoFreePlaySession`, `TestCraftHelper`): already converted,
  unchanged behaviour.
- **Directly** (`CraftAssembly.Build`, `CraftSpawn`, `CraftResourceBuilder`, hand-built
  `CraftAssemblyPart` / `ResourceInventory`): today they get whatever number the fixture wrote,
  read as kg. After the change, `PART` text `mass = 1` becomes 1,000 kg on these paths.

Hand-built `CraftAssemblyPart(…, Mass: 1.0)` / `ResourceInventory(1000.0, …)` values are kg today
and stay kg after the rename, so those only need the new names. The risk is in `PART` text fixtures
consumed directly. Every test that changes result must be triaged individually: either the old
expectation was computed from the mixed or mis-scaled mass (fix the expectation and say why in the
test), or the fixture intended kg (fix the fixture to tonnes). **Never** loosen an assert or rescale
an expected number to make it pass without that reasoning.

---

## File Changes Summary

| Area | Files |
|---|---|
| New | `sim/Units/MassUnits.cs` (+ tests) |
| Data | `data/Parts/PartDefinition.cs`, `data/Craft/CraftMassEstimate.cs`, `data/Parts/*` readers of `Mass` |
| Sim | `CraftAssembly.cs`, `CraftResourceBuilder.cs`, `EditorAssemblyDraft.cs`, `EditorAssemblyDraftCraftLoader.cs`, `EditorStageAnalysis.cs`, `ResourceInventory.cs`, `ResourceTank.cs`, `ResourceDefinition*.cs`, `ResourceDefinitionConfig.cs`, `World.cs`, `DockingMagnet.cs`, `FlightSave.cs`, `MomentOfInertia.cs`, `DemoFreePlaySession.cs` (remove conversion), `CraftSpawn.cs` |
| Tools | `tools/Headless/Program.cs` (remove conversion) |
| Unity | `ThrustHUD.cs`, `PlacementController.cs`, `EditorStagingUI.cs`, `DemoFreePlayHost.cs` |
| Tests | ~30 files construct masses; see Test fixtures above |
| Docs | `AGENTS.md` "Mass units" section rewritten to the unit table; `docs/00-project-plan.md` |

About 190 references in 24 non-test files, plus the test files.

## Implementation Order

1. **Baseline measurement first.** Before touching code, record per-craft flight masses from the
   existing flight path (dry kg, wet kg, CoM, MoI) for a set of stock craft and for every flight-session
   test fixture. This is the "unchanged" reference.
2. Boundary helper + tests.
3. Resource side: density helper, `ResourceDefinition`, `ResourceTank`, `ResourceInventory`,
   `CraftInventoryBuild` (compile-driven rename, values already kg).
4. `CraftAssemblyPart.MassKg` (compile-driven rename).
5. The semantic change: `PartDefinition.MassTonnes`, remove both catalogue conversions, convert at
   `CraftAssembly.Build` / `CraftResourceBuilder` / `CraftMassEstimate` consumers / editor snapshot.
6. Editor side: `EditorAssemblyDraftEntry.MassTonnes`, draft params, `EditorStageAnalysis`, Unity
   editor scripts.
7. Full test run; triage every changed result per the fixture rule.
8. Re-run the step 1 measurement; compare.
9. Docs.

Steps 3 and 4 are pure renames and should leave the suite exactly as green as before. Step 5 is the
only step expected to move numbers, and only on non-flight-session paths.

## Verification

- **Flight unchanged:** step 8 masses, CoM and MoI match step 1 to floating-point noise for every
  craft measured. Denominator reported ("N of N craft identical").
- **Raw-catalogue paths fixed:** `CraftResourceBuilder` on the raw catalogue gives 2,505 kg for the
  052 test craft (pod, decoupler, small tank, small engine), hand-computed in a test.
- `dotnet test Periapsis.sln` green, with every changed expectation listed in the handoff and a
  one-line reason each.
- `grep` for `\.Mass\b` on the renamed types returns nothing; `* 1000` on masses only in
  `MassUnits.cs`.
- Unity: `unity/sync-plugins.ps1`, editor compiles, editor dV for the 052 craft still ~1,724 m/s,
  a flight launch behaves as before (same TWR readout as on `c3d9914`).

## Risk / Trade-offs

- **Silent fixture scale changes.** A `PART` text fixture consumed directly still compiles after the
  change but weighs 1,000x more. Mitigated by the step 1 baseline, triage rule, and reporting every
  changed test. This is the main risk and the reason this is its own plan.
- **Wide diff.** Mostly mechanical, compiler-checked renames. Kept in separate commits per step so
  the semantic step (5) is reviewable on its own.
- **Unity scenes**: no serialized fields change, so no scene rebuild expected. Verify.
- **Not doing unit types** (`Kilograms`/`Tonnes` structs). Names make mixing visible; types would make
  it a compile error but touch all physics maths. Revisit if another unit bug slips through.

## Future Enhancements (optional)

- Apply the same naming to other stock-unit crossings (config kN thrust vs N, config kPa vs Pa) if a
  survey shows the same pattern.
