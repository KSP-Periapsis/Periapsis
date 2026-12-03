# 1960: the GUI pass's allocation (launch, 55 mods)

**Status:** branch `1960-modhost-gui-pass-alloc` (worktree from `origin/experimental-native-modssupport` at `d4070383`). Committed on the branch, not pushed. The GUI pass fell from 174 to 54 KiB a frame; the whole launch from 849 to 698 KiB a frame.

## Goal (from the brief)

Follow plan 1957. On the 55-mod launch the total allocation is about 830 KiB a frame and the `np.gui` scope about 174 KiB. Find what of the GUI pass is ours (its per-pass `ToArray`, the stand-in GUI calls the mods' `OnGUI` bodies make, the conversion to the sim's model) and cut it. Leave the mods' own allocations alone and list them. If time remains, the save-state `FieldInfo.GetValue` boxing (about 74 KiB). Then an uncapped frame-time A/B against a baseline worktree.

## 1. Where the GUI pass allocated

Measured with `PERIAPSIS_FRAME_PROF=alloc`, `PERIAPSIS_MOD_LAPS=1`, `PERIAPSIS_PART_LAPS=1` (KiB a frame, mean after warm-up, the 55-mod launch):

| Scope | Base | Branch |
|---|---|---|
| `alloc.KiB-per-frame` (total) | 848.7 | 698.0 |
| `session-step` | 585.2 | 457.9 |
| `np.world-tick` | 129.4 | 122.5 |
| `np.gui` | 174.3 | 53.5 |
| `np.gui.onGUI-send` (the sends, the stand-in calls, the mods' bodies) | 117.2 | 32.6 |
| `np.gui.window-models` (the recorder's windows to the sim's model) | 52.1 | 18.3 |
| `np.gui.end-pass` | 2.5 | 2.5 |
| `ext.host.save-state` (section 4, not changed) | 73.8 | 73.8 |

`gui.send.behaviours` read 2,916 behaviours a pass and `gui.send.sent` 24: the pass copied all 2,916 behaviours into a new array every frame (about 23 KiB) to send OnGUI to 24 of them. Every control drawn by the stand-in made an element object of about 180 bytes, and every element was converted again into an `ExternalGuiElement` record of about 240 bytes, about 220 of them a frame.

## 2. Changes

- **The pass's behaviour copy (`modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`).** `SendToAllUnderCulture` copies the behaviours into a buffer kept between passes, as the tick already does (plan 1948). A pass entered from inside one of its own sends takes its own buffer.
- **Elements are pooled (`modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`).** A pass takes its elements from a pool and resets them (`GuiElement.Reset`, every field); a pool entry is reused by the next pass. Nothing holds an element past its pass: the sim's model is built from them before the next pass begins.
- **The window models are kept when a window is unchanged (`modhost/Runtime/GuiWindowModels.cs`, new).** A window whose elements and fields equal those of the previous pass gets the previous model back (the records are immutable). Floats are compared by their bits, so a copy is the same value exactly; the texture publish runs as the conversion runs it, so a texture whose pixels changed under the same name is still published. A changed window is converted again as before.
- **Diagnostics without strings (`NativeModuleProvider.cs`).** The per-window "first and last pass" table is keyed by a tuple (the concatenated key was two strings per window per pass), and the LINQ in the conversion is loops.
- **Keys and events (`GuiRecorder.cs`, `Gui.cs`).** A control's key is made once per (owner, window, index) and kept (three strings per interactive control, every pass before). The repaint and press events of a pass are two reused objects, reset per use, not an `Event` per window and per pass.
- **Layout options (`Gui.cs`).** `GUILayout.Width(x)` and the other options return a shared option for their kind and value (they are immutable).

## 3. What is still allocated (not cut here)

- `np.gui.onGUI-send` 32.6 KiB a frame: the OnGUI bodies of the 24 behaviours sent, which are the mods' own allocations (their `GUIContent`, `GUIStyle`, `params` arrays, string formatting), and the stand-in's per-window objects (`GuiWindow`, its `Elements` list growing, `Context`, `LayoutGroup`, `Stack`, and one screen layer per behaviour that sends). Not split further: a per-mod attribution would need laps inside each mod's `OnGUI`, which the laps do not reach. Plan 1954's per-behaviour scope is the tool for that (`PERIAPSIS_PART_LAPS=1` names the time, not the bytes).
- `np.gui.window-models` 18.3 KiB: the windows whose content changed this pass (their models are built again) and the texture calls.
- `ext.host.save-state` 73.8 KiB (section 4): not touched.

## 4. Save-state boxing (not done)

`ext.host.save-state` still reads 73.8 KiB a frame over 70 calls; it is the `FieldInfo.GetValue` boxing of plan 1952's field reads. Not attempted in this plan: the GUI pass was the larger and clearer cut, and the remaining time went to the measurements below.

## 5. Measurements

Harness: `-harness launch`, the 55 names of plan 1891 in `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods`, `PERIAPSIS_MODHOST_NATIVE=1`, install read only, `PERIAPSIS_QUALITY=0`, `PERIAPSIS_HARNESS_STALL_S=600`, `--audio-driver Dummy`, a fresh `-saves` and `-content-settings` per run, one launch at a time. The allocation runs used `--max-fps 30` and `PERIAPSIS_FRAME_PROF=alloc` (the profile adds cost; not a timing run). The frame-time runs were uncapped: no `--max-fps`, `vsync` false and `maxFps` 0 in the run's `-game-settings`, `PERIAPSIS_FRAME_PROF=1`, no laps. Base = a detached worktree of `origin/experimental-native-modssupport` (`d4070383`) built Debug with the same command; the branch's worktree built Debug too.

Frame time, uncapped, mean after warm-up (ms), two runs each, alternating (base, branch, base, branch):

| Run | Base mean | Branch mean | Base p95 / branch p95 | Frames over 50 ms (base / branch) | Worst frame (base / branch) |
|---|---|---|---|---|---|
| 1 | 18.30 | 19.04 | 32.7 / 32.6 | 2 / 1 | 60.9 / 379.0 ms |
| 2 | 18.09 | 21.14 | 31.8 / 45.4 | 0 / 19 | 42.1 / 70.5 ms |

**Not a clean result.** The machine was shared (other agents' Godot processes were running during the runs), and the second branch run had 19 frames over 50 ms. The means do not show a gain: the branch was 0.7 ms slower in the first pair and 3.1 ms slower in the second. The change adds per-window compares and removes allocation, so it should not cost frame time, but these runs cannot show that either way. A quiet-machine A/B (two runs each, or a fresh pair with `PERIAPSIS_FRAME_PROF=1` and no other Godot process) is the next measurement.

## 6. Tests

- New `modhost/Tests/GuiPassAllocTests.cs` (6 tests): a control's key is the same string in every pass; a reused element draws what a fresh one would; a click still answers its button after pooling; a warm pass allocates under 4 KiB (904 bytes measured, the test's own `params` arrays included); only the last pass's elements are listed; a window drawn the same keeps its model and a changed one gets a new model.
- Quick tier (`--filter "Tier!=Install&Tier!=Slow"`): Data 1,347 passed; Sim 6,215 passed, 1 skipped; ModHost.Native 387 passed, 7 skipped (the 6 new GUI tests among them, plus the 3 culture tests of plan 1957).
- Build: `Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| A reused element keeps a field from the previous pass | Medium | `GuiElement.Reset` names every field; the reuse test compares the drawn values |
| A window model reused when its content differs | High (head shows stale UI) | Field-by-field comparison with the same texture calls the conversion makes; the cache test checks a changed window gets a new model |
| An element read after its pass | Low | Only the conversion and the canvas tests read the last pass; the pool is reused at the next pass's start |
| The shared option and key caches grow | Low | Each is cleared at a fixed size (512 options, 8192 keys) |

## Future Enhancements

1. Per-mod bytes of the OnGUI bodies (the 32.6 KiB): a byte scope around each behaviour's send, in the `PERIAPSIS_PART_LAPS` style.
2. Pool the stand-in's `GuiWindow` objects and their element lists (one per window per pass).
3. The save-state `FieldInfo.GetValue` boxing (74 KiB, section 4).
