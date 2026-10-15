# Godot head: next features toward parity

Out of scope for plan 258's milestone, in rough priority order:

1. Act on plan 258's seam-audit list (end of `258-godot-presentation-head-task.md`): move the game logic both heads
   need into `sim/`/`data/` (flight-input rules, part model path resolution, body texture names, spawn/resume).
2. Terrain from the same `data/Scene` height data (quadtree renderer).
3. Start menu, path picker and settings on Godot `Control` nodes.
4. Plumes and smoke on `GPUParticles3D`.
5. Part animations, gimbals, wheels, deploy states from the snapshot.
6. Prove the lateral side visually (plan 258 left it open): a close-up camera on an asymmetric craft (one radial part
   removed) in both heads from the same viewpoint, checked against the sim's body-X position of the part.
