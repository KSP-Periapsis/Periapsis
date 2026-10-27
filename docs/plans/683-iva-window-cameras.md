# 683 - IVA window cameras

**Goal.** In the first-person crew view, double-clicking a window's collider moves the view to that window's camera node (`InternalCameraSwitch`); double-clicking again, or the camera key, returns to the seat. Owner decision 2026-10-27: as close to the original as possible, modernised where possible.

**Done.**
- `Iva/IvaWindow.cs`: a window's collider shape (collision mesh, or a primitive from the object tree or tag 26 to 28 chunks) as triangles in the node's frame; ray pick (Moller-Trumbore, both faces); hover highlight (translucent unshaded copy of the shape); `CameraPose`.
- `InteriorNodes.Windows`: one entry per switch; the room's models are built with collision meshes kept for the colliders.
- `IvaView`: `PickWindow`, hover each frame (hand cursor), `DoubleClick`, `ToWindow`/`ToSeat`, eased 0.35 s move kept in the room's frame, the camera key leaves a window first, the head turn and zoom are off in a window.
- Harness `-harness iva-windows` (Mk1 pod, Mk1-3 pod, Mk1 cockpit tried): head turned to each collider, hover read, real double-click event, pose compared with the camera node's, camera key back to the seat's pose, double-click away.

**Outcome.** 1, 5 and 9 windows, all usable; every ray at a collider's centre hit it; hover set and highlight shown; the camera settled on the node's pose (origin error 0 at 5 decimals, forward and up dots 1); back to the seat pose after the key (error 0). Backlog stub trimmed; `docs/32` section 6 updated.
