# Plan 1764: TweakScale through the native host, round 5 (why the rescale does not reach the draft)

Status: partly done (diagnosis only; the size, mass and node change are not in the draft yet). Continues `1761-mod-tweakscale-4.md`. Branch
`mod-tweakscale-5` (from `origin/experimental-native-modssupport` at `0116d99b`). Target `experimental-native-modssupport`, never `main`.

## Goal

FL-T400 at scale 2.5 is drawn 2x, weighs about 8x (TweakScale's mass exponent for tanks), fuel about 8x, attach nodes moved; saved and reloaded
with the same numbers; the launch's sim mass equals the draft's.

## What was found (run table, `C:\tmp\ts5-run1` to `ts5-run7`)

Probe (`PERIAPSIS_TS_PROBE=1`, temporary, removed before this commit) read the throwaway editor part and the TweakScale module's fields.

| run | what changed | result |
|---|---|---|
| 1 | probe on the set path and the part-size read | slider set reaches `tweakScale`=2.5 and `currentScale`=2.5; the handler sets `rescaleFactor` 2.5; `transform.localScale`, `MassScale`, `GetModuleMass` (0) and the attach node positions do not change |
| 2 | reflection of KSPe's `Path.Origin`, the `Icons` cctor | the harness stalled after the hub; not used |
| 3 | DLL rewrite skipped for `KSPe*` (experiment) | KSPe's location is now the install's file, and `Origin` still throws |
| 4 | IL offsets of the exception | `KSPe.IO.Path.Origin` throws at IL 43 (its first `GetDirectoryName` of `typeof(KSPUtil).Assembly.Location`, then `Replace`) |
| 5 | location of the stand-in `KSPUtil` assembly | `Assembly-CSharp` location is `''` (loaded from memory by the Godot runtime); `GetDirectoryName('')` is null, so the `Replace` throws |
| 6 | `partTransform`, `Find("model")`, a direct `ScaleAndUpdate` on the throwaway part | `partTransform` set, `model` found; `ScaleAndUpdate` returns without an exception and leaves `rescaleFactor` 1.25, `localScale` 1, mass 0 |
| 7 | the same, with the slider field `tweakScale` set to the saved `currentScale` (2.5) first | `rescaleFactor` 2.5 after `ScaleAndUpdate`; `localScale` 1 and mass 0 still |

Reading TweakScale's IL (`Scale.dll`, `PluginData/Scale.PartDB.19x.dll`; a throwaway IL reader outside the repo):

- `TweakScale.OnFieldChange` only calls `UpdateIcon` (the toolbar icon). The `Icons` cctor failure there does not stop the rescale.
- `HandleTweakScaleChanged` -> `SetScale(tweakScale)` -> `ScaleAndUpdate` -> `scaler.Scale` -> `DoScale` -> `ScalePart` (`ScalePartModelTransform`, `MoveAttachmentNodes`, ...). `ScalePartModelTransform` sets `part.rescaleFactor` from `prefab.rescaleFactor * ScalingFactor.absolute.linear` and scales the `model` child.
- On load: `RestoreScaleIfNeededAndUpdate` -> `RescaleAndUpdate` -> `Restore` -> `DoRestore` -> `ScalePart`. `IsScaled` reads `currentScale` against `defaultScale`, but the scaling factor comes from `tweakScale`, which is not persistent and stays at the config's 1.25 after load. That is why the reloaded part does not rescale (run 6), and why setting it from `currentScale` does (run 7).

So there are two blockers in the path, both in the host (stand-ins), not in TweakScale:

1. **The loaded slider field is not the saved size.** TweakScale's `tweakScale` is set from the craft's `currentScale` by a step the host does not run. Not yet found which: `OnLoad` / `Start` / the first update did not set it (run 6). The fix is to find the step TweakScale runs in KSP (candidates: `OnLoad`, `Start`, the first update through `DoFirstUpdate`), not to copy the value by hand.
2. **The mass does not follow even when the rescale runs.** Run 7: `rescaleFactor` 2.5, `GetModuleMass` 0, `MassScale` 1. `MassScale` is set by something after `ScalePart` (not yet found); `localScale` of the part root is not the model (the model child's scale was not read after the rescale).

Also: `KSPe.IO.Path.Origin` needs `typeof(KSPUtil).Assembly.Location` to be a path under `KSP_x64_Data/Managed`; the stand-in `Assembly-CSharp` is loaded from memory, so `Location` is empty. The effect is that TweakScale's `Icons` cctor fails (the toolbar icon). It is not the blocker for the rescale (see above), but it logs a stack on every field change. Fixing it needs the stand-in assembly loaded from a file (a host change), not a copy of KSPe's code.

## Changed in this commit

- `modhost/Runtime/NativeModuleProvider.cs`: a part's stock attach nodes (from the config, `node_stack_*`) get `originalPosition` and `originalOrientation` as well as `position` and `orientation`. It was left zero, so a mod that scales from the original (TweakScale's `MoveAttachmentNodes`) had nothing to scale from. Not yet measured in the draft.

Nothing else in the host or the sim changed. The probe, the rewrite experiment and the slider experiment were reverted before this commit.

## Harness

`editor-part-mods -mods-tweakscale` (default 2.5) on the copy `C:\tmp\ts5-install` (reference install plus `GameData/TweakScale` and `GameData/999_Scale_Redist.dll`
from `TweakScale-2.4.8.9.zip`, SHA-256 `436AF514...3BEC`, checked). The runs stalled or ran long on the shared machine (the launch step was not reached in any run;
no `harness-editor-part-mods.json` was written). The only pictures are run 1's: `C:\tmp\ts5-shots\ts5-editor-set-run1.png` and `ts5-editor-reloaded-run1.png`.
They show the stock FL-T400 at its stock size (slider `Scale: 1.25`, knob at the left end, readout `1 part, 0.250 t dry`), before any change to the draft.

## Numbers

- Dry mass 0.250 t (stock) before and after the set, in the draft and in the reloaded craft. Fuel 180 / 220 units (stock). Size: stock.
- Stand-in part `rescaleFactor` 1.25 on load (stock), 2.5 after the set (run 1) and after the direct rescale (run 7).

## Not done

- The size on the pad and in the draft (the model's scale is not applied; the draft reads the stock model).
- The mass (the draft's dry mass stays 0.25 t; `GetModuleMass` is 0 after the rescale).
- The resources (`ResourceMaxAmounts` reported but not applied to the draft's tanks) and the attach node offsets in the draft.
- Save and reload of a scaled part: the saved craft keeps `currentScale = 2.5`, but the reloaded part does not rescale (the `tweakScale` restore above).
- The launch (sim mass equals draft mass): not measured.
- The part window's readout after the set still shows 1.25 (plan 1761).
- Pictures before and after scale, after reload, and on the pad (only run 1's two stock pictures exist).
