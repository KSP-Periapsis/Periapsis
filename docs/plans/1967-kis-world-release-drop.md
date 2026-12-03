# 1967: KIS world release drop (the stand-in Input reports the mouse button)

**Status:** partly done. The stand-in Input now reports mouse button down and up, and the harness presses the wrench up from the kerbal's slot and releases it in the world through KIS's own pick-up. The release does not drop the wrench yet: KIS still holds it after the release, so the 1943 landing and the 1937 pick-back are **not measured**. Branch `1967-kis-world-release-drop` (from `origin/experimental-native-modssupport`), committed, not pushed.

## Goal

Plan 1962 found that KIS offers no Drop for the wrench (not carriable), so a player drops a picked-up item by releasing it in the world, outside any inventory window. That path needs `Input.GetMouseButtonUp`, which the stand-in never reported. This plan makes the stand-in Input report the harness's presses, drives the pick-up and world release in `-mods-kis-gui` through KIS's own code (no direct `KIS_Item.Drop` call), and measures the landing (plan 1943) and the pick-back (plan 1937) if the drop happens.

## Changes

- `modhost/Stubs/UnityEngine.InputLegacyModule/Input.cs`: `PeriapsisMouse(button, down, x, y)` sets the button's down or up edge, its held state and `mousePosition`; `PeriapsisEndFrame()` clears the edges. `GetMouseButtonDown`, `GetMouseButton` and `GetMouseButtonUp` read them (buttons 0 to 2 only).
- `modhost/Runtime/NativeWorld.cs` `Tick`: `Input.PeriapsisEndFrame()` after the engine's tick, so a release is seen by the Update of the tick that follows it.
- `modhost/Runtime/NativeModuleProvider.cs` `GuiInput` (`Press`): `ReportMousePress` sends every press to the Input. A press in a window is at the window's X and Y plus A and B; a press with no window (`WindowId` -1, empty owner) is at screen pixels A and B (top left).
- `modhost/Runtime/NativeModuleProvider.KisFlight.cs`: `KisFlightFreePoint()`, a screen point no GUI window covers, for the world release.
- `sim/World/ExternalGui.cs`: the `Press` doc names the world press.
- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs` (`-mods-kis-gui`): the right-click menu loop is removed. After the drag into the kerbal's inventory, the kerbal's drop is armed, a left press (Mouse 0) on the kerbal's slot 0 picks the wrench up, and a left release (`up`, no window) at `KisFlightFreePoint()` is sent. Then `KisFlightGuiDropDone` reads the new part, and the 10 s read-back runs as before. The pick-back goes into the kerbal when the kerbal dropped the item. The menu fallback that called `KIS_Item.Drop` is removed for this path.
- `modhost/Tests/InputMouseTests.cs` (new, 2 tests): a press is a down edge held until its release; a release is an up edge for one frame; buttons are independent; a button outside 0 to 2 is ignored.

## Measurement (run r1, `-mods-kis-gui`, install `KSP-modtest` read only, the standard `-mods` list of `modhost/README.md` (plan 1966), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_QUALITY=0`, `--max-fps 30 --audio-driver Dummy`, fresh `-saves` and `-content-settings` under the run folder)

- Pick-up from the container: works. The container's slot 0 press puts `KIS_wrench` in hand; the release over the kerbal's slot 0 puts it in the kerbal's inventory (`kerbal items [0=KIS_wrench]`).
- Pick-up from the kerbal: works. The press on kerbal slot 0 gives `item in hand KIS_wrench`.
- World release at (576, 596), no window covering it: the stand-in reports the release. KIS did **not** drop the item: after the release the kerbal still holds `KIS_wrench` and the hand is still set. `new []`, so no part was made.
- Not reached: the 10 s landing (1943), the surface lines (1951) and the pick-back (1937, refused: no dropped part). The close-up found no `last-dropped` vessel.
- Cause not established. The likely candidates are (a) KIS's `KISAddonPickup.Update` does not run its release in this scene, (b) its release needs a condition the stand-in does not meet (for example the pointer over a KIS window or a check on the release that this plan did not read), or (c) the edge is consumed before that Update. The first candidate was not confirmed: the log does not show the addon's Update. No IL scan of `KISAddonPickup.Update` was done here.
- The report line "the menu's drop made no part" is the old refusal text from `KisFlightGuiDropDone`; it reads as a menu refusal but describes the world release.
- Exceptions: 5 in the digest (a KIS `ModuleKISInventory.OnStart` index error, a FAR geometry null reference, a CCK field error and the like). Not chased here.

## Plan 1951 craft height (0.99 m against about 1.6 m)

Not answered in this run: the craft's surface line was not reached. Plan 1962 measured the craft at 0.994 m above its surface, expected about 1.6 m (the reference point's height above the deck). The likely explanation is that the 1951 reading is taken from the craft's lowest part, not its root, so the root is about 0.6 m above the lowest part. That is a hypothesis [H] and was not checked. Per the hand-back, it is not chased further here.

## Not done

- The world release does not drop the item. Next step: IL scan of `KISAddonPickup.Update` and `OnDragReleased` to find the condition, then a second run.
- The 1943 landing and the 1937 pick-back are not measured.

## Checks

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- New tests: `InputMouseTests` (2) and `GuiPressTests` (2): 4 passed.
- Full modhost suite with `PERIAPSIS_MOD_CORPUS`: see the hand-back.
- Quick tier: see the hand-back.
