# 124 task — part lights

Read `docs/plans/124-part-lights.md` and `AGENTS.md` (provenance and spec rules: specs are derived from the bytes of
the shipped files; confidence labels; denominators).

Read:
- `docs/02-mu-model-container.md` §8.8 (the chunk-tag table) and the tag-23 rows;
- `data/Model/MuMeshExtractor.cs` (where tag 23 is skipped);
- `data/Model/ModelExtract.cs` (`LightData`, `ObjectNode`);
- the corpus tests that walk every `.mu` (grep `702` in tests);
- `data/Parts/EcConsumerData.cs` (the `ModuleLight` reader, which you may extend with `lightName`).

## Milestone 1 — decode tag 23 (stop and report after this)

1. Write a corpus-guarded census test in the data tests. It lists every tag-23 chunk by file and owning object name,
   with its size and raw fields as uint32 and as float. Print distributions per field with denominators, the off-size
   instances, and a join with `ModuleLight` parts: does the part's `lightName` name the owning object?
2. Run the four falsification tests in the plan (M1 §2). Report the evidence, and say which field is what with the
   confidence each earns.
3. If the hypothesis holds:
   - make the extractor read tag 23 into `ObjectNode.Light` (`LightData`), in both size variants if they differ;
   - keep 702/702;
   - write the result into `docs/02` §8.8 (the tag-table row and a short subsection with the census numbers), with
     labels.

   If it fails, record the negative result in `docs/02` and stop.
4. `dotnet test Periapsis.sln` green; `powershell -File unity/sync-plugins.ps1`.

Do not commit, do not touch `unity/`, and do not open Unity.

## Milestone 2 — presenter (this hand-off)

M1 is done and committed: tag 23 is decoded into `ObjectNode.Light` (`docs/02` §8.8.3). Read that section first.

5. Where parts are built in unity (grep where `ObjectNode` children become GameObjects in `PartVesselRenderer` /
   the model builder), give every node with `Light` a Unity `Light` component, configured as follows and disabled:
   - type 0 → Spot, 2 → Point;
   - colour from RGB; range;
   - spot angle for spots;
   - culling mask: everything, rather than the file's mask, whose layer numbers mean nothing in this project [H];
   - shadows: none.
6. Lit intensity: the 10 light parts with a `LightAnimation` clip store 0 or 2 and animate `m_Intensity` up to 1. Use
   the clip's final `m_Intensity` value when the part's light animation has one, else the stored intensity [H].
   Explain how you find the curve (the extracted `ModelAnimation` data).
7. Each frame, enable a part's lights when the session says that part's light is on (plan 121: grep `LightStates` /
   `IsLightOn` in the session; add a read-only accessor if needed). Only lights on `ModuleLight` parts follow the
   switch. Other model lights (cockpit or facility point lights) stay off [H]; list how many parts that affects.
8. Harness: `DescribeLights()` lists, per lit part, the Unity Light's type, colour, intensity, range, angle and
   enabled state.
9. Offline compile the scratch project at
   `<scratchpad>\unitycheck\unitycheck.csproj`
   with 0 errors. Keep to C# 9, with no raw newline in a string literal. If you touch sim/ or data/: run `dotnet test`
   and the sync script.

Do not commit, and do not open the Unity Editor.

## Acceptance

- [x] Census + falsification + docs/02; extractor; 702/702; tests green
- [x] Presenter; live night capture (reviewer)
