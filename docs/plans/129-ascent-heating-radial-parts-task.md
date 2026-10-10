# 129 task — ascent heating of radial parts (instrument + static analysis)

Read `docs/plans/129-ascent-heating-radial-parts.md`, `docs/plans/070-reentry-heating.md` (Solution C–E and Outcome)
and `AGENTS.md`.

Read:
- `sim/Thermal/PartThermalModel.cs` (whole);
- `sim/Presentation/DemoFreePlaySession.Thermal.cs` (how inputs are built: mass, capacity, exposed area, the
  conduction links, which parts are linked);
- the plan 118/119 additions;
- the Z-400 part data (`batteryBankMini` or similar: grep the catalogue name used by `Kerbal X`; the craft is the
  stock `Kerbal X`, read the part names through the catalogue in a corpus-guarded test, not from the install path by
  hand).

1. Harness `HeatBudget(string partNameFragment)` (plan §1). Add read-only session accessors for the per-part thermal
   inputs and the last step's flows if needed (no behaviour change). Add the hottest part's name, temperature and
   exposed area to each `AscentToOrbitReport` row.
2. A sim test, or a test-side calculation with the real catalogue data, that reproduces the battery's budget at
   38 km and 1,093 m/s (density from the atmosphere model, recovery temperature from the model). Report each term,
   and check the conduction link from the battery to its parent tank exists. A missing link, a wrong mass or a wrong
   area is a defect: fix it with a test. Otherwise report "as designed".
3. `dotnet test Periapsis.sln` green; run `powershell -File unity/sync-plugins.ps1` if sim changed; offline compile
   the scratch project at
   `<scratchpad>\unitycheck\unitycheck.csproj`.

Do not change any scale constant. Do not commit, and do not open Unity.

## Acceptance

- [x] HeatBudget + ascent rows; budget reproduced; defect fixed or "as designed" with evidence
- [x] Live: HeatBudget on Kerbal X placed at the plan 128 condition (38.4 km, 1,093 m/s), not a full ascent (reviewer)
