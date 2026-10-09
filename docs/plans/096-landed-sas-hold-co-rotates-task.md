# 096 task — a landed craft's stability hold turns with the ground

Read `docs/plans/096-landed-sas-hold-co-rotates.md` for context, and `AGENTS.md` ("Writing a flight test" matters
here: pass a `physicsConfig`, use `spawnOnPad: true`, assert `AttitudeDynamicsActive`).

Read: `sim/Presentation/DemoFreePlaySession.cs` `CarryAttitude`, `MaintainHoldAttitude`, `AdvanceAttitudeOnly`,
`_holdAttitude`; `sim/Presentation/DemoFreePlaySession.Clamp.cs` `HoldClampedPose`, `CaptureClampHeldAttitude`;
existing clamp tests (grep `tests/` for `IsClampHeld` and `launchClamp`) and their fixtures; the corpus guard pattern
(`KspCorpus.InstallRoot`).

## Block 1

- `CarryAttitude`: turn `_holdAttitude` (when set) by the same `spin` quaternion, the same way the attitude is turned.
- `HoldClampedPose`: when the session has an attitude state, set `_holdAttitude` to the held `orientation`.
- Comments: one or two lines each, saying why (the hold is inertial; a landed craft co-rotates with the body).

## Block 2 — tests (`tests/Periapsis.Sim.Tests/LandedHold096Tests.cs`)

- Write the tests first and run them against the unfixed code; they must fail there. Report the failing numbers.
- Clamped-then-released: prefer stock `Kerbal X` (corpus-guarded), as the plan 095 corpus test does (see
  `RestRule095Tests.cs` for how it spawns and releases). Stability assist on, zero throttle, hold 60 s, release, step
  20 s at 0.02. Measure the attitude in the body-fixed frame (undo the body rotation angle at each UT) before release
  and at the end; the angle between them must be < 0.01°.
- Landed without clamps: any craft with reaction wheels landed on the pad (toy fixture is fine if it has attitude
  dynamics active; assert `AttitudeDynamicsActive`), SAS on, 120 s: body-fixed attitude change < 0.01°.
- `dotnet test Periapsis.sln` green. Report counts.

Do not commit. Do not touch `unity/`.

## Acceptance

- [x] Both tests fail before the fix and pass after (numbers in the report)
- [x] `dotnet test Periapsis.sln` green
