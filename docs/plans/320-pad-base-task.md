# 320 - task: pad base

1. Walk the LaunchPad tier prefabs straight from `sharedassets9.assets` (all GameObjects, active or not, MeshFilter and MeshCollider meshes, world bounds) and find the objects
   that form the deck, base, trench and ramp top. Compare each mesh's header bounds with its decoded bounds. Trace where each one drops out.
2. Fix at the root in `data/Scene` and the Godot facility builder: the draw mode follows the shader (`ShaderObjectName`, `FacilityModelExtractor`, `FacilityTreeBuild`).
3. Data test against the real install that fails without the fix (`tests/Periapsis.Data.Tests/PadBase320Tests.cs`).
4. Godot `site` pad: `padBase` measurement and the crawlerway-side shot (`PERIAPSIS_SITE_CLOSE=crawler`); census of every facility unchanged.
5. Once at the end: `dotnet test Periapsis.sln` (two `Passed!` lines) and Godot `site`, `hub`, `grass`, `decalfight`, `pad-idle`, `launch`.
6. No Unity edits (ADR-017).
