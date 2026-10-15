# 266 task — Godot UI kit, flight readouts and navball

Read `docs/plans/266-godot-ui-kit-navball.md` first, then the step-4 section of `docs/plans/godot/README.md` (the **Look**
brief — style only; the reference images are AI-generated and contain errors not to copy; they are local in
`docs/plans/godot/ux-reference/` if you want to view them), `AGENTS.md`, `godot/README.md`, `docs/23-axes-and-handedness.md`.
Branch `266-godot-ui-kit-navball` is checked out. Stay inside this repo except for the tool paths below.

## Read for context

- `unity/Assets/Periapsis/Scripts/Navball.cs`, `NavballAssets.cs`, `NavballSymbols.cs`, `FlightHud.cs`, `Ui/UiTheme*.cs`, `Ui/UiKit.cs`
- `sim/Presentation/NavReference.cs`, `FlightHudSnapshot.cs`
- `godot/Scripts/Hud.cs`, `Boot.cs`, `Harness.cs`, `TextureCache.cs`, `ModelBuilder.cs`

## Tools

- Godot: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot -- -install "C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program" -craft <craft> -harness <scenario> -out <temp dir>` (`-site orbit` exists from plan 265).
- Unity offline compile: `AGENTS.md` recipe; Unity `C:/Program Files/Unity/Hub/Editor/6000.3.21f1`; csproj in temp.
- Unity MCP via ToolSearch ("unity") for before/after navball readings. If unreachable, say so.

## Blocks

0. **Baseline:** Godot `launch`. Unity via MCP: ball local rotation and prograde marker local position at a fixed attitude.
1. **`NavballPose`** with the plan's unit cases; display frame documented in `docs/23`; Unity `Navball` repointed.
2. **`HudText`** with hand-value tests; Unity `FlightHud` repointed (text identical).
3. **Godot `UiTheme` + `UiKit`** per the Look brief. Every colour, size, radius, font in `UiTheme`. Font: Godot default or an
   OFL font added under `godot/` with its licence file — nothing from the install.
4. **Godot `NavballView`** (SubViewport ball with install texture and symbols, reticle, bezel, single heading tab, throttle
   gauge, speed-mode chip, flanking velocity readouts) and **`FlightReadouts`** (altitude, hold-mode buttons wired to the
   session as Unity does, situation line). Remove the old label HUD.
5. **Harness** `navball` per the plan, plus `-ui-accent <hex>` theme check; screenshots viewed and described. Rerun `launch`.
6. **Finish:** `dotnet test Periapsis.sln`; `powershell -File unity/sync-plugins.ps1`; Unity offline compile (+ MCP after);
   Godot build no new warnings; README; roadmap step 4 progress; plan Outcome with numbers.

## Acceptance criteria

- [ ] Ball/marker and HUD text rules only in `sim/Presentation`; Unity readings: the formula checked in edit mode (rotation diff 0 deg, marker 4.8e-7), live Navball/FlightHud not read in play mode (see Outcome)
- [x] Unit cases pass against hand values (16 new, Sim 2522 passed)
- [x] `navball`: prograde 0.225 px, normal 0.309 px, heading tab equal to HeadingPitchRoll, pad zenith marker 0.0 px and colour match (ribbon read by eye)
- [x] One `UiTheme` change restyles navball, readouts and buttons (`-ui-accent` screenshot pair)
- [x] No colours/sizes outside `UiTheme`; no install-derived font (reviewed by grep for Color/size literals: see below)
- [ ] `dotnet test` green (925 + 2522); plugins synced; Unity offline compile OK; Godot build 24 warnings (unchanged); Godot `launch` numbers unchanged; Editor recompile not checked
- [x] Docs updated

## Notes

- Unity C# 9; `sim/` no engine types; SPDX headers; one Godot class per file.
- Do not tick an unmet criterion; write the number instead.
- Do not commit. Report files, tests, numbers, screenshot paths, and every check not run.
