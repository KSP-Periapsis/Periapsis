# Plan 2045: the blank toolbar button of the mod rail

**Branch:** `2045-blank-toolbar-button` (from `experimental-native-modssupport`). **Source:** the click-through review (plan 2035's items, rail row 1 and the main menu's oval).
**Task doc:** `2045-blank-toolbar-button-task.md`.

## Problem

In the space centre and the editor the mod rail shows a grey pill with no picture. Pressing it opens no window (window count 0). The review
also saw a blank oval outline at the top right of the main menu.

## Findings

### Which mod registers the button

`-mods-button-lifecycle` with `PERIAPSIS_MOD_LOG=info`, and the registering call logged by the toolbar stand-in
(`modhost/Stubs/Assembly-CSharp/Toolbar.cs`, `[toolbar] AddModApplication owner=... scenes=... texture=...`):

```
[ToolbarControl] [toolbar] AddModApplication owner=ToolbarControl_NS.ToolbarControl scenes=-1 texture='' 38x38
```

- **Owner:** `ToolbarControl_NS.ToolbarControl`. The owner is the type of the callback's target, so the button is ToolbarControl's wrapper's,
  not a mod's own button. The wrapper registers one button per entry of its `PluginData/ToolbarControl.cfg`. The entry in question is
  `btnKACIcon` ("Kerbal Alarm Clock Updated", `useStock = True`). The other entries (`ToolbarController_NS`, the two ClickThroughBlocker
  entries) are not on the rail in this build.
- **Scenes:** `-1` (every bit). The stand-in reads this as shown in the space centre, flight, editors and tracking station, and not in the
  menu (the menu has no toolbar, `ApplicationLauncher.Instance` is null there).
- **Picture:** the wrapper makes the texture itself from the Kerbal Alarm Clock icon file (`TriggerTech/KerbalAlarmClock/ToolbarIcons/KACIcon-Norm.png`,
  a white alarm-clock outline on transparent). A texture made in code has no name, so the head publishes it as `external-texture:N:` with an
  empty name. The picture does load: 38x38, 115 pixels with alpha above half. It is a small outline, so it reads as a near-empty grey pill at
  rail size. This is why the name is empty and the picture looks missing; the picture itself is not missing.
- **Why nothing opens:** the press reaches the wrapper's callback (`reached` true), and no window of any mod opens. The Kerbal Alarm Clock
  addon is not started by the native host (`TriggerTech` loads its DLL; no alarm clock window is ever shown, plan 1691: "7 settings toggles
  change nothing visible"). Periapsis's own alarm clock is the bundled mod `mods/AlarmClock` (plan 1808), which has no toolbar button. So the
  rail shows a Kerbal Alarm Clock button that has no alarm clock behind it.
- The stock alarm-clock disabler (`StockAlarmClockDisabler`) registers no button. It patches the stock alarm clock's classes and has no
  texture, so it is not the registrant.

### Main menu oval

The main menu's rail holds no mod button: the provider lists no toolbar button and no mod rail button is drawn there
(`mainMenuToolbar: []`, `mainMenuRailButtons: []` in the lifecycle report). The oval is not a mod button. Not identified in this plan (open).

## Fix

1. **Generic glyph.** A mod rail button whose mod gave no picture (or whose picture the head does not hold) is drawn with a plain ring
   glyph, not an empty pill (`ToolRail.GenericModGlyph`). Its tooltip is the owner's label, as before.
2. **Check.** `EditorCheck.ModScenes` (`-mods-button-lifecycle` and `-mods-scene-toolbar`): a rail button passes when its mod named no picture and
   the glyph is drawn, or when the named picture is published with visible pixels and drawn. Each button must also have a tooltip. A named
   picture with no visible pixels fails (it is not a picture, and it is no longer hidden as a blank).
3. **Registration log.** The stand-in logs each `AddModApplication` call (owner, scene mask, texture name and size) at info level
   (`PERIAPSIS_MOD_LOG=info`).
4. **Main menu diagnostic.** The lifecycle report lists the main menu's toolbar and rail buttons (`mainMenuToolbar`, `mainMenuRailButtons`).

## Measurements

| Run | Scenario | Result |
|---|---|---|
| r1 | `-mods-button-lifecycle` on 1f19d5b0 | passed; ToolbarControl row `external-texture:3:`, 38x38, 115 opaque, `windows` 0 on press |
| r3 | same with `PERIAPSIS_MOD_LOG=info` | registrations logged (above); passed |
| r4 | same on the branch (glyph, check, diagnostics) | passed, `failures` []; `mainMenuToolbar` [], `mainMenuRailButtons` [] |

## Open

1. **Kerbal Alarm Clock button (ToolbarControl, `btnKACIcon`).** It opens nothing because the Kerbal Alarm Clock window is not run on the
   native host, and Periapsis's bundled alarm clock has no button. Needs an owner decision: hide this button while the alarm clock it
   names is not run, or run Kerbal Alarm Clock's window. Not changed here.
2. **Main menu oval.** Not a mod button (see above). Not identified.
