# 1646 task: modhost slice 32, shared mod libraries, outer planets pack landing and sea, pack asteroids

Plan: `1646-modhost-slice32.md`. Branch `1646-modhost-slice32` from `origin/experimental-native-modssupport`.

## Steps
- [x] Census of the DLLs added since the 27-DLL corpus that slice 28 does not own; close the gaps of the toolbar wrapper and the click-through blocker (stand-in members: toolbar button enable/disable/hover/click callbacks, the exclusive-set release, the game events, `ConfigNode.SetNode`, `Mouse.HoveredPart`, the action-group selector, the window forms with a texture title and the modal forms, `GUI.matrix`, `FocusType`/`GetControlID`, `GUILayout.Box(Texture)`, `Rect.MinMaxRect`, `GameSettings.UI_SCALE`, two patch-library names).
- [x] The layer calls the mods with the install root as the working folder (scene start, scene and flight steps, GUI pass); the skins' styles carry a background texture.
- [x] `SharedLibraryModsTests`: both libraries through the menu, space centre, editor and tracking station, 0 exceptions.
- [x] Sea on a pack body: `BodySurface.HasOcean` (`Ocean` node, or a sea template not removed), `BodyElevationSampler.SetOcean` (contact floored at the datum), `TerrainDisplayRule.IsOceanBody` for the head's three sea uses.
- [x] Display names in the tracking station's body strip and the map's body labels.
- [x] Dropped landing: `DebugLandOnSurface(..., dropMetres)`; `tour -tour-body-names a,b -tour-drop <m>` records each touchdown (`landings`) and its picture.
- [x] Pack asteroids: `IBodySystemSource.SpaceObjectGroups`, `SpaceObjectSpawnGroups`, `KopernicusAsteroids`, the session's pack groups in the spawn pass.
- [x] Tests: `PlanetPackTests` +3 (the sea moon, the asteroid groups and their spawn, the dropped landing on a pack moon).
- [ ] Normal maps of the pack bodies (not cheap to verify; plan "Not done").

## Test record
See the plan's Outcome.
