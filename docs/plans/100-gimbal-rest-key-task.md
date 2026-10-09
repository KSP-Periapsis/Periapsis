# 100 task — each engine type keeps its own gimbal rest pose

Read `docs/plans/100-gimbal-rest-key.md` and `AGENTS.md` (C# 9 under `unity/`; no raw newlines in string literals).

Read: `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs`: `_gimbalRestRotations`, the gimbal capture in
`RebuildChildren` (~line 615-632), `ApplyGimbalAnimation` (~1070-1112), `WheelRestKey` and its uses,
`TryLoadPartClone`, `GetPartDefinitionForName`, `GetVesselChildren`; `PeriapsisHarness.cs` `RestHeights` (style for a
per-part report) and `TryPartPositions`; `EnginePartData.TryParseGimbal` (in `data/`).

## Block 1

1. Rename `WheelRestKey` to `RestKey` (all uses) and key the gimbal rest dictionary with `RestKey(partDef.Name,
   gimbalSpec.GimbalTransformName)` at capture and lookup. Update the doc comments that say "keyed by transform name".
2. Expose what the harness needs, minimally: e.g. a public method on `PartVesselRenderer` that returns the authored
   rest `localRotation` of a named transform in a freshly loaded clone of a part (load, read, destroy), or null.
3. `PeriapsisHarness.GimbalRestReport(int vesselIndex = 0)`: one line per engine part with gimbal specs: part name,
   instance id, gimbal transform name, drawn `localRotation.eulerAngles`, fresh-clone rest euler, and
   `Quaternion.Angle` between them; then a summary line with the maximum angle and the count of engines.
4. Offline compile with the scratch csproj
   (`<scratchpad>\unitycheck\unitycheck.csproj`);
   report errors. `dotnet test` is not needed (no sim/data change) but must still build.

Do not commit. Do not open the Unity Editor.

## Acceptance

- [x] Cache keyed by part type and transform name
- [x] `GimbalRestReport` exists; offline compile 0 errors
- [x] Live: every engine within 0.5° of its own rest at zero deflection (reviewer)
