# 283 task — Atmosphere shell, sky and starfield in the Godot head

Read `docs/plans/283-godot-atmosphere-sky.md`, plan 240 (`docs/plans/240-*`), plans 277/280 Outcomes, `AGENTS.md` (hard rule on real saves;
tests once per task). Branch `283-godot-atmosphere-sky` is checked out.

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --resolution 1600x900 --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" [args] -saves <temp> -content-settings <temp> -game-settings <temp> -harness <scenario> -out <temp dir>`.
- Unity offline compile: `AGENTS.md` recipe; `unity/sync-plugins.ps1` after sim/data changes.
- Unity MCP via ToolSearch ("unity"): `UseSavesRoot(<temp>)` first; `CaptureAtmosphereSet`/`CaptureSky`/`CaptureLimb` for references; play mode
  needs ~30–40 s before the world scene exists.

## Blocks

1. Move the atmosphere/sky rules from `AtmosphereShell`, `StarfieldSkybox` (shell radii, scattering colours by sun elevation, altitude fade,
   star visibility) into `sim/Presentation` or `data/Scene` with hand-value tests; Unity calls them (output unchanged — compare captures).
2. Godot: atmosphere shell shader around bodies with air, sky environment driven by the rules, starfield above the atmosphere, smoke lit by
   the same sun level (`SmokeNodes.SetLight`).
3. Harness `atmosphere`: Kerbal X at 0, 5, 20, 40, 70 km and orbit, plus a limb view; Godot vs Unity captures from the same poses (coarse colour
   comparison per altitude, numbers); frame time with shadows on at the pad and in flight.
4. Once at the end: full `dotnet test`, Unity offline compile, Godot `launch`, `ascent`, `shadows`, `plumes`, `map`. Docs + Outcome; roadmap step 8 done.

## Acceptance criteria

- [ ] Rules shared with hand tests; Unity captures unchanged
- [ ] Godot atmosphere/sky/starfield match Unity's at each altitude (numbers), screenshots viewed
- [ ] Frame time recorded
- [ ] Final test/regression run once, green
- [ ] Owner's real saves/settings untouched
- [ ] Docs updated

Do not commit. Report files, numbers, screenshot paths, and every check not run.
