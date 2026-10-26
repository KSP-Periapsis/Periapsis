# Plan 663: unknown modules and missing parts (phase 6 of plan 623)

**Branch:** `663-unknown-modules-missing-parts`
**Approval:** plan 623 approved 2026-10-24; the owner pre-approved this phase.

## Problem

A pack that is uninstalled leaves craft and saves naming parts the catalogue no longer holds, and a pack's plugin modules (B9 part switch, ...) are modules this build does
not implement. Before this plan the editor refused a craft with a missing part ("Missing part: x"), a launch spawned the part as a massless ghost that stayed in the
assembly, a resumed save kept it the same way, and an unknown module's config and saved state were dropped at the first write (the editor's craft writer and the flight
save write only what they model).

## Owner answers (plan 623)

A craft with a missing part loads without the part and the player is told (editor and flight/save); unsupported things never stop boot. A part module the engine does not
implement is inert, listed once (boot report, part window), and its config and persisted state round-trip unchanged through craft and `.sfs` saves.

## Change

- **Modules.** `data/Parts/ModuleSupport`: a module is *known* when a part of the stock folders (or a part with no source file) declares it (the engine implements it or knows it
  has no effect); any other `MODULE` name on a part is *unsupported* and inert. No hardcoded list: the stock parts are the definition **[H]**. A plugin module this project
  reimplements later (phase 7, the part switcher) must be added to the known set by name in `ModuleSupport` when it lands. `PartCatalogue.Modules` (built with the
  catalogue), `PartDefinition.UnsupportedModules`.
  The boot log lists each module once with up to five parts (`[Periapsis] Module X is not supported and stays inert on N part(s): ...`); the part window (editor and flight)
  has an "Unsupported" info row.
- **Verbatim round trip.** The `MODULE` nodes of a craft or saved part whose name an unsupported module has are kept as parsed (`ConfigNode`, never edited):
  `EditorAssemblyDraftEntry.KeptModules` (loader reads, writer writes back; one entry only, never fanned out over a symmetry set), `CraftAssemblyPart.KeptModules` (read by
  `CraftAssembly.Build`, written by `World.BuildAssemblyPartNode` as `MODULE` children of the saved `PART`, read back by `FlightSave`). Byte-equal means the node text
  written by `ConfigWriter` equals the text of the node as read.
- **Missing parts.** `sim/Craft/CraftMissingParts`: `Strip` (craft document) and `StripAssembly` (saved part records) leave out the parts the catalogue does not hold. The
  original game refuses such a craft, so there is no original behaviour to follow; **[H]** the parts that hung on a missing one stay and are joined to the nearest part above that
  is left (the craft stays one tree: staging, the editor draft and the joint graph need that), references to the missing part (`link`, `attN`, `srfN`, `sym`, fuel line and
  strut targets) are removed, and when the root itself is missing the largest piece left becomes the root. The editor then places a joined part as a surface mount and says
  so in its usual warning. A craft with every part missing loads empty with "Nothing is left of the craft".
- **Where it applies.** The editor loader (`EditorAssemblyDraftCraftLoader.Load` returns `Success` with `Missing` and the notice as its first warning; it no longer fails with
  "Missing part"), every craft-file launch path of the session (`TryAddCraftFromFile`, the single-craft and docking-pair fixtures), `FlightResume.Apply(session, text, catalogue)`
  for a saved vessel (the tanks the missing parts owned go with them, the vessel's dry mass loses what they weighed empty; a vessel with no part left is not loaded).
  Nothing edits the file on disk; the editor's note says that saving writes the craft without them.
- **The notice.** The editor shows it on its status line for 30 s (a usual note is 6 s), `DemoFreePlaySession.LastMissingParts` holds it, a launch or resume posts a
  `Vessel` warning message "Parts not installed: <ship>" (a toast in a career game).
- **Harness.** `-harness editor-missing-parts` (`EditorCheck.MissingParts.cs`): a craft that names a part no install defines opens in the editor.

## Tests

`MissingPartsModules663Tests` (Sim.Tests, 15): strip with a missing middle part, with the root missing, with every part missing, with nothing missing (same document); the editor
load and file load with the notice; the catalogue's module table and boot lines; an unsupported module through editor load and write byte-equal (twice); through
`CraftAssembly.Build` and a flight save and a second save; a launch of a craft with a removed part (flies without it, one message); resume of a save with a removed part
(parts, parent, tanks, dry mass, message, kept module); resume without a catalogue unchanged; `StripAssembly` with the root missing; and the **corpus** test (`PERIAPSIS_MOD_CORPUS`,
the nine `preexisting-ships` crafts): every one loads whole with the pack and writes its unsupported module nodes back unchanged, and loads without the pack with the notice.
The three corpus tests of stock craft that used to count a "Missing part" refusal now count the notice.

## Outcome

See plan 623 phase 6 and `docs/00-project-plan.md`.
