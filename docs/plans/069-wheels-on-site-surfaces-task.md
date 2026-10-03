# 069 task — wheels and legs stand on the runway and other site surfaces

Read `docs/plans/069-wheels-on-site-surfaces.md` first.

**Rules**
- Stop before committing.
- `unity/Assets/**` is C# 9. After any `sim/` or `data/` change, run `powershell -File unity/sync-plugins.ps1`.
- Verify in the Editor with `PeriapsisHarness` over the Unity MCP, with the **live loop** (held input) for
  anything involving facility collision: the facility probe runs only on live frames, so synchronous
  `Drive`/`StepSim` never exercises it.
- No trademarks in code or comments; collider/node names are matched strings and may appear as literals.

**Read before starting**
- `VesselCollisionProbe.cs` (sweep, `QuerySupportSurface`), `SpaceCenter/FacilityCollisionBuilder.cs`
  (`IsGroundSurfaceNode`), `FacilityGroundSurface.cs`.
- `DemoFreePlaySession.cs`: `TryApplyGroundContact`, `ContactProbe`, `GetFacilityCollisionSpheres`,
  `ReportSupportingSurface`, `ConsumePendingFacilityContacts`.
- `sim/Physics/GroundProbe.cs`, `GroundContactDynamics.Step` (per-outer-step plane cache).
- Plan 068 Outcome (corrections 8–10).

### Block 1 — site collider census
- [ ] Harness/editor dump of every site collision node: facility, node name, collider type, world bounds,
      up-facing area fraction, current ground tag. Save the table in the plan's Outcome.
- [ ] Choose the ground-surface rule from it; record the rule and the tagged list.

### Block 2 — ground tagging (Unity)
- [ ] Apply the rule in `FacilityCollisionBuilder`. Walls/buildings/roofs untouched.

### Block 3 — per-element surface hits
- [ ] Unity: per element, raycast anchor→axis (length travel + radius + margin) against ground-tagged colliders,
      plus the lead ray (plan §D). Report body-fixed point/normal per element index, or "none"; "not running"
      stays distinct.
- [ ] Sim: `ReportContactSurfaceHits`; the contact probe takes the nearest of terrain, deck and the reported
      plane. Readout gains the surface source.
- [ ] Session tests (plan Verification → Session). Suite green; plugin sync.

### Block 4 — harness
- [ ] `DescribeContacts` shows the source per element. `DriveRunway()` (live loop, full strip, report joints,
      pitch, impacts).

### Block 5 — Editor acceptance and docs
- [ ] Every row of the plan's Editor acceptance table, numbers recorded in an Outcome section.
- [ ] `known-bugs.md`: update the 036d/041 entry; file anything the census finds (e.g. runway sections at
      inconsistent heights) with numbers.

**Acceptance**
- [ ] Suites green with counts reported.
- [ ] Full-length runway drive with no impact; wall test still an impact; solver + raycasts < 0.5 ms.
