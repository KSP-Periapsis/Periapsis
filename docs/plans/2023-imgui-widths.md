# 2023: IMGUI mod windows size their columns, tabs and text from the head's font

Branch `2023-imgui-widths`, from `origin/experimental-native-modssupport` (5b19c89c, plan 2022). Not pushed. GitHub issue 21.

## Problem

Owner's report (native mod host, the full mod list of `modhost/README.md`):

1. FAR's "FAR Debug Options" window in the space centre: the left column's rows (Cl/Cd/Cm/L_D: a label and three number fields and a colour
   swatch) ran over the right column ("Transonic Drag Settings", "Voxel Detail Settings" text and fields). The tab buttons were cut ("Difficulty an",
   "Aerodynami", "Atm Compo").
2. Kerbal Alarm Clock's window: some buttons had no label.
3. The editor: a single blue pixel about 5 px from the top-left corner.

## Causes

Measured with `-harness modwindow` (space centre, the full list, `PERIAPSIS_MODHOST_NATIVE=1`) and `-harness editor-part-mods -mods-flight-computers`
(the editor, then the flight; the alarm clock's window exists only in a flight).

1. **Text was measured with an estimate, not the head's font.** `GuiSizes.Text` used 0.6 em a character. The head draws with its own font
   (`ExternalGuiLayer.Text`, `Font.DrawString`). So a label "Cl (r,g,b):" was 87 px in the layout and was wrapped inside its 80 px label (drawn as
   "Cl" / "(r,g,b):"), and a tab "Difficulty and Scale" was cut in its cell. Plan 1789 already gave the canvas stand-in the head's measure
   (`NativeModuleProvider.TextMeasure`); the IMGUI stand-in never got it.
2. **A toolbar's cells were a fixed 80 px.** `GUILayout.Toolbar` and `SelectionGrid` took 80 px a cell whatever the text, so "Difficulty and Scale"
   was drawn in 80 px.
3. **A fixed-width group kept its width when its content needed more.** FAR's left column is `BeginVertical(Width(250))` (IL: `ldc.r4 250`). Its rows
   are a 80 px label and three 100 px entry groups plus a 25 px swatch, 421 px in all. The stand-in laid the rows out past the column's 250 px
   and the right column was placed at 262 px, under the rows (the before run's `far` check reported 15 sibling overlaps).
4. **A button with a picture and no text was drawn blank.** `GUI.Button(rect, Texture)` (and the `GUIContent` and `GUILayout` overloads with a
   picture) labelled the button with the texture's database name. An icon the mod loaded itself has no name, so the button drew only its frame.
   Kerbal Alarm Clock's 32 px chevron was the one keyed button of its window with no label and no picture (`kacBlankButtons` in the flight's
   before JSON: `button at 190,20 (8x20)`; the 8 px width was the empty-label width).
5. **The editor's blue pixel: not reproduced.** The head draws a zero-size mod window's or element's frame as four one-pixel lines at one point.
   `KeptOnScreen` puts a window at the 4 px margin, so such a frame is a dot about 5 px from the corner. The harness found no zero-size window and no
   zero-size element in the editor at its start (`zeroSizeWindowsEditor`, `zeroSizeElementsEditor` are empty in every run). The cause is therefore
   not confirmed; the two host-side guards below remove the one mechanism that draws such a dot, and they are defensive, not a proven fix.

## Change

- `modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`: `TextMeasure` (the head's measure, null in tests: the estimate stays).
- `modhost/Stubs/UnityEngine.IMGUIModule/Gui.cs`
  - `GuiSizes.Text` and `GuiSizes.Wrap` use the measure of each line when one is set (`LineWidth`, cached per line and size, cleared when the
    measure changes); the estimate is unchanged without a measure.
  - `GUILayout.Toolbar` and `SelectionGrid`: every cell is as wide as the widest text (`GridWidth`), 80 px only when there is no text.
  - `GUILayout.End`: a group with a Width option is at least that wide and as wide as its content when the content is wider (the owner's rule: a
    column gets the width its content needs). The items after it move with it and the window is as wide as its content (FAR's window 740 to 893 px).
  - `GUI.ImageButton` (new, internal): a button records its picture (`TextureName`, `TextureObject`). Every picture button overload uses it;
    `GUILayout` picture buttons without text are 32 px squares as before.
- `modhost/Runtime/NativeModuleProvider.cs`: setting `TextMeasure` sets the IMGUI measure too.
- `godot/Scripts/Ui/ExternalGuiLayer.cs`
  - `DrawPicture` (shared by the texture element and by a button with a picture and no text, drawn inside a 3 px inset; a picture without a part
    is the whole texture).
  - `Redraw` skips a mod window with no size; `Frame` draws nothing for a rectangle with no width or height (defensive, see cause 5).
- Harness:
  - `godot/Scripts/Harness/Boot/ModWindowControls.cs` (new): `GuiControlChecks` (overlaps of sibling controls, clipped button and toolbar text,
    buttons with neither text nor picture, a dump of the elements).
  - `godot/Scripts/Harness/Boot/ModWindowCheck.cs`: `-harness modwindow` opens FAR's debug window from its toolbar button (phases 14 and 15) and checks
    it; the JSON gains `farElements`, `farOverlaps`, `farClipped`, `farBlankButtons`, `zeroSizeWindows`, `toolbarOwners`. The KSPe message is
    longer, so its label stays taller than its window (its scroll check of plan 2014 needs that; with the measured font the old message fitted).
  - `godot/Scripts/Harness/Editor/EditorCheck.FlightComputers.cs`: the alarm clock's window (`KerbalAlarmClock.KACFlight`, open in the flight) gets
    the same checks; the editor's start reports `zeroSizeWindowsEditor` and `zeroSizeElementsEditor`.
  - Deviation from the brief: the alarm clock's button exists only in a flight, so the KAC check runs in the flight-computers scenario, not in
    `modwindow` (the space centre has no KAC button).

## Measured

`-harness modwindow`, the full list (60 entries), `--max-fps 30`, install `<modded install>` (read only), fresh run folders
under `C:/tmp/p2023-runs`:

| | before (`before`) | after (`after2`) |
|---|---|---|
| FAR window: sibling controls overlapping | 15 (text fields at x 200 and 304 over the right column) | 0 |
| FAR window: button or toolbar text clipped | tabs cut in the picture (not measured by the before build) | 0 (toolbar choices included) |
| FAR window width | 740 | 893 (its content) |
| Harness failures (all checks) | 3 (far overlaps; KAC's button not in the space centre; KAC window not opened; the first version of the scenario had KAC phases, removed later) | none |

`-harness editor-part-mods -mods-flight-computers` (flight, KAC's window `KerbalAlarmClock.KACFlight`):

| | before (`flight2`, before the picture fix) | after (`flight5`) |
|---|---|---|
| KAC: keyed buttons with neither text nor picture | 1 (`190,20` 8x20) | 0 (the chevron is 32x32 with its picture) |
| KAC: sibling overlaps / clipped text | 0 / 0 | 0 / 0 |
| zero-size windows and elements at the editor's start | none | none |
| Remaining failure | `no mod exception: 1` (KSPBurst's `AggregateException`, `Invalid URI` in `PathUtil.GetRelativePath`, a mod's own background task; not IMGUI, not changed) | the same |

Pictures (copied to the session scratchpad, not committed): `i21-far-before.png`, `i21-far-after.png`, `i21-kac-before.png`, `i21-kac-after.png`,
`i21-editor-before.png`, `i21-editor-after.png`. The editor pictures do not show the corner dot at this size; the corner was not inspected pixel by pixel.

## Tests

- `GuiLayoutSizingTests` (3 new): a fixed-width group grows to its content and the item beside it moves; a toolbar's cells fit its widest text;
  the text width follows the head's measure when set and the estimate when not. `GuiLayoutSizingTests` and `GuiWindowCentreTests`: 20 of 20 passed.
- `modhost/Tests/Periapsis.ModHost.Native.Tests.csproj` (full): 476 passed, 170 skipped, 0 failed (`PERIAPSIS_KSP_INSTALL` set; the skipped count is
  unchanged by this plan and was not investigated).
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1377 passed; ModHost 459 passed, 8 skipped; Sim 6221 passed,
  1 skipped, 1 failed: `LargeCraft401Tests.FrameProfiler_logs_a_slow_frame_with_its_largest_scopes_after_the_warm_up`, a frame timing test that
  passed alone (6 of 6) on the same build. Not changed by this plan.
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Known limits

- The group rule (a fixed-width group grows to its content) is the owner's rule. I did not verify Unity's exact behaviour for a fixed group narrower
  than its content (that needs the engine's source, which this plan does not read). The FAR window now shows its content whole.
- A text field keeps its 80 px floor (plan 1617); the FAR rows do not depend on it any more.
- The editor's corner dot is not reproduced. The two guards are defensive; a future report with the dot should look at the editor's windows with
  `zeroSizeWindowsEditor` and `zeroSizeElementsEditor` first, and at the element's frame colour.
- KAC's empty outlined boxes in its top row are empty text fields (the search and time fields), not missing labels.
- The flight scenario can stall in its start-up load (a single frame over 100 s, `editor scenario stalled`): flight1, flight3 and flight4 stalled and
  flight2 and flight5 passed with the same command. Not investigated; the run was repeated.
- `GUI.DragWindow(Rect)` still makes the whole window draggable, as in plans 2010 to 2022.
