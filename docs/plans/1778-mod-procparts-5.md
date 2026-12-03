# Plan 1778: Procedural Parts, part 5 (the launched tank's dry mass, the editor's size fields, close pictures)

**Status:** done, branch `mod-procparts-5`, from `origin/experimental-native-modssupport` at `94e365f5` (plan 1776). Owner's request, 2026-11-18.
Continues `1776-mod-procparts-4.md` (its "not done" items: the sim's dry mass, the inactive shape modules, the close pictures). Squashed and pushed to
`experimental-native-modssupport`; never `main`.

## Problem

1. Plan 1776 left the sim's dry mass at the config's 1 t: `CraftResourceBuilder.BuildInventory` and `CraftAssembly.Build` took a placed part's mass from the
   catalogue, so a launched default tank weighed 1000 kg while its draft entry (and its module) said 0.0641 t.
2. The editor part window listed the diameter and length sliders of every shape module (`ProceduralShapeCone`, `Pill`, `Polygon`, ...), not only the one the tank's
   shape is.
3. Close pictures of the tank on the pad were not taken (plan 1776 had only the wide views).

## Step 1: the launched craft weighs what its module gives it (done)

- `PartDefinition.WithModuleMass(tonnes)` (`data/Parts/PartDefinition.cs`): a copy whose dry mass is the given one (the copy plan 678 uses for B9 subtypes).
- `CraftMassEstimate.EstimateDryMass` takes an optional per-instance binding (`bindInstance`, after the part switch choices), so the data layer does not
  name the sim's provider.
- `CraftModuleMass` (`sim/Craft/CraftModuleMass.cs`, new): `Bind(craftPart, definition, catalogue)` asks `ExternalModules.PartScale` with the part's saved state
  (`NodesOf`: its kept MODULE nodes, its RESOURCE and ATTACHNODE nodes, or null for a part that saved none, a default tank). A part no module sizes is
  unchanged; with no provider the call returns at once.
- Used by `CraftAssembly.Build` (the launch's part masses) and `CraftResourceBuilder.BuildInventory` (the inventory's dry mass).
- `EditorAssemblyDraftCraftLoader`: a part that saved no module state now takes its module's mass when loaded, as a placed one does. Before, a default tank
  reloaded from its file came back at 1 t in the editor (the draft's mass was set only for parts with kept modules). Not covered by a new test (see Tests).

Numbers (install copy `C:\tmp\pp5-install`, test `Placed_tank_weighs_and_holds_what_its_modules_give_it_in_the_draft_and_the_sim`):

| Quantity | Value |
|---|---|
| draft entry mass (module) | 0.0641474 t |
| sim dry mass from the written craft, before | 1000 kg |
| sim dry mass from the written craft, after | 64.1474 kg (equal to the draft's, to 1e-6 kg) |

Resized tank (`Tank_resized_in_the_editor_rebuilds_its_mass_and_fuel_in_the_draft_and_the_sim`): module 0.0871003 t, sim dry mass 87.1003 kg (equal, to 1e-6 kg).

## Step 2: the editor lists the active shape module's fields only (done)

- `NativeModuleProvider.EditorControls`: a module whose own `isEnabled` is false lists no fields. The tank's inactive shape modules are switched off by the
  mod; the stand-in's `PartModule.isEnabled` (default true) carries it.
- The resize test now asserts that every `diameter` and `length` field belongs to `ProceduralShapeCylinder`. It passes; before this step the assertion was not
  in the test (plan 1776 listed the inactive sliders as open).
- Shown in the picture below: the part window lists Texture, Ends Texture, Shape, Diameter, Length and Tank Type once each.

## Step 3: close pictures (done, limited)

- `SiteCheck.PlaceCamera`: a new close framing `PERIAPSIS_SITE_CLOSE=tank` (the camera beside the craft on the pad, level with its middle, 3.2 m out).
- Harness `site -site pad -craft <file>` with `-mods ProceduralParts` (a run without `-mods` drops the craft: the catalogue has no tank, the strip removes it),
  `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=ProceduralParts,ROUtils,KSPCommunityFixes,ModuleManager.4.2.3.dll`, `PERIAPSIS_QUALITY=0`, `--max-fps 30`,
  `--audio-driver Dummy`, `--resolution 1280x720`.
- The craft files are the ones the native tests write when `PERIAPSIS_PP_CRAFT_DIR` names a folder (`WriteCraftFor`; nothing is written without it).

| Picture | What it shows |
|---|---|
| `C:\tmp\pp5-shots\default-tank-close-pad.png` | The default tank (diameter 1.009 m) on the pad, its top and sides in view, the pad's deck and the assembly building behind. Readable: a light cylinder with dark vertical bands on its side (the mod's sides texture). |
| `C:\tmp\pp5-shots\resized-tank-close-pad.png` | The resized tank (diameter 1.165 m, the same camera): visibly wider and shorter than the default. Its side is drawn almost black with a light band at the top and the bottom. This is not the default's banded side: the resized stand-in's side texture is not the one the default shows. Not investigated here (see known bugs). |
| `C:\tmp\pp5-shots\editor-part-window-diameter.png` | Harness `editor-part-mods -mods-dll-slider` (`PERIAPSIS_DLL_SLIDER_PART=proceduralTankLiquid`, `_FIELD=diameter`, `_VALUE=1.1`): the part window shows "Diameter: 1.1" with its slider; the status line reads "1 part, 0.078 t dry" (the module's mass at 1.1). The window opens over the catalogue panel at the harness's fixed position; it is not a layout check. |

The three pictures were opened and read by eye. The sun in the pad pictures is the harness default (30 degrees above the horizon, the pad's fresh world), not overhead.

## Tests

- `modhost` install tier, `PERIAPSIS_MOD_CORPUS=C:\tmp\pp5-install` (the 4-mod copy), filter `ProceduralPartsFromDllTests`: 7 passed, 0 failed (the default tank, the placed tank and
  the resized tank tests carry the new assertions).
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: see the Outcome.
- Not tested: the loader's new default-tank branch (step 1). It runs in the existing test suite's loader paths only; a reload test is the follow-up.

## Build

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- The modhost test build printed no `warning CS` line.

## Known problems left open (see known-bugs)

- The resized tank's side is drawn near-black (picture above); the default's side shows the mod's bands. Not checked which texture set the resized stand-in
  binds.
- The part window opens over the catalogue panel in the harness (fixed position); not a layout change.

## Outcome

- Steps 1 to 3 done. Pictures: the three above, in `C:\tmp\pp5-shots` (not committed).
- Quick tier after the change (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1313 passed, ModHost Native 95 passed, Sim 6186 passed,
  1 skipped (the same counts as plan 1776: no quick test was added, the new assertions are install-tier). All three `Passed!` lines; 0 failed.
- Warnings: 0 new (the quick-tier build printed no `warning CS`; `godot/Periapsis.Godot.csproj` builds with 0 warnings, 0 errors).
- Install-tier `ProceduralPartsFromDllTests` on the 4-mod copy: 7 passed.
- Known-bugs: the 1772 entry's solved parts (fuel, editor resize, the null reference, the mass in the draft) were solved by plan 1776 and its texture part is
  visible on the pad now; this plan removed the text on the launched mass and the inactive shape fields. What is left is the resized side (rewritten entry).

**Fixes:** the known-bugs entry "Procedural Parts: no fuel, no editor resize, no texture pixels (plan 1772)" is replaced by the entry on the resized side. Deleted from it:
"the part's own mass stays the config's 1 t" (step 1), the fuel, resize and null-reference lines (plan 1776), and the flat-colour texture line (the pad picture shows the banded side).
