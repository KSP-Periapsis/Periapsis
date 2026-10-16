# 282 task — Control surfaces move on screen

Read `docs/plans/282-control-surface-deflection.md`, `docs/23-axes-and-handedness.md` (rewritten in plan 281), plans 264/278/281 Outcomes,
`AGENTS.md` (hard rule on real saves; tests once per task). Branch `282-control-surface-deflection` is checked out.

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --resolution 1600x900 --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" [args] -saves <temp> -content-settings <temp> -game-settings <temp> -harness <scenario> -out <temp dir>`.
- Unity offline compile: `AGENTS.md` recipe; `unity/sync-plugins.ps1` after sim changes.
- Unity MCP via ToolSearch ("unity"): `UseSavesRoot(<temp>)` before launching; play mode needs ~30–40 s before the world scene exists.

## Blocks

1. Per-part deflection in `RenderPartSnapshot` from the sim's surface command (sign per side, roll/pitch/yaw mixing as the sim applies it).
2. Shared pose rule in `PartPoseRules` (hinge transform from `ModuleControlSurface`, model-axis rotation); both heads pose it.
3. Harness `surfaces` (Godot) and a Unity harness method: Aeris 4A, roll right / pitch up / yaw right held: drawn trailing edges move as a real
   aircraft's (right aileron up for roll right, elevons up for pitch up, rudder trailing edge right for yaw right), read from the drawn nodes
   against the surface's own hinge axis. Fails on a mirrored pair.
4. Gimbal yaw sense check (drawn nozzle vs sim thrust direction); fix the shared rule if wrong.
5. Once at the end: full `dotnet test`, Unity offline compile, Godot `turns`, `wheels`, `gimbal`, `mirror-parity`, `launch`. Docs + Outcome.

## Acceptance criteria

- [ ] Surfaces deflect correctly in both heads (numbers per axis), failing check on a mirrored pair
- [ ] Gimbal yaw display sense confirmed or fixed (numbers)
- [ ] Final test/regression run once, green
- [ ] Owner's real saves/settings untouched
- [ ] Docs updated

Do not commit. Report files, numbers, screenshot paths, and every check not run.
