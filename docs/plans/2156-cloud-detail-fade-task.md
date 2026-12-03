# 2156 task: cloud layer detail fade

- [x] Read the cloud shader's detail fade (`godot/Scripts/BodyOverlayNodes.cs`, `CloudCode`).
- [x] Check what `length(VERTEX)` is in `fragment()` by drawing it as a colour (harness `atmosphere`, modded install, read only).
- [x] Result: it is the camera distance; no shader change, a comment says so.
- [x] Delete the known-bugs entry; update the EnvironmentalVisualEnhancements row; regenerate `docs/43-mod-compatibility.md`.
- [x] Quick tier, godot build with no new warnings.
