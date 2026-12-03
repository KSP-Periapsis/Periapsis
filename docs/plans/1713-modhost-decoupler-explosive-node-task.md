# 1713 task: modhost, the decoupler's explosive node and the dry core at circularisation

Plan: `1713-modhost-decoupler-explosive-node.md`. Branch `1713-modhost-decoupler-explosive-node` from `origin/experimental-native-modssupport`.

## Blocks
- [x] Explosive node: the config's stack nodes (`top`, `bottom`, ...) exist on the stand-in's parts (`EnsureConfigAttachNodes`) and the craft's links use them
      (`LinkAttachment` named nodes, `Adopt` with `NodeHolding`; flight via `ExternalPartRequest.AttachLinks`; editor via `ExternalEditorCraftPart` keys).
- [x] MechJeb's `IsUnfiredDecoupler` and `HasActiveOrIdleEngineOrTankDescendant` read (plan Findings).
- [x] Dump: `DumpActiveVesselParts` prints `an=` (attach nodes) and `dec=` (each decoupler's explosive node, parent side, fired, staging) at each `STAGE` line.
- [x] Test: `Craft_link_by_config_node_ids_makes_a_decoupler_explosive_node_the_top_one` (ModHost native).
- [x] Ascent run 1 and run 2 (plan Outcome).
- [ ] Periapsis above 70 km: NOT met (run 2: periapsis -359 km; the core is dry at about 11,965 s).
- [ ] Mun landing: not attempted.
- [x] Native modhost tests: 52 passed, 0 failed (93 skipped, install-backed).
- [ ] Quick tier and warnings: see hand-back.

## Runs
- Install: `C:\tmp\ksp1713`, the KSP-modtest copy (hard links over 50 MB, one locked CKAN file skipped) plus the reference `PartDatabase.cfg`.
- Launch: `PERIAPSIS_KSP_INSTALL`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=MechJeb2,KerbalEngineer,TriggerTech,001_ToolbarControl,000_ClickThroughBlocker,StockAlarmClockDisabler`,
  `PERIAPSIS_QUALITY=0`, `PERIAPSIS_MODHOST_WATCHDOG=5`, `godot.windows.editor.double...console.exe --path godot --audio-driver Dummy --max-fps 30 -- -install ... -saves/-content-settings/-game-settings/-out` (fresh temp folders per run) `-harness editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent`.
- Run 1 (editor-path node ids only): `STAGE` lines show `an=` with `periapsis_*` on the flight parts; core dry at 11,968 s; end periapsis -275 km.
- Run 2 (both paths): `an=` shows `top`/`bottom`; decoupler `top` names the parent (`parentSide=True`); core flameout at 11,968 s; end apoapsis 483 km, periapsis -359 km.
- Output JSON: `harness-editor-part-mods.json` under each run's `-out`; `switchTrace` holds the `STAGE` lines, `stageRequestLog` the first 12 stage requests.

## Not done
- The propellant budget of the circularisation (plan Not done). The Mun landing.
