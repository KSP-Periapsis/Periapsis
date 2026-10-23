# 567 - Pinned part windows survive EVA and boarding; no window limit

**Report (owner, 2026-10-23):** going EVA and back into the craft, every pinned part window was gone.

## Cause
`PartWindows` keyed a window by vessel index. Control moves reorder the world (`MoveToFront`, `RemapVesselIndices`), so after EVA the craft's windows named another vessel, and boarding ran `CloseAll`.

## Change
- `DemoFreePlaySession.VesselIndicesRemapped` (event, raised at the end of `RemapVesselIndices`) gives the old-to-new index map.
- `PartWindows` follows it: each window's `VesselIndex` is remapped; a window whose vessel was controlled and no longer is hides (keeps its position and pin), one whose vessel is controlled again shows. A part that left the vessel still drops its window through `RefreshNow`. The `CloseAll` after Board is gone.
- Owner decision, same day: no part-window limit, in flight (`PartWindows`) and the editor (`EditorPartWindows`). `PartWindowModel.MaxWindows` stays only for the frozen Unity head.

## Outcome
`-harness partwindow` (no step failed): two pinned windows (pod, engine) at (312, 36) and (308.3, 332); GoEva: both kept, hidden, on vessel 1; Board: both visible, pinned, at the same positions. The old "fifth click opens nothing" check is now "a fifth window opens, none closes".
