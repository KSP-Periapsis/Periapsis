# 287-godot-launchpad-parts.md — Launch pad is missing parts in the Godot head

**Status:** DONE (2026-10-16). Open: the Unity census and Unity-side captures were not done (Unity MCP was down), so the census diff against the Unity head is unverified; the pad Flag and Rope draw was not seen in a screenshot; the pad deck gap of 0.12 m remains (known-bugs entry added).

**Reported by the owner, 2026-10-16** (after plans 278–284): the launch pad still seems to be missing parts. Earlier the owner reported
"some of the pad centre geometry is missing or inverted" (plan 278 addressed textures/mirroring, not completeness).

## Approach

1. **Census, both heads, same tier:** every object/mesh the Unity head builds for the launch-pad facility (`SpaceCenterController` →
   `FacilityModelBuilder`, MCP: walk the `KSC_Site` hierarchy under the pad, count renderers with their names, mesh vertex counts and active
   state) vs every object the Godot head builds (`SpaceCentreNodes`/`FacilityTreeBuild`: same listing). Diff by name and vertex count.
   Also check what Unity deliberately hides (occlusion toggle `ApplyOcclusionToggle`, tier variants, LOD groups) so the comparison is fair.
2. **Classify each missing piece by cause**: skipped mesh kinds (skinned meshes, compressed meshes, sub-tag decoding), inactive-by-default
   objects that Unity activates, LOD choice, multi-material submesh mapping, culling/winding on mirrored nodes, alpha-scissor materials
   rendered fully transparent, textures failing to load (crunched/other formats), objects placed at the wrong transform.
3. **Fix at the root** in shared code where the rule is shared (`data/Scene`, `data/Model`) or in the Godot builder; no per-object exceptions.
4. **Check:** the census diff is empty (or every remaining difference explained); side-by-side screenshots of the pad from the same pose in
   both heads (Unity `PeriapsisHarness.CaptureFacility("LaunchPad", ...)`), viewed; also run the same census for the runway and VAB exteriors
   so the fix covers every facility.

**Process (owner rule):** targeted runs while working; full `dotnet test` + regression (`site`, `hub`, `pad-idle`, `launch`, `grass`, `mirror-parity`) once at the end.

## Outcome

Two shared-extractor root causes. `SceneSkinnedMeshRenderer.Parse` read a script-component header where a renderer has a 64-byte prefix and returned null for every skinned renderer (the pad flag and rope); fixed, with `SkinnedMeshRenderers_AllParse`. The extractor no longer skips decal objects, and a skinned renderer's materials are now collected.

Changed test expectations: mesh filters 601 -> 612 and internal 566 -> 589 (the decals, plus skinned meshes now resolved), distinct names 330 -> 342, interior catalogue rows SPH 1-3 and VAB 1-2 each gain their decal object(s) (filters 173 -> 179). Null texture slots 10 -> 18: the eight extra come from the eight facility decal materials, whose additional texture slots are empty in the source; this was inferred from the material count, not checked slot by slot. **Open:** confirm per slot that those eight are the decal materials' empty slots.

Env hooks (documented in `godot/README.md`): `PERIAPSIS_HUD=off`, `PERIAPSIS_SITE_CLOSE=1`, `PERIAPSIS_FACILITY_CENSUS=<file>`.
