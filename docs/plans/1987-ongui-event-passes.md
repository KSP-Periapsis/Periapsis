# 1987: OnGUI runs once per engine event, as the engine does (Layout, Repaint, then each input)

Branch `1987-ongui-event-passes`, from `origin/experimental-native-modssupport` (1203bc08, plan 1985). Not pushed.

## Goal

Plan 1985 left one question open, `[H]`: the real game may run more than one GUI pass a frame (a layout event and a repaint event), and the stand-in
ran one. The brief for this plan: make the stand-in's OnGUI calls follow the engine's documented model, so that mods which depend on the order and
on `Event.current.type` (GUILayout needs a Layout pass before its Repaint; MechJeb's menu animation advances per OnGUI call) see the same sequence.

## The model

Unity documents that `OnGUI` is called more than once a frame: once per event, with `Event.current` set to that event, and that `Layout` and
`Repaint` are events of their own; GUILayout's controls are laid out in the Layout call and drawn in the Repaint call that follows [P] (public
Unity docs on `Event`, `EventType` and `MonoBehaviour.OnGUI`). A mouse press reaches every `OnGUI` as its own call, and a layout call precedes it
so that the controls it hit-tests exist [P].

The stand-in now sends, per frame, a `Layout` pass, then a `Repaint` pass that is published. Each queued input (`GuiInput`) is its own pass,
run after a `Layout` pass, then the `Repaint` pass that shows what the mod now draws:

| Call | Passes (Event.current.type) | Published |
|---|---|---|
| `GuiPass()` (a frame) | Layout, Repaint | after Repaint |
| `GuiInput(Press)` | Layout, MouseDown or MouseUp, Repaint | after Repaint |
| `GuiInput(Click)` | Layout, MouseUp, Repaint | after Repaint |
| `GuiInput(Value)` / `Move` | Layout, MouseDrag, Repaint | after Repaint |
| `GuiInput(Scroll)` | Layout, ScrollWheel, Repaint | after Repaint |
| `GuiInput(Text)` | Layout, KeyDown, Repaint | after Repaint |

The event type of each input is the stand-in's choice from the engine's event names, not a copy of the engine's input mapping [H].

What each kind of pass does in the stand-in (`modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`):

- **Layout** runs every behaviour's OnGUI with `Event.current.type == Layout`. Its windows are recorded and then dropped; nothing the head reads
  changes. Its elements come from the other of two element pools, so the last published pass's elements are intact.
