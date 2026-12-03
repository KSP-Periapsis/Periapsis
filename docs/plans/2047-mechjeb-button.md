# 2047: MechJeb's "MechJeb" tab does nothing when clicked (native mod host)

Branch `2047-mechjeb-button`, from `origin/experimental-native-modssupport` (22533d69). Not pushed.

## Goal

Owner's report: MechJeb's own tab bar, the "▲ MechJeb ▲" / "▼ MechJeb ▼" strip the mod draws with IMGUI outside any window (plan 2028), sits at
the top of the screen in the editor and in flight, and a click on it does nothing. Find why a click does not reach the mod, fix it in the host,
and make `-mods-menu-tab` click the tab with a real mouse event and check the menu opens.

The first reading (plan 2047's first pass, the rail's "MJ" tile) was a wrong target: the owner corrected it. That tile works; see "Ruled out".

## Cause

The head's GUI routing does not deliver a mouse press to the mod layer (`ExternalGuiLayer`) at the tab's position. Plan 2028 made the
layer hit-test its screen-level controls (`Hit`), but only from `_GuiInput`, which Godot calls for a press only when the routing picks the
layer. The harness check of plan 2028 called `layer.Press(p)` directly, so it never tested the routing; a real click pushed into the
viewport at the tab's centre reached neither `_GuiInput` (the layer's input counter did not move: `tabGuiInputBefore` 8, `tabGuiInputAfter`
8) nor the menu (`windowStat` stayed NORMAL). The tile does not share this: its click reached its own button.

I did not identify the control that takes the press in the routing. A probe of the tree for the last visible control with a mouse filter
other than ignore at the point gives the layer itself, so the blocker is not a plain sibling in tree order; it is most likely a control or an
input handler outside that walk (a higher canvas layer, or an `_Input` that handles the press first). Left open; the fix below does not depend
on it.

## Fix

`godot/Scripts/Ui/ExternalGuiLayer.cs`: `_Input` (which Godot calls for every input event before the GUI routing) takes a left press that
lands on one of the screen layer's own enabled buttons or toggles (`HitsScreenControl`: the same clip and enabled rules as `Hit`) and
calls `Press`, then sets the input handled. Windows and every other control keep the routing they had. The press goes through the layer's
normal `Press` path, so a screen control behaves as it did in plan 2028's direct test.

Also `GuiInputCount` and `LastGuiInputNote` (static, harness diagnostics of what `_GuiInput` received).

## Runs

Launch: `-harness editor-part-mods -install <KSP-modtest> -mods-menu-tab 1` with the full standard list in `PERIAPSIS_MODHOST_NATIVE_MODS`
and `-mods`, `--max-fps 30`, `--audio-driver Dummy`, `--log-file`, a fresh run folder with `-saves`, `-content-settings` (InstallPath) and
`-game-settings`. Folders under `C:/tmp/p2047-runs/`.

| Run | What | Result |
|---|---|---|
| r1 | `-mods-menu-tab` without the value `1` | not dispatched (parts sweep); killed by its timeout |
| r2 | the check, rail click | pass; the rail click opens the menu (not the tab) |
| r3 | plus a VAB click probe | fail: the VAB click closed the open menu (probe removed) |
| r4 | clean rail check | pass |
| r5 | tab press as a real viewport click | fail: menu unchanged (NORMAL); layer's press never ran |
| r6, r7 | counters and a canvas-layer-aware probe | fail the same way; the layer's input counter did not move on the real click |
| r8 | with the `_Input` capture | pass; `tabPressLastNote` is the tab's press, menu NORMAL to HIDDEN |
| r9 | plus the top-of-screen tab press | pass; the tab at the top (802,0, shut menu) opens the menu on a real click; rail toggles |

## Pictures

- Before the tab press in flight (menu hidden, tab at the top of the screen, r9): `C:/tmp/p2047-runs/r9/menu-tab-2-after-tab.png`
- The top tab's real click opens the menu (r9): `C:/tmp/p2047-runs/r9/menu-tab-3-top-open.png`
- The first check's before/after (r8): `C:/tmp/p2047-runs/r8/menu-tab-2-after-tab.png`, `C:/tmp/p2047-runs/r8/menu-rail-after.png`

The "before" of the failing routing was measured numerically (r5 to r7), not pictured.

## Ruled out (the rail tile, the first reading)

The rail's MJ tile (`MuMech.MechJebModuleMenu`) works: a real click fires its `Pressed` (`railPressSignals: 1`) and toggles the mod's
`windowStat` (r2, r4, r9), in the flight and in the VAB (r3). Its scene flags are `-1` (`ToolbarScenes`). The host ignores `visibleInScenes`
when a button is added (only the scene end uses it); that is a separate gap and did not cause this symptom.

## Tests and build

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors (before this branch's head change; no modhost change since the quick run).
- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (after the head change, r9).
- Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1,388 passed, 0 failed; ModHost.Native 494 passed, 0 failed,
  8 skipped; Sim 6,222 passed, 0 failed, 1 skipped. (Not re-run after the `_Input` change, which is head-only and not in the quick tier.)

## Not covered / next

- The check runs in the flight (`-mods-menu-tab`). The editor's tab was seen at the top in the VAB (r3 picture), but the editor real-click
  check was not run; the same layer and `_Input` apply there.
- The control that took the press in the routing is not named. If the owner still sees a failure, the next probe is the viewport's
  `gui_find_control` result (a Godot-side hit test), not the tree walk.
- The space-centre hub was not tested; the owner reports the editor and flight.
