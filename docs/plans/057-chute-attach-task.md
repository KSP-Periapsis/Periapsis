# 057 task — surface attach onto pods, radial orientation, pod-top chute

Plan: `057-chute-attach.md`. Read it first. Branch: `057-chute-attach`. Stop before committing. C# 9
in `unity/Assets/**`. After any `data/` or `sim/` change run `powershell -File unity/sync-plugins.ps1`.

Read before starting: `data/Parts/AttachCompatibility.cs` and its tests;
`unity/.../VesselEditor/PlacementController.cs` (`EvaluateCandidate` ~403–491,
`EvaluateSurfaceCandidate` ~677–737, the ghost-pose code ~600–650);
`format-docs/01` §9 item 2 (attachRules).

### Block 1 — orientation check (user)
- [x] With the user: on a round tank, surface-attach `parachuteRadial`, `radialDrogue`,
      `radialDecoupler`, `basicFin`, `solarPanels5`, `batteryPack`, `sensorThermometer`, `strutCube`.
      Record which sit inside-out. **Stop and report.** Block 4 depends on this.
      **Result:** Inside-out: parachuteRadial, radialDrogue, all sensors (sensorThermometer,
      atmospheric fluid spectro, seismic accel, gravmax, presmat), all batteries (Z-100, Z-400).
      Correct: radialDecoupler, basicFin, solarPanels5 (OX-STAT, OX-STAT-XL), strutCube.

### Block 2 — surface-attach target rule
- [x] `AttachmentCompatibility`: added `AcceptsSurfaceAttachments(bool[])` — checks position 3.
      Comment cites 149/565 measurement and Q-01-02.
- [x] Tests: `AcceptsSurfaceAttachments_true_when_position_3_is_true`,
      `AcceptsSurfaceAttachments_false_when_position_3_is_false`, null/wrong-length throw,
      radial-to-pod end-to-end, stack verdicts unchanged. 23 tests pass.
- [x] `PlacementController.EvaluateSurfaceCandidate`: target needs no `node_attach`. When target
      has no `node_attach`, skip `Evaluate` and check in-hand position 1 directly (the synthetic
      node_attach approach fails because the pod's position 1 = false, blocking the placed-side gate).

### Block 3 — pod-top chute repro (C)
- [x] User repro: fresh start, load `orbit.craft`, chute on the pod top. **Works.** The ghost snaps
      and the click places it. No code change needed — this was likely fixed by an earlier plan or
      was not reproducible on this branch.

### Block 4 — orientation fix
- [x] Mesh-centroid approach: compute renderer bounds centroid of the ghost clone in local space.
      If centroid lies on the +node_attach side (dot > 0), align node_attach with +normal (mesh
      points outward). Otherwise keep −normal. Verified by user: chutes, sensors, batteries now
      outside-out; decouplers, fins, solar panels, struts still correct.
- [x] User re-check: Block 1 list confirmed. Mk2-R on pod side works (horizontal angle correct).
      **Residual:** vertical angle follows the pod's cylinder collider, not the cone visual mesh.
      This is a collider fidelity issue, not a placement bug.

### Block 5 — docs
- [x] `known-bugs.md`: closed "Mk2-R chute will not surface-attach to a pod" and "Radial chutes
      attach inside-out and turn the wrong way on round tanks" with evidence.
- [x] Sync plugins, data and sim suites green (1846 tests pass), Unity console clean. Stop before commit.

### Block 6 — follow-ups found in user testing
- [x] Inside-out check fed world `Renderer.bounds` through the renderer transform a second time, so
      the decision depended on the ghost's world pose. Now uses `Renderer.localBounds`, skips disabled
      renderers and a picked-up subtree's extra clones.
- [x] Surface pose rebuilt each frame from the surface normal and the parent's axis (no frame-to-frame
      drift, so no tilt going round a pod). Q/E roll about the surface normal while surface-attaching.
- [x] Octant snap keeps the collider normal's axial slope instead of a pure radial.
- [x] Loader: a surface attach onto a parent without `node_attach` (pod) synthesises the placeholder
      node instead of failing. Test `Load_surface_mount_onto_parent_without_node_attach_round_trip`.
- [x] Editor camera: off-centre projection centres the view in the space right of the catalogue;
      orbit pivot follows the craft's horizontal render-bounds centre.