- **Input and Repaint** publish their windows (an input pass's windows are replaced by the Repaint that follows it).
- **Answers** (`Click`, `SetValue`, `SetText`, `Scroll`) and window **moves** are taken only by an input pass. A layout or repaint pass draws the
  control with its answer still queued; the input pass that follows takes it. Unanswered input is dropped at the end of its input pass.
- **Presses** (plan 1953) are delivered only in an input pass, to the window they were queued for. Every other window sees `EventType.Ignore`
  during a press pass, and the pass's type (at mouse position -1, -1) otherwise. A non-press input's type is seen by every window.

## Changes

- `modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`: `BeginPass(EventType type = Repaint)`, `IsInput`, `InputPass`; `EndPass` publishes
  for every pass but a layout pass and ends the queued input only for an input pass; the answer, move and press takers check `InputPass`; two
  element pools used in turn (plan 1960's pool, kept intact across a layout pass).
- `modhost/Stubs/UnityEngine.IMGUIModule/Gui.cs`: the `Event` comment (the layer no longer runs one pass).
- `modhost/Runtime/NativeModuleProvider.cs`: `GuiPass()` is the Layout and Repaint passes, `RunGuiPass(type)` one OnGUI call,
  `PublishGuiPass()` the window models after a Repaint; `GuiInput` is Layout, the input's pass, Repaint. The `np.gui.*` laps keep their names;
  a frame's `np.gui.onGUI-send` is now the sum of two sends.
- Tests: `modhost/Tests/GuiEventPassTests.cs` (new, 4 tests); `GuiPressTests`, `GuiPassAllocTests`, `CanvasUiTests`, `CanvasLayoutTests` answer
  their clicks, presses and wheel in an input pass (they called `BeginPass()`, a repaint, which no longer takes an answer).

## Measurements

Launch with the standard `-mods` list (`modhost/README.md`, 60 entries), `-harness launch`, `PERIAPSIS_MODHOST_NATIVE=1`,
`PERIAPSIS_MOD_LAPS=1`, `PERIAPSIS_QUALITY=0`, `--max-fps 30`, `--audio-driver Dummy`, Debug builds of both heads, one launch at a time, fresh
`-saves`, `-content-settings` and `-game-settings` per run, 900 frames each. Base = `1203bc08` in a detached worktree; branch = this plan.
Two runs each, alternating base and branch. Each run has one mod exception, the same as the base's (pre-existing, not this change).

Allocation (`PERIAPSIS_FRAME_PROF=alloc`, KiB per frame, mean after warm-up; the scope `np.gui` is once a frame, its `onGUI-send` is the sum
of the frame's OnGUI calls):

| Scope | Base run 1 | Base run 2 | Branch run 1 | Branch run 2 |
|---|---|---|---|---|
| `np.gui` (the GUI pass) | 376.7 | 375.9 | 711.7 | 712.3 |
| `np.gui.onGUI-send` | 344.4 | 344.0 | 683.6 | 683.8 |
| `np.gui.window-models` | 29.8 | 29.3 | 25.6 | 25.9 |
| `alloc.KiB-per-frame` (total) | 973.3 | 944.7 | 1287.7 | 1296.0 |

The GUI pass allocates about 376 KiB a frame before and 712 KiB after: a second OnGUI call a frame, and each call costs about what the
one call cost (342 KiB against 344). Those bytes are the mods' own OnGUI bodies (their `GUIContent`, `GUIStyle`, `params` and strings), which
this plan does not change.

Time (`PERIAPSIS_FRAME_PROF=1`, ms per frame, mean after warm-up; `np.gui` once a frame, the sums of its calls):

| Scope | Base run 1 | Base run 2 | Branch run 1 | Branch run 2 |
|---|---|---|---|---|
| `np.gui` (the GUI pass) | 2.106 | 1.864 | 3.261 | 2.771 |
| `np.gui.onGUI-send` | 1.809 | 1.625 | 3.003 | 2.547 |
| `np.gui.window-models` | 0.228 | 0.176 | 0.191 | 0.164 |
| frame time, mean after warm-up | 21.04 | 18.95 | 20.65 | 18.62 |
| frames over 50 ms after warm-up | 3 | 1 | 0 | 0 |

The GUI pass costs about 1.0 ms more a frame (1.99 ms mean base, 3.02 ms mean branch). The whole frame's mean does not show it: the two base runs
differ by 2.1 ms from each other, and the branch runs fall inside that spread. The frame runs were capped at 30 (the brief's option), so the frame
mean is the cap-free loop's, but the cap shares the machine; treat the frame row as no measurable change, not as a gain.

## Tests

- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1,347 passed; ModHost.Native 411 passed, 7 skipped
  (the 4 new `GuiEventPassTests` among them); Sim 6,216 passed, 1 skipped. Three `Passed!` lines.
- With `PERIAPSIS_MOD_CORPUS=<install>` (the owner's mod-test install, read only), ModHost.Native tests for `FlightComputerModsTests`,
  `ModGuiWindowTests`, `GuiPressTests`, `GuiPassAllocTests`, `KisInventoryGuiIlTests`, `GuiEventPassTests`, `CanvasUiTests`, `CanvasLayoutTests`:
  35 passed, 0 failed. The plan 1985 helper (`StepUntilMenuSettles`) settles in both menu tests.
- Build: `Periapsis.sln --no-incremental` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors.

TESTS_PENDING

## Tests

## Not done

- The toolbar press (`ToolbarPress`) still calls `GuiPass()` directly, not through an input pass. Its click is a toolbar button, not a control of
  a window; moving it to an input pass is a follow-up.
- The MechJeb menu's animation: MechJeb advances its window by `Time.deltaTime` per OnGUI call (plan 1985), so with two calls a frame the stand-in's
  close now takes half the frames it took. Whether the real game's close takes 0.5 s or 1 s of wall time is still the open `[H]` of plan 1985; this
  plan makes the stand-in send what the model says and does not claim the timing. The plan 1985 helper settles either way.
- Per-mod bytes of the OnGUI bodies (plan 1960's future enhancement 1) are not split out.
