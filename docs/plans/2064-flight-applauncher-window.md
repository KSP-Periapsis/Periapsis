# Plan 2064: the "FlightAppLauncher" window and Flight Engineer windows on their own

**Status:** fixed in the worktree except one placement item. Branch `2064-flight-applauncher-window` from `origin/experimental-native-modssupport` (e3e14975). Not committed or pushed. The popup is left of the rail but still covers the top of KER's DisplayStack header (`C:/tmp/p2064-runs/final1/out/harness-pad-idle.png`), so the "clear of the DisplayStack" item is NOT met.

## Problem (owner)

- In flight an empty window titled "FlightAppLauncher" shows. It is Kerbal Engineer's (KER) rail popup: pressing its rail button (owner `KerbalEngineer.Flight.FlightAppLauncher`) opens a small menu of toggles (SHOW ENGINEER, CONTROL BAR, ORBITAL, SURFACE, ... EDIT, NEW CUSTOM SECTION).
- KER's DisplayStack ("FLIGHT ENGINEER 1.1.9.5") pops up at launch, and in the Tracking Station, unless its saved state says closed.
- A small empty square sits in the Orbital readout box.

## Cause (measured)

1. **The popup was empty because the prefab reader attached nothing.** `modhost/Runtime/BundlePrefabs.cs` `Build()` read a GameObject's `m_Component` entries by a `component` key. Unity serialises that list as pairs (`first`: class id, `second`: the component reference), so no component and no child transform of any prefab in KER's bundle was ever attached. Census of `KerbalEngineer/AssetBundles/prefabs`: 36 GameObjects, 36 RectTransforms, 74 MonoBehaviours, yet every prefab came back with `children=0 components=1` (`C:/tmp/p2064-runs/dump3/out/harness-pad-idle.json`). After the fix: `flightmenu children=2 components=8` (`C:/tmp/p2064-runs/fix1/out/harness-pad-idle.json`).
2. **The popup's content and frame disagreed.** A canvas window's elements are laid out against the root rectangle (`CanvasUiRecorder.Window`), which KER's layout put about 380 px right and 500 px above the frame. The frame and content were drawn apart, and a second empty frame showed. The fix is `FitContentToFrame`: the frame takes the content's box and the content moves into it (`C:/tmp/p2064-runs/geom2/out/harness-pad-idle.png`: one frame, all toggles inside).
3. **Placement.** The popup has no toolbar anchor of its own, so it fell back to the screen's default place. `RailSpot` places a first show left of the head's tool rail, with its top at the rail's top (`C:/tmp/p2064-runs/geom3/out/harness-pad-idle.png`: the popup sits at x 735 to 990, y 24 to 300, clear of the Orbital and Surface readouts).
4. **Toggles work.** A head click on a popup toggle (`ExternalGuiInput` Click, `GuiInput`) changes the mod's state: CONTROL BAR went from value 1 to 0 (`C:/tmp/p2064-runs/geom3/out/harness-pad-idle.json`, `clicks`). SHOW ENGINEER went from 1 to 0 and KER's saved `DisplayStack.xml` then has `hidden=true` at quit (`C:/tmp/p2064-runs/close2/`).
5. **The launch window is KER's own state.** The install's `Settings/DisplayStack.xml` has `hidden=false`, so the original also shows the DisplayStack at launch. That is correct per the owner. The close is therefore the popup's SHOW ENGINEER toggle, which KER saves. The DisplayStack's own window has no mod-side close control, so the window's X hides it locally only (`shownOff=none`, `C:/tmp/p2064-runs/close1/out/harness-pad-idle.json`); that is not persisted and is not used.
6. **Persistence.** `C:/tmp/p2064-runs/close2/` closes the DisplayStack through the popup toggle; the relaunch on the same saves folder (`C:/tmp/p2064-runs/relaunch2/out/harness-pad-idle.json`) lists no DisplayStack window.

## Changes

- `modhost/Runtime/BundlePrefabs.cs`: the component pair is read from `second` (falls back to `component`).
- `modhost/Stubs/UnityEngine.UI/CanvasUiRecorder.cs`: `FitContentToFrame` (frame = content box, content moved into it); `RailSpot` (first show of an unanchored canvas window, left of the tallest right-edge reserved panel); the window's position follows its fitted size.
- `modhost/Runtime/NativeModuleProvider.cs`: `BundleDump` (diagnostic: asset list, object census, missing scripts).
- `godot/Scripts/Harness/Harness.cs`: diagnostics, all env-gated or report-only: `PERIAPSIS_HARNESS_PRESS_TOOLBAR` (press rail buttons at 3 s), `PERIAPSIS_HARNESS_CLICK` (one head click on an element by key suffix at 6 s, before and after values), `PERIAPSIS_HARNESS_BUNDLE_DUMP`; report fields `pressedToolbar`, `clicks`, `mainCanvasTree`, `bundleDump`, `kerElements`, `railButtons`.
- `godot/Scripts/Harness/Tracking/TrackingCheck.cs`: `kerWindowsOpen` and a check "no Kerbal Engineer window opens on its own" (section readouts excluded).

## Evidence and results

- Build: `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Rail (`railButtons`, `C:/tmp/p2064-runs/relaunch2/out/harness-pad-idle.json`): 8 buttons after the change (EVEManager, FAR, DynamicBatteryStorage, KER FlightAppLauncher, ToolbarControl_NS, WBI VTOL, SCANsat, MechJeb). The before run predates the `railButtons` field, so there is no before count from the harness. The change does not touch the rail buttons; this is not a measured before/after.
- Tracking station (`C:/tmp/p2064-runs/tracking2/out/harness-tracking.json`, saves with KER closed): `kerWindowsOpen = []`, so the check passes. With a fresh game (KER default `hidden=false`) the DisplayStack opens (`C:/tmp/p2064-runs/tracking1/out/harness-tracking.json`), which is KER's own saved default, not a stray open.
- Tracking's `passed` is false in both runs for other checks (coast-lake, coast-desert, coast-owner: sea specks; the rename dialog). Not measured against a baseline here.

## Small empty square (recorded, left as drawn)

An IMGUI `Box` in the Apoapsis SectionWindow (`KerbalEngineer.Flight.Sections.SectionWindow`), at (3,89), 8x20, `style=''`, `texture=''`, `text=''`. It sits between "Time to Periapsis" and the DeltaV row. It is a captionless default-skin box that KER draws. Its intent is not established from the mod, so it is left as drawn (`C:/tmp/p2064-runs/dump2/out/harness-pad-idle.json`, `kerElements`).

## Open

- KER's section readouts (Apoapsis, Altitude) still open at launch (`relaunch2`, two SectionWindows). They are KER's own readouts (plan 2056 item A) and were not closed here.
- The popup's placement is beside the rail's top, not beside the KER button's own row (the head gives no per-button rectangle to the recorder).
- The popup overlaps the DisplayStack. The two sit in the same column left of the rail (the DisplayStack at x 740-995, y 256-360; the popup at x 735-990, y 0-360), so no spot is clear of both on this screen. `RailSpot` does not check other windows; the existing `WindowSpot` pass did not move it. Needs a placement that checks the DisplayStack's rectangle, or a smaller popup.
- The final relaunch (`relaunch2`) ran before the last change to `FitContentToFrame`'s trigger (only windows with content outside their frame and not clipped now fit). The popup's content is outside its frame, so it takes the same path; the canvas test suite passed after that change.
- Other tracking-station failures listed above are not from this plan.
