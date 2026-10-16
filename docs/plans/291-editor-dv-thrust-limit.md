# 291 - Editor stage dV differs from flight by 1.5 % (it was not the thrust limit)

**Status:** DONE (2026-10-16)

## Goal

The editor's stage analysis and the flight stage stack read the same delta-v for the same craft
(known-bugs: "Editor stage dV differs from flight by 1.5 % with a thrust limit set", plan 276).

## Diagnosis plan

1. By hand: the rocket equation uses Isp and masses only, so a thrust limit (it scales thrust and mass flow together) cannot change dV.
2. Headless: one stage, editor vs flight analysis, with and without a limit and a partial fill: they agree in every case.
3. The harness craft also has three radial decouplers on stage 1 (no engine) carrying small tanks. The editor walk drops them before stage 0 burns; the flight walk only built inputs for stages that hold an engine, so a decoupler-only stage never dropped its parts.

## Cause and fix

`FlightStageAnalysis.Analyse` built one `StageWalk` input per engine stage, so a not-yet-fired decoupler-only stage was skipped and the
craft was analysed with its boosters still attached (heavier, less dV). Now a stage that has decouplers gets an input too (no engines);
its row is not reported. The editor side was right: staging fires stage 1 first, so the boosters are gone when the engine burns.

## Done when

- A test fails before and passes after (`EditorFlightDvAgreementTests`).
- Godot `editor-gizmo`: editor card and flight stack read the same.

## Outcome

- Not the thrust limit: with a single stage and no boosters editor and flight agree to 1e-3 m/s with and without a 50 % limit and a 25 % fill (1596.53 and 394.31 m/s, test).
- With a decoupler-only stage carrying a tank the flight read 927.4 m/s and the editor 1596.5 m/s before the fix; both read the hand rocket-equation value after.
- Godot `editor-gizmo` (50 % limit, 25 % fuel fill): editor 2074.1017 m/s, flight stack **2043.07 before, 2074.1017 after** (difference 0).
