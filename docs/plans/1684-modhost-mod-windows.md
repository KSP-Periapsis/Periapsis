# 1684: modhost mod windows as a player uses them (SCANsat's drop-downs, the autopilot menu's first click, a sweep of every window)

Branch `1684-modhost-mod-windows` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1684-modhost-mod-windows-task.md`. Follows plan 1680 (its Not done: SCANsat's drop-downs, the lost first click). Plan 1683 (the autopilot's
ascent and landing) ran in parallel; nothing here touches the autopilot's guidance code or `FlightHookTests`.

## Goal
Use the mods' windows as a player does and fix what does not work: (1) SCANsat's big map and its drop-downs and layers, (2) the first click on the
autopilot menu's "Orbit Info" that was lost in about half of the runs, (3) one click on every button and toggle of every mod window the corpus opens,
recorded, the worst fixed.

## Sources
The harness's recorded windows, the canvas objects under a mod window (`CanvasTree`) and reflection over the running mods' own objects
(`DumpComponents`, `DumpModuleItem`), the mods' settings files the copy writes and the script reference (UI controls, rich text). No decompiled source.

## Design and findings
- **The lost first click [C].** It was never lost. The autopilot keeps every window's on state in its own settings beside its DLL
  (`PluginData/MechJeb2/mechjeb_settings_global.cfg`, `enabledFlight`), so a copy that an earlier run used starts with "Orbit Info" already open; its menu
  entry is a toggle with value 1, and the click turned the readout off. Measured: the click's answer was taken by the entry's control in the same pass
  (`LastInputTaken`, nothing dropped) and the module's `Enabled` went True -> False; the window was drawn from the flight's first GUI pass (passes 84 to
  299 of 299). Runs on a fresh copy open it with one click. The harness now reads the entry's toggle value against the window, and checks every click
  toggles the readout at once (if it is open: close, then open); the retry is gone. The same saved state is why the menu itself was sometimes up at the
  start (plan 1642): its `windowStat` is saved mid-animation (`CLOSING`); the harness presses its button again only when the menu is not opening.
- **SCANsat's drop-downs [C].** Clicking a drop-down toggle did set it, but no list showed: SCANsat opens its list (`SCAN_DropDown`, a scroll rect of
  buttons) as a child of the toggle pressed, and the canvas recorder never walked a control's children (its caption and handle). Now a control's child
  that holds controls of its own (a selectable or a scroll rect below it) is walked, keyed under the control. The toggle captions were empty: they are
  text-mesh labels, which a control's caption now reads too.
- **Rich text [C].** The list's items read `<size=14>Altimetry` on screen and in every comparison. The known rich-text tags of the engine's text
  components (script reference) are taken out of captions, labels and window titles before the GUI model (`RichTextMarkup.Strip`); typed text and a bare
  `<` are kept.
- **The resource drop-down [H].** With the resource layer on, the resource bar shows (cutoff labels, its buttons) but the resource drop-down stays hidden:
  the mod lists one resource (Ore) and shows no list for one. Its list is read from the parts' resource-display modules [H]; the stand-in part list
  builds no part prefabs. Not fixed (Not done).
- **The window sweep [C for what it recorded].** `-mods-window-sweep` presses every toolbar button (again if the press only closed a window the mod
  kept open) and clicks every button and toggle of every mod window once, a window a click opened swept next (depth first), each click in its own frame.
  With the autopilot, flight engineer, alarm clock, battery monitor, SCANsat, DMagic and Near Future loaded (Kerbal X on the pad): 49 windows, 397 clicks
  (86 more skipped: their window was closed by then), every click's answer taken by its control (0 "not taken"); no button or toggle is dead. The "threw"
  counts are not per click: the mod exception count rises every frame from windows already open, and that is the finding (table in the task doc).
- **The top throw, not fixed [C for the site, H for the cause].** 33,808 exceptions over the sweep, about 31,600 of them the autopilot's windows and its
  RCS controller calling `ITargetable` members (`GetTransform`, `GetTargetingMode`, `GetOrbit`, `GetVessel`) on its target object:
  `EntryPointNotFoundException`, thrown even inside the stand-in's default `GetTargetingMode` body, so the object's class does not map onto the stand-in
  interface's slots [H: a mod-defined target class built against the full interface]. That is autopilot target code (plan 1683's area) and stays for a
  later slice. Second: SCANsat's flight main map in biome mode, `NullReferenceException` in `SCAN_UI_MainMap.buildBiomeCache` (383) [H: the stand-in
  biome map has no attributes or picture].

## Outcome (2026-11-15)
SCANsat's big map is used as a player uses it: map type, body and projection drop-downs open their lists, a choice closes the list and takes effect
(Altimetry -> Slope, Kerbin -> Moho, the projection repaints), the seven layer toggles flip (grid and resource change the layout), 0 exceptions. The
autopilot menu's first click opens the readout at once (`open False -> True`, taken 1, dropped 0), no retry. Runs and the sweep table in the task doc.

## Not done
- SCANsat's resource list (one resource; part prefabs for the stand-in part list).
- The autopilot's target calls through `ITargetable` (`EntryPointNotFoundException`, every frame with a target window open).
- SCANsat's flight main map in biome mode (`buildBiomeCache`).
