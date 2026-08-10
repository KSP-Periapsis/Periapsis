# NEXT.md — U4 Stock Part Loader

**Goal:** Load real parts from the reference install's GameData folder and display them in Unity.

**Scope:**
- Read part configs (PART nodes) from GameData
- Load .mu model files (meshes + materials)
- Instantiate Unity GameObjects with MeshFilter/MeshRenderer
- Create a PartRegistry MonoBehaviour for managing loaded parts
- Demo: load one part and display it in a test scene

**Out of scope:**
- Texture loading (U5 or later)
- Full part database scan (just load what's requested)
- Part editing / persistence
- Physics / collision (just visual for now)

**Acceptance:**
- `dotnet test` passes (376 tests)
- `sync-plugins.ps1` succeeds
- Headless demo-only mode works
- Unity test scene shows a loaded part mesh

**Commit policy:** commit + push once at the end (all tasks done, acceptance green).

---

## Task A: PartLoader utility (Unity-side)

Create `unity/Assets/Periapsis/Scripts/PartLoader.cs`:
- Static utility class for loading parts
- `LoadPart(string partName, string gameDataPath)` → returns PartInstance
- Uses existing `data/` loaders (PartConfig, MuModel)
- Converts MuModel → Unity Mesh (vertex positions, normals, triangles)
- Creates GameObject with MeshFilter + MeshRenderer

**Dependencies:** None (pure utility)

---

## Task B: PartInstance + MeshConverter

Create `unity/Assets/Periapsis/Scripts/PartInstance.cs`:
- Wrapper class holding the loaded part GameObject
- Properties: PartConfig, MuModel, GameObject
- Methods: Show(), Hide(), Destroy()

Create `unity/Assets/Periapsis/Scripts/MeshConverter.cs`:
- Static utility: `ConvertToUnityMesh(MuModel model)` → UnityEngine.Mesh
- Maps vertex positions, normals, UVs, triangle indices
- Handles submeshes (one per material)

**Dependencies:** Task A (uses PartLoader output)

---

## Task C: PartRegistry MonoBehaviour

Create `unity/Assets/Periapsis/Scripts/PartRegistry.cs`:
- MonoBehaviour that manages loaded parts
- Dictionary<string, PartInstance> for caching
- `LoadPart(string partName)` → loads or returns cached instance
- `UnloadPart(string partName)` → destroys and removes from cache
- `UnloadAll()` → cleanup

**Dependencies:** Tasks A, B

---

## Task D: Demo scene + docs

Create `unity/Assets/Periapsis/Scenes/PartDemo.unity`:
- Empty scene with PartRegistry + camera + light
- Script to load a test part on Start() (e.g., "probe-stack-point")
- Position camera to view the part

Update `unity/README.md`:
- Document PartLoader, PartInstance, PartRegistry
- Explain how to run PartDemo scene
- Note: textures not yet loaded (U5)

Update `STATUS.md`:
- Mark U4 complete
- List deliverables

**Dependencies:** Tasks A, B, C

---

## Execution order

1. Task A (PartLoader)
2. Task B (PartInstance + MeshConverter)
3. Task C (PartRegistry)
4. Task D (Demo scene + docs)
5. Acceptance checks
6. Commit + push

---

## Notes

- Use existing `data/Model/MuReader.cs` for .mu parsing
- Use existing `data/Parts/PartCatalogue.cs` for PART config parsing
- Mesh conversion: MuModel uses left-handed coords, Unity uses left-handed (no flip needed)
- For demo, hardcode a part name that exists in typical KSP installs (e.g., "probe-stack-point")
- If no reference install configured, PartRegistry should handle gracefully (log warning, no crash)
