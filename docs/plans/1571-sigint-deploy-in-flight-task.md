# Task 1571: the SIGINT dish deploys in flight

Plan: `1571-sigint-deploy-in-flight.md`.

## Done

- [x] Find the gap: a one-shot or one-way DMagic clip had no flight toggle; the relay was not tied to the clip.
- [x] DMagic definition: one-way deploy button (`periapsisManualToggle` + `disableAfterPlaying`).
- [x] Core: `ModuleBehaviourRegistry.TransmitterFollowsPartAnimation`; session `IsDeployGatedAntenna` in the antenna summary and `BestAntenna`.
- [x] Reset leaves a one-shot clip out.
- [x] Tests (`DMagicScienceTests`: text parts, install flight on `dmSIGINT.Small`, census of the one-way parts) and the `docs/42` row.

## Check

`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` plus `--filter FullyQualifiedName~DMagicScienceTests` with `PERIAPSIS_KSP_INSTALL`, `PERIAPSIS_MOD_CORPUS` set.
