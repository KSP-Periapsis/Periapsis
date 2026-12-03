# Plan 1772: Procedural Parts, part 2 (the shape is built, drawn in flight)

**Status:** partly done on branch `mod-procparts-2`, pushed to `experimental-native-modssupport` (owner's request, 2026-11-18, follows 1769). Steps 1 and 2 are done
(the second needs no code: the 1765 channel already draws it); step 3 (the editor resize) is not done; step 4 has the default tank only.

## Problem

Plan 1769 left the Procedural Parts tank without a shape: its texture sets did not resolve (`LegacyTextureHandler` and `ProceduralPart.UpdateTexture`
threw), so its mesh, attachment nodes, volume and mass were never produced, and the head drew nothing for it.

## What was built

1. **Textures by GameData url (`modhost/Stubs/Assembly-CSharp/Science.cs`, `UnityEngine.CoreModule/Rendering.cs`, `AssetObjects.cs`, `Runtime/NativeWorld.cs`).**
   `GameDatabase.GetTexture(url)` returns a `Texture2D` stand-in for any texture file under GameData (`.dds`, `.png`, `.jpg`, `.tga`, `.mbm`, `.truecolor`).
   The stand-in is named by its url and its width and height are read from the file header on first use (DDS, PNG, JPEG, TGA; no pixels decoded).
   PNG files get their pixels on the first call, into the same object. A search of every object (`Resources.FindObjectsOfTypeAll`, not active-only)
   finds the same stand-ins, one per url (the first extension in the order `FindFile` uses). `GameDataTextures.All` is set by the native world.
2. **Procedural mesh in flight (no code).** The mod's `SidesMesh` and `EndsMesh` are mesh renderers under the part. The 1765 render-object channel already
   reads every enabled mesh under an active part (the controlled vessel's), in the part's frame, rebuilt only when its numbers change. The head draws it
   (`ModRenderNodes`). Verified on the pad (below). A texture is not drawn: the head uses the renderer's colour only.
3. **Editor resize:** not done.
4. **Harness pictures:** the default tank (below). The resized tank waits for step 3.

## Tests

- `TextureStandInTests` (no install, 7 facts): DDS, PNG and JPEG sizes from the header; the database and the engine search hand out the same object;
  one listing per url (DDS before PNG); a missing url is an empty texture and is not listed; a format without a header reader is a stand-in of size 0.
- `ProceduralPartsFromDllTests` (corpus copy): the start on the pad now logs only the ModuleManager exception (the texture exceptions are gone);
  `Procedural_tank_resolves_its_texture_sets_and_builds_its_shape` checks that the tank's attachment nodes are set, its sides mesh has vertices, its
  volume is positive (0.589 m3 for the stock size) and its module mass is positive (`TankContentSwitcher.mass` 0.064 t, dry 64.15 kg).

## Measurements

| Check | Result |
|---|---|
| Quick tier, modhost native (`Tier!=Install&Tier!=Slow`) | 90 passed, 0 failed (before the rebase) |
| Targeted after the rebase onto `4d44387b` (texture, procedural and TweakScale tests) | 93 passed, 7 skipped, 0 failed |
| Install tier, modhost native, on the corpus copy | 60 tests fail; the same 60 fail on the base code with the change stashed (`C:/tmp/pp2-failing-base-list`). The copy has four mods, so the tests that need others (Near Future, SCANsat, DMagic, RasterPropMonitor, and so on) cannot pass here. Not regressions. |
| Godot head, `dotnet build godot/Periapsis.Godot.csproj` | 0 warnings, 0 errors |
| Harness `pad-idle`, the one-tank craft, `-mods ProceduralParts` | tank stands on the pad: part count 1, altitude 6.35 m at the start and 6.3498 m after 10 s, vertical speed 0 |

## Pictures (default tank, on the pad, sun 80 degrees)

- `C:\tmp\pp2-shots\default-tank-pad-close.png`: `-harness site`, the tank in the foreground (a light grey cylinder with a dark ring on top; the
  stand-in colour, no texture).
- `C:\tmp\pp2-shots\default-tank-pad.png`: `-harness pad-idle` from the default camera (the tank is the small cylinder at the centre of the pad).

Observation not checked: the top of the tank reads as a ring with a dark inside, so the ends mesh may draw only its rim or its faces may be wound
the wrong way. The head draws both sides of a face, so this is not a culling fault; it was not traced.

## Not done

- **Fuel and mass in the sim.** `part.Resources` stays empty (no tank fuel), and the part's own mass stays the config's 1 t: the module's dry mass is
  not folded into it. Needs the module's resource amounts (`ExternalPartScale` or a sibling) into the part's resource list.
- **Editor resize** (diameter and length through the part window; the mesh, nodes, mass and fuel follow) and the save and load of a resized tank.
- **Editor draw.** The flight draws the mesh; the editor's part model path is not checked for a mod's own mesh.
- **Texture pixels.** The DDS texture is not decoded; the mesh is one flat colour.
- The compatibility row (`sim/Docs/ModCompatibilityNotes.cs`) is now `WorksWithGaps`.
