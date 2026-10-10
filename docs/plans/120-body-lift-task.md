# 120 task — body lift

Read `docs/plans/120-body-lift.md`, `docs/plans/112-control-surfaces.md` (Solution and Outcome) and `AGENTS.md`
("Review the seams": frames and signs).

Read:
- `sim/Aero/VesselAeroSampler.cs` (whole: the lifting-surface block, the frames, where the global lift multiplier is
  applied);
- `sim/Aero/LiftingSurfaceSampler.cs`;
- `sim/Aero/DragCubeSampler.cs` and `sim/Aero/DragOcclusion.cs` (face areas, occlusion, face/axis order X, X, Y, Y,
  Z, Z);
- how the `LIFTING_SURFACE` curve sets and `Physics.cfg` scalars are parsed (grep `LiftingSurfaceCurve` /
  `bodyLiftMultiplier` / `LiftMultiplier` in data/ and sim/);
- `data/Parts/LiftingSurfaceData.cs`;
- `PartStagingEligibility.IsCompoundPart`.

## Block 1 (sim + data)

1. Read `bodyLiftMultiplier` from `Physics.cfg` if it is not already read (test with the corpus value 18), and make
   sure the `BodyLift` curve set is available to the sampler.
2. Body-lift surfaces per plan §1–§3, in the sampler next to the lifting surfaces. Use the same body-frame
   conventions, the same per-face occlusion as drag, and the cube centre as the point of action. Keep wings, control
   surfaces (including their deflection, plan 112) and drag unchanged. Add the switch (plan §4).
3. Sim tests per the plan's Verification. `dotnet test Periapsis.sln`: report every existing test that moves, with
   the numbers before and after and why. Ascent and plane tests may move; a moved test must be explained, never
   silently re-pinned. Then `powershell -File unity/sync-plugins.ps1`.

Do not commit, do not touch `unity/`, and do not open Unity.

## Acceptance

- [x] Multiplier + curve available; body-lift surfaces; switch; sim tests
- [x] `dotnet test` green, moved tests explained; plugins synced
- [x] Live: Aeris 4A take-off/climb (reviewer). Kerbal X ascent and the side-force check were not run: body lift ships off, so both fly the plan 112 path (corrected in plan 121)
