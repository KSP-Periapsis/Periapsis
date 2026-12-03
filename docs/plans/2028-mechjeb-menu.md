# 2028: MechJeb's menu tab does nothing in flight (native mod host)

Branch `2028-mechjeb-menu`, from `origin/experimental-native-modssupport` (b6d31600). Not pushed.

## Problem

Owner's report (native mod host, the full mod list of `modhost/README.md`): in flight, MechJeb's own menu tab at the top right (its sliding
IMGUI menu, not a rail button) does nothing when clicked.

## Cause

MechJeb's tab is a screen-level control, not a window. `MechJebModuleMenu.DrawGUI` (MechJeb2.dll, read with `docs/analysis-tools/modil`, never
the game's assemblies) draws it with `GUI.RepeatButton(buttonPos, "▼ MechJeb ▼" | "▲ MechJeb ▲")` after `GUI.depth = 156`, outside any
`GUI.Window`. A left-button event on it runs `ShowHideWindow` (HIDDEN opens, NORMAL closes); a right-button event starts moving the tab.

The stand-in records the tab on a screen layer (`GuiRecorder.ScreenOf`, `Screen = true`). The head's hit test, `ExternalGuiLayer.Hit`,
skipped screen layers entirely (`Contains` is false for them), so a press on the tab never reached the provider: no click was queued and the
menu never changed. Measured with the harness below before the fix: the head's press on the tab returned false (`tabPressTaken: false`) and the
menu stayed NORMAL.

Ruled out, in the order the owner listed them:

1. **The MechJeb core is present.** The Kerbal X's `mk1-3pod` carries `MechJebCore`; the menu is up at the flight's start (`windowStat=NORMAL`).
2. **The click is delivered to the mod's OnGUI.** The tab's `RepeatButton` answers through `GuiRecorder`'s input pass; with the fix, a head press
   on the tab reaches `GuiInput` (`tabPressLastTaken` holds the tab's key) and `ShowHideWindow` runs.
3. **The menu's animation does not advance.** `DrawGUI` moves `windowProgr` with `Time.deltaTime`, which the stand-in reads from the engine tick.
   With the fix the close runs from NORMAL to HIDDEN within 1.5 s (`windowProgr` 1 to 0, a 1 s close at 0.02 s a pass).
4. **`Input.mousePosition` is not the click.** MechJeb reads it only in `MechJebModuleMenu.OnMenuUpdate` (dragging the tab with the right button).
   The click is an `Event` (`Event.current`, button 0).

## Change

- `godot/Scripts/Ui/ExternalGuiLayer.cs`
  - `Hit`: a screen layer is hit at its own controls (origin at the screen's corner, the same clip and enabled rules as a window's controls); a
    press on empty screen falls through to the windows and the scene beneath it. A window still takes every press in its frame, as before.
  - `Press`: a screen layer is not brought to the front (`ToFront` is for windows).
- Harness (new, plan topic "MechJeb's menu tab"):
  - `godot/Scripts/Harness/Editor/EditorCheck.MechJebTab.cs` (new): `-mods-menu-tab`. The Kerbal X flown from the VAB; the menu's state at the
    start; a head press on a shut module entry (`ExternalGuiLayer.Press`, the path a click takes) whose window must open; a head press on the tab
    that must shut the menu. Pictures `menu-tab-0-flight.png`, `menu-tab-1-smart.png`, `menu-tab-2-after-tab.png`.
  - `godot/Scripts/Harness/Editor/EditorCheck.PartMods.cs`: the `-mods-menu-tab` dispatch.

## Measured

`-harness editor-part-mods -mods-menu-tab`, the full list (`PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` the same
60-entry list of `modhost/README.md`), `--max-fps 30`, `--audio-driver Dummy`, `-harness-stall 900`, install `KSP-modtest` (read only), fresh run
folders under `C:/tmp/p2028-runs`.

| | before (`before3`, the head's old hit test) | after (`after9`, this branch) |
|---|---|---|
| Menu at the flight's start | NORMAL (open) | NORMAL (open) |
| Head press on the tab: taken | **false** | **true** |
| Menu after the tab press | NORMAL (did nothing) | HIDDEN (shut, 1.5 s later) |
| Head press on a shut module entry (Warp Helper): taken | true | true |
| Its window opened | yes (entry value 1) | yes (entry value 1; window `Warp Helper` 237x113) |
| Harness | failed 2 checks (the tab press; the shut) | `passed: true`, 0 failures |

Pictures (copied to the session scratchpad, not committed): `2028-before-0-flight.png`, `2028-before-1-entry.png`,
`2028-before-2-after-tab-press.png`, `2028-after-0-flight.png`, `2028-after-1-entry.png`, `2028-after-2-after-tab-press.png`.
In `after-2` the menu is shut, the Warp Helper window is open, and the tab is under the flight engineer's section window (next section).

## Not fixed: reopening the menu, and the menu's entries under other windows

Two layout effects of the head, found while checking the owner's "the menu opens":

1. **The shut tab sits under another window.** With the menu shut, the tab is drawn at the top of the screen at (802, 0). The head draws the flight
   engineer's section window there: the head's `KeptOnScreen` (plans 1625 and 1630) keeps the window left of the tool rail, and its provider
   position is (916, 0), at the right edge. In the diagnostic runs (`after3` to `after5`, shut menu) the head's press on the tab was taken by that
   window: no click reached the provider (no `MouseUp` pass, no answer queued). So in this layout the menu cannot be reopened from the tab. The
   harness does not assert the reopen.
2. **Module entries under other windows.** The menu's entries lie under MechJeb's own module windows (the head draws `Ascent Settings` over the
   menu's left column, at (403, 4)) and under the flight engineer's windows. A press on such an entry lands on the window in front (measured:
   `entryHitOrder` = `Ascent Settings` at the entry's centre; the provider's own click on the same key toggled the entry, `entryValueAfterProviderClick` 1).
   The harness therefore picks a module entry that no window in front covers (Warp Helper).

Whether the shipped game draws the tab, and the entries, above or under those windows depends on `GUI.depth` (156 for the tab, 157 to 158 for the
menu's window in MechJeb's code). The stand-in does not model depth: it draws every screen layer at the back, under every window. A depth model
would decide both points, but Unity's depth ordering (which value is in front) is not in the repository's documents, and the shipped game is not
available here. **Owner check needed:** in the shipped game, with the menu shut, does a click on the top-right tab reopen it when a flight engineer
section window sits there? If yes, the stand-in's z-order (screen layers at the back) is wrong and needs the depth model; this branch does not change it.

## Tests

- Harness: `-harness editor-part-mods -mods-menu-tab` (above): `passed: true` after the fix; `passed: false` before (2 failures, the tab checks).
- Build: `Periapsis.sln` and `godot/Periapsis.Godot.csproj`, both `--no-incremental`: 0 warnings, 0 errors each.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1,377 passed; ModHost.Native 465 passed, 8 skipped;
  Sim 6,222 passed, 1 skipped. Three `Passed!` lines, no failures.
- No unit test: `Hit` lives in the Godot head, which the test projects do not reference; the harness scenario is its check.
