# 1619: modhost native DLL layer, slice 8 (localised mod text, the stock toolbar in the rail, text cursor, clipped scroll views, editor DLL slider harness)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1619-modhost-slice8`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1619-modhost-slice8-task.md`. **Builds on:** plan 1617 ("Not done").

## Goal
1. Mod windows show text, not localisation tags (the chosen language, en-us fallback).
2. The stock toolbar stand-in is Ready; a mod's toolbar buttons show in our tool rail with the mod's pictures and open/close their windows; proven on a
   window only the toolbar opens.
3. IMGUI text fields with a cursor (a test types into one); scroll views clip partly visible elements.
4. A Godot harness step that drives the editor DLL slider (carried over from 1616).
5. If time allows: one more mod's part module from its DLL against our port.

## Provenance (unchanged from 1610)
Mod DLL metadata (`docs/analysis-tools/modsigs`: Near Future Electrical, Dynamic Battery Storage, SystemHeat, SCANsat, Kerbal Actuators, Contract
Configurator, for the toolbar and `Localizer` members they bind), the engine vendor's public script reference, our own sim. No original or engine-vendor
assembly was opened, loaded or reflected over; nothing outside this repository's own folders and the mod corpus was read.

## Design
- **Localisation.** The mods' own `Localizer.Format` calls already resolved through the install's dictionaries (plan 1612). The raw tag in the reactor window
  was the part title: a mod draws `partInfo.title` without `Localizer`, so the stand-in now hands it over already resolved [P]. `Localizer.GetStringByTag`,
  `TryGetStringByTag` and `CurrentLanguage` added (Contract Configurator binds the first two). The dictionary falls back to en-us per key.
- **Toolbar** (`Stubs/Assembly-CSharp/Toolbar.cs`). `ApplicationLauncher` keeps every added button (callbacks, texture, on/off); `SetTrue`/`SetFalse`,
  `GetAnchor*`, `toggleButton`, `listItemPrefab`, `EnableMutuallyExclusive` (accepted, not enforced [H]). The provider makes it Ready and fires
  `onGUIApplicationLauncherReady` once, after the first flight step's addon Start [H]; a world reset makes a fresh toolbar and fresh ready/destroyed events.
  Sim contract: `IExternalModuleProvider.ToolbarButtons()` (a new list when anything changed) and `ToolbarPress(key)`; `ExternalToolbarButton`. The Godot
  rail (`ToolRail.SetExternalButtons`) adds one button per mod button under the tools, the mod's picture via `AgencyLogos.Texture`, lit while on. The
  scenes flag a mod passes is not read [H]; the anchor a mod reads is a fixed top-right point [H].
- **Text cursor.** `ExternalGuiTextEdit` (sim, pure) types and applies Backspace/Delete/Left/Right/Home/End. A click on a field focuses it in the recorder
  (cursor at the end); a `Text` input carries the cursor in `A`; a field's element `Value` is its cursor, -1 without focus. Text wider than a field is cut,
  not scrolled or wrapped [H].
- **Clipping and order.** `ExternalGuiLayer` draws each window and each scroll view into its own pooled canvas item; a scroll view's item clips to its
  viewport (nested ones intersect), so a partly visible element is cut at the edge, and a control outside the viewport is not hit. Window order: a window that
  newly appears or is clicked comes to the front [P] (the rename popup opened under the main reactor window before).
- **Editor slider harness.** `-harness editor-part-mods -mods-dll-slider` (`EditorCheck.DllFields.cs`).

## Acceptance
- `ModToolbarTests` (corpus): both NFE buttons listed with pictures; the capacitor window appears only after its button's press and goes on the second; no
  `#` tags in the reactor window, language en-us.
- `ModGuiWindowTests.The_reactor_rename_field_takes_typing_with_a_cursor`: Home, A, End, Backspace, Z edits the name at the cursor.
- Harness `science -science-script dmagic` (both mods) and `editor-part-mods -mods-dll-slider` pass; pictures looked at.
- Quick tier three `Passed!` lines; no new warnings.

## Outcome (2026-11-11)
- **Goal 1:** reactor window texts are all words ("MX-0 'KerboPower' Fission Generator" where `#LOC_NFElectrical_reactor-0625_title` was): 10 of 10 text elements, 0 tags.
- **Goal 2:** the toolbar holds 2 of 2 NFE buttons (`DischargeCapacitorUI` with `NearFutureElectrical/UI/cap_toolbar_off`, `ReactorUI` with `reactor_toolbar_off`).
  A press opens the capacitor window (25 elements from the DLL, its list inside a scroll view), a second closes it; 0 mod exceptions.
- **Goal 3:** test: "MX-0 'KerboPower' Fission Generator" became "AMX-0 'KerboPower' Fission GeneratoZ", cursor 36 of 36. Harness: backspace x2, "XY", left, "Q"
  through Godot key events gave the expected text with the cursor one before the end, in the head and in the mod. The capacitor window used 2 clipped canvas items.
- **Goal 4:** editor slider `ExternalField:0:f:dischargeActual` 160 to 120 through the part window's slider; saved craft has `dischargeActual = 120`; reloaded shows 120. 0 failures.
- **Harness dmagic:** 24 of 24 checks (14 before). Pictures: `science-dmagic-capacitor-toolbar.png` (rail with both mod icons, capacitor lit, its window drawn,
  list clipped), `science-dmagic-reactor-rename.png` (popup in front with the edited name), `editor-dll-slider.png` (Discharge Rate 120.0).
- **Goal 5:** not done (time).
- Modhost tests with the corpus 27 of 27 (24 before); quick tier three `Passed!` lines, 0 failed; 0 build warnings.

## Guesses left in
- Toolbar Ready after the first flight step's addon Start [H]; scenes flag not read [H]; anchor a fixed point [H]; mutual exclusion not enforced [H].
- `partInfo.title` handed over localised [P]. Window to front when new or clicked [P]. Field text cut, not scrolled [H].

## Not done (next slice)
- Goal 5 (another mod's part module from its DLL against our port).
- Toolbar buttons in other scenes (editor, space centre); hover callbacks are never called.
- Text areas do not wrap; no selection or clipboard in text fields.
