# 216 task — original part shaders

Plan: `216-original-part-shaders.md`. Spec: `docs/27-compiled-shaders.md` (read §3–§7 first).

## Hard rules (27 §7)

- Never disassemble, decompile or inspect the shader blobs. `compressedBlob` and friends are copied as opaque bytes.
- Never commit extracted bytes, a built bundle, or a fixture containing either. Corpus tests write to a temp dir.
- Corpus tests start with the `KspCorpus.InstallRoot == null` early return.
- No `Shader.Find` for original shaders. No trademark words in project-chosen strings (bundle name, keys, CAB name).
- Licence header on every new source file. Unity scripts are C# 9.

## Blocks

1. `data/Shaders/`: `Lz4Block`, `LzmaDecoder` (own, from the public format), `UnityFs`, `SerializedFile`
   (+ metadata-only read), `TypeTree`, `CommonStringTable`, `InstallLayout`.
2. `ShaderBundleBuilder` (27 §5 steps 1–7, refuse inexact objects, player files only), `ShaderBundleCache`.
3. Tests in `tests/Periapsis.Data.Tests/ShaderBundleTests.cs`; LZMA cross-check against test-only `LZMA-SDK`.
4. `PartShaderLibrary`, `LoadingSceneManager` hook, `MaterialBuilder` original path, navball opt-out.
5. Editor `_Opacity`, `PartHeatTint`, `PartVesselRenderer` wiring.
6. Harness `ShaderLibraryReport`; run `unity/sync-plugins.ps1`.

## Acceptance

- `dotnet test Periapsis.sln` prints two `Passed!` lines.
- Corpus: 243 shaders packed from 7 files; 88 PPtrs re-pointed, 219 nulled; LZMA decoders agree byte-for-byte.
- Unity positive compile check: `PartShaderLibrary.Report()` callable from `Unity_RunCommand`.
- In-engine 243 loaded / 240 supported; four parts as 27 §6.3; editor translucency and heat tint visible.
- Cold and warm startup times recorded. Windows player build checked.
- Stop before commit.
