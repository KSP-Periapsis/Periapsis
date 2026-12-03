# 2038: EVE config name check, FAR editor button count, DBS uGUI layout

Branch `2038-eve-far-dbs` (from `origin/experimental-native-modssupport`, 78bfc73b). Source: a click review of the mod windows on build c5a4163e, native
mod host on, full mod list (`modhost/README.md`). Godot runs used the double-precision editor the coordinator named (`GODOT_BIN`), the read-only
`KSP-modtest` install, and `--log-file` in the run folders under `C:\tmp\p2038-runs`.

Result: item 2 is a harness fix, verified in a run. Item 1 is not a host bug (the mod's own check), verified by IL and the screenshot. Item 3 is **not
fixed**: the layout changes I tried made DBS worse, so they were reverted; the DBS cause is open.

## 1. EVE config editor shows "Invalid Name!" next to `Kerbin-clouds1`

**Finding: the label is the mod's own duplicate-name check, not a host answer.** The string is in `Utils.GUIHelper.DrawObjectSelector` (`Utils.dll`, IL
read with `docs/analysis-tools/modil`, `--refs "Invalid Name"`). From the IL, the label is drawn when the name is empty, contains a space, or
`list.Exists(n => n.GetValue(configName) == name)`. `list` is the config's object nodes, and the selected object is one of them, so an unchanged name
matches itself. `GameData/BoulderCo/Atmosphere/clouds.cfg` has one `OBJECT` with `name = Kerbin-clouds1`.

Run: `-harness editor-part-mods -mods-eve-config` passed (native host on, full list). `hub-eve-after.png` shows "Kerbin-clouds1" in the name field with
"Invalid Name!" beside it and the rename "-" button, the clouds manager with its config loaded. That is the mod's check on an unchanged name. No host
change is made.

**Not verified:** whether the original game shows the same label for an unchanged name. One KSP run with the same mods answers it. If the original shows
no label, the difference is a value the host returns (probe `GetValue("name")` against the field's text).

## 2. FAR's editor rail button opens no window (count 0 in `-mods-button-lifecycle`)

**Finding: the harness counted wrongly.** The rail's press calls `ExternalModules.Provider.ToolbarPress(key)` (`godot/Scripts/Ui/ToolRail.cs`,
`ExternalSceneHost.cs`), the same path as every mod button, and it runs a GUI pass after the press. FAR's button is owned by
`FerramAerospaceResearch.FARDebugAndSettings`; its editor window is `FerramAerospaceResearch.FARGUI.FAREditorGUI.EditorGUI`. The lifecycle harness's
`WindowsOf` compared namespaces by equality (`FerramAerospaceResearch` against `FerramAerospaceResearch.FARGUI.FAREditorGUI`), so the editor window never
counted.

Fix: `godot/Scripts/Harness/Editor/EditorCheck.ModScenes.cs` `WindowsOf` counts a window whose owner equals the button's owner or starts with the
button's namespace and a dot.

Run (`-mods-button-lifecycle`, native host on, full list): `passed: true`. FAR's button in the editor: `on` false, true, false; `windows` 1, 2, 1;
`reached: true`. The window count before the press is already 1 (a FAR window is open in the editor before the button is pressed), so the press adds
one and the second press takes it away. The space-centre stage counts 0, 1, 0 for the same button, as before. The aero-windows check (plan 1652) already
opens the editor analysis window from this button.

## 3. DBS Systems Monitor (editor, `DBSToolbar`, uGUI prefab) layout

**Not fixed.** The cause is not identified.

Tried, and reverted (all in `modhost/Stubs/UnityEngine.UI/CanvasUiRecorder.cs`, which is back to the branch version):

- Sharing spare width among the children of a horizontal force-expanding group (`Stack`), ungated: DBS content 405 wide in a 320 window, labels "Mm",
  "km" and "Vessel Orbital Altitude" past the right edge (`-mods-ugui-panels` failed on that check).
- The same sharing gated on `childControlWidth`: still 405. The baseline (branch HEAD) is 310 wide, no problems. So the share is the cause even with the
  gate, and the DBS prefab's rows have control on.
- A one-line text's preferred width as its measured width (`MeasureOf` + 4), instead of the fixed 100: also 405 with the share on, and not separated from
  the share on its own (the run with the text measure reverted still had the share).

Baseline (HEAD, `-mods-ugui-panels`): DBS panel 320 x 377, content 310 x 380, no uGUI problems; SystemHeat 200 x 371 / 207 x 374. Plan 2026's DBS line
matches this.

What is open for DBS: the labels' preferred widths (the stub gives a text 100 when it has no width of its own, and the head's measure is not used there),
and how a row's share is computed when its children report widths the prefab does not have. The three symptoms in the review ("Power Generated/Consumed"
over the "Power" row, "Body Solar Altitude" on its slider, "Vessel Situation" bar ending 120 short) need a probe of the DBS prefab's rows (each child's
rect and layout flags) before any change.

## Tests

- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter CanvasLayoutTests|CanvasUiTests|ModBundleTests|GuiLayoutSizingTests`:
  29 passed, 7 skipped (install-backed without `PERIAPSIS_MOD_CORPUS`), 0 failed. The branch's layout code and tests are unchanged.
- The full native suite was started and killed after more than 30 minutes on a machine with several agents' test hosts running. It printed no totals and
  is not counted.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: see the task doc.
