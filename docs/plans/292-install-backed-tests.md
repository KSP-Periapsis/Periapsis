# Plan 292: install-backed tests must not skip silently

**Status:** DONE (2026-10-16)

**Problem.** Install-backed tests (`tests/Periapsis.Data.Tests/KspCorpus.cs`, about 116 files, roughly 200 tests)
find the reference install through `PERIAPSIS_KSP_INSTALL` or by walking up from the test binary. Worktrees in a
scratchpad/temp folder are not under the KSP workshop folder, so they found nothing, the tests returned early
and the run was green. Nothing said so.

**Full run with the install (origin/main b08f9550): one failure.**

| Test | Cause | Resolution |
|---|---|---|
| `ControlFrame089Tests.Kinematic_fallback_rates_are_control_frame_rates_too` | Not a sign/frame change (plans 278/281/282 are not involved). `DemoFreePlaySession.Create` falls back to the install's `Physics.cfg` through the same environment variable when no `physicsConfig` is passed, so with the variable set the "no physics config" fixture engaged attitude dynamics and its own precondition assert failed. Without the install it passed vacuously. | Fixture bug. Added `allowInstallPhysicsFallback` (default true, behaviour unchanged) to `Create`; the fixture passes it as false. Deterministic, no environment mutation in parallel tests. |

**Visibility.** `tests/Directory.Build.targets` prints a high-importance `[Periapsis] NOTE: no reference install
found ...` before every test run when neither the variable nor the usual sibling install resolves.
`KspCorpus` also writes a stderr note on the first failed lookup and a count at process exit (seen with
`-v d`). The tests still return early; machines without the install do not fail.

**Docs.** AGENTS.md "Build & test" now says worktrees outside the KSP folder must set `PERIAPSIS_KSP_INSTALL`.
