# Plan 1757: TweakScale through the native host, round 3 (the patch, the module, the scale field)

Status: partly done. Continues `1750-mod-tweakscale.md` and `1753-mod-tweakscale-2.md`. Branch `mod-tweakscale-3` (from `origin/experimental-native-modssupport`
at `f6c7fb98`). Target `experimental-native-modssupport`, never `main`.

## Goal

Question from the owner: TweakScale's `ModuleTweakScale` never reaches a part. Its own patches (`GameData/TweakScale/patches/**`, ModuleManager syntax) are what
add `MODULE { name = TweakScale }` to the stock parts. Check (a) whether our patcher applies them, (b) whether the native host instantiates a DLL module named
in a part's MODULE list. Then the harness: a fuel tank, its scale set to 200 % in the part window, mass and size read back, saved, reloaded, launched.

## What was found

**(a) The patcher, and why no patch reached the fuel tank.** The stock fuel tank's patch is `@PART[fuelTank]:NEEDS[Squad,TweakScale] // FL-T400 Fuel Tank KSP >= 1.5`
followed by `{ %MODULE[TweakScale] { type = stack defaultScale = 1.25 } }`. Our container parser (`data/Config/ConfigParser.cs`) decided pair-or-node by looking
for a `=` anywhere on the line, and a `=` inside the trailing comment (`KSP >= 1.5`) made the header a pair with the key
`@PART[fuelTank]:NEEDS[Squad,TweakScale] // FL-T400 Fuel Tank KSP >`. Its brace was then an orphan and the file failed to parse. The whole
`Squad/FuelTanks.cfg` and every other TweakScale patch file written that way (`Squad/Aero.cfg`, `Cargo.cfg`, `Communication.cfg`, ...) was dropped.
Measured on the install copy (`TweakScalePatchTests`, before the fix): the fuel tank's final config has `MODULE { ModulePartVariants }`,
`ModuleCargoPart`, and no TweakScale module; the patch report read `1582 applied (1447 matched nothing)`, the boot log read `Config database: 2 files failed
to parse` (the two were `Squad/Science.cfg` and `020_ScaleExponents.cfg`, below).

**Fix (generic, no mod name).** `ConfigParser`: a `=` counts as the pair separator only when no trailing comment (a `//` at the start of the line or after a
blank) comes before it. A `//` inside a word (a URL key) does not start a comment. Tests: `ConfigParserTests.A_header_with_a_trailing_comment_holding_an_equals_sign_is_a_node`,
`A_url_key_is_still_a_pair`. After the fix the fuel tank carries `MODULE { name = TweakScale, type = stack, defaultScale = 1.25 }`
(`TweakScalePatchTests.Fuel_tank_patched_by_TweakScale_carries_its_module`, install-backed). The patch report on the install copy: `1953 patch statements,
1878 applied (1454 matched nothing), 75 gated off by :NEEDS`, up from `1618 / 1582 / 36`.

**(b) The native host does instantiate it.** The module's class is `TweakScale.TweakScale` (not `ModuleTweakScale`: the name the earlier plans used was
wrong). `NativeModLoader` keys DLL PartModule classes by simple name, so the part's `MODULE name = TweakScale` resolves. The harness on the fixed build reports
`shipModules: fuelTank: TweakScale.TweakScale` (before: none). Its addons start (15 of them, `shipModules` and `addons` in the checkpoint JSON).

**Stand-in gaps found on the way** (each one was an exception logged on every frame of the editor and flight, or a field that never appeared):

- `UnityEngine.Debug.logger` (TweakScale's log class read it in its static constructor; every log call threw). Added as a property over `unityLogger`.
- `HighLogic.fetch` (a static **field**, `ldsfld`; TweakScale's flight code read it every frame, 2,123 throws in one run). Added as a static field
  made last in the class (its constructor reads the other statics). A property would not satisfy `ldsfld`.
- `HighLogic.GameSaveFolder` (a static field, the same frame-by-frame read). Added as a static field, `""` until a game is named (the value does not follow
  the game: a field cannot; [H] that TweakScale only reads it for a log name).
- `ConfigNode.SetValue(string, string, string, bool)`: KSP's overload (the value of the first pair named `name` whose value is the old one becomes the new
  one, or the pair is added with `createIfNotFound`). Added [H]: the semantics are read from the call site's use, not from a reference. Before it, the
  craft launch stalled on the throw (`NativePartHost.Create`).
- `UI_ScaleEdit` and `UI_Label` (KSP's editor controls; TweakScale's `Scale.dll` names them). Added: `UI_ScaleEdit : UI_FloatRange` (so the head draws a slider),
  `UI_Label : UI_Control`. `UI_ScaleEdit.intervals` (a `float[]`) resolves; **`UI_ScaleEdit.incrementSlide` does not** (tried `float` and `double`; the
  attribute fails with `MissingFieldException`, so the field falls back to a plain `UI_FloatRange` 0 to 1, see below). Its type is still open.

**Config files still failing to parse (not fixed).** `Squad/Science.cfg` (a stray `{` after a `#@TWEAKSCALEBEHAVIOR[...] { }` line in the Magnetometer
patch) and `020_ScaleExponents.cfg` (an unclosed node at end of file: 64 opening and 63 closing braces in TweakScale's own file). Our parser treats both as
errors on purpose (`UnparsedConfigWarningsTests` asserts the unclosed-node error), so they stay errors. Effect: the exponents file and the Science patches
are not applied.

**The scale field.** The part window shows `Scale: 1.25` as a slider (`ExternalField:2:f:tweakScale`) and a `TweakScale is: Active` action. But the slider's
range is **0 to 1** (the `UI_FloatRange` default), not the range TweakScale declares, because the attribute fails to build (the `incrementSlide` member above).
With the range at 0 to 1, a requested 200 clamps to 1, which is the value the slider already shows, so no value change reaches the field. The
requested 200 % was therefore **not set**, and the set path (`EditorSetField`) did not run.

## Harness

`editor-part-mods -mods-tweakscale` (`godot/Scripts/Harness/Editor/EditorCheck.TweakScale.cs`) places a stock fuel tank, reads the window's sliders and the
stand-in part's mass and rescale factor and the module's `currentScale`/`defaultScale`, sets the slider to `PERIAPSIS_TWEAKSCALE_VALUE` (default 200), reads
everything again, saves, reloads, reads again, writes `harness-tweakscale-checkpoint.json` (before the launch: the launch can stall the run), then presses
Launch and checks that the craft lands. Run in `C:\tmp\ts3-run7` (last full run; the checkpoint was written, the launch did not finish within the run's
time limit; no final JSON).

Numbers from the last run (checkpoint JSON, `C:\tmp\ts3-run7\harness-tweakscale-checkpoint.json`):

| | before | after the set | after save and reload |
|---|---|---|---|
| slider text | `Scale: 1.25` | `Scale: 1.25` | `Scale: 1.25` |
| slider value / range | 1 (range 0 to 1) | 1 | |
| TweakScale `currentScale` / `defaultScale` | 1.25 / 1.25 | 1.25 / 1.25 | 1.25 / 1.25 |
| stand-in part `mass` / `rescaleFactor` | 0.25 / 1.25 | 0.25 / 1.25 | 0.25 / 1.25 |
| draft mass (`MassTonnes`) | null (from config) | null | 0.25 |
| saved craft: TweakScale lines | | `ship = TweakScale harness` only | |

So: **mass did not change, size did not change, the scale did not change.** The module is on the part and reports its values; nothing set it.

Pictures (`C:\tmp\ts3-shots`): `editor-tweakscale-set.png` (the part window with `Scale: 1.25` at the slider's right end, and `TweakScale is: Active`),
`editor-tweakscale-reloaded.png` (the same after the save and reload).

## Not done

- **The set.** Needs the `UI_ScaleEdit` attribute to build, which needs the type of `incrementSlide` (not float, not double, to be tried: `int` and the
  members' own signatures are the next check; read the attribute blob, do not guess). Then the range is TweakScale's and 200 % can be set.
- **The rescale in the sim.** Even with the value set, nothing in the sim reads the module's scale: the part's mass, size and attach nodes are the stock
  part's (plan 1750's "Not done"). The stand-in part's `mass` and `rescaleFactor` are not what the sim reads.
- **Launch.** Not verified (the run did not reach a landed craft).
- **Save and reload of a scaled part.** Nothing to save yet (no value changed).
- **Test copies.** `TweakScaleFromDllTests` (corpus-gated) was not re-run in this plan.

## Outcome

Done (the patch and the module):

- (a) The patcher applies TweakScale's patches once the container parser reads a header with a trailing comment. The stock fuel tank carries
  `MODULE { name = TweakScale, type = stack, defaultScale = 1.25 }` (install copy; `TweakScalePatchTests`). Patch report: 1878 of 1953 statements applied
  (was 1582 of 1618), 75 gated off by `:NEEDS`.
- (b) The native host instantiates it: `shipModules: fuelTank: TweakScale.TweakScale`, 15 addons started, the layer's assemblies and failures listed in the
  checkpoint JSON. The earlier plans' class name `ModuleTweakScale` was wrong; the class is `TweakScale`.
- Stand-in gaps closed for the mod's per-frame reads and its addons: `Debug.logger`, `HighLogic.fetch` (a field), `HighLogic.GameSaveFolder`
  (a field), `ConfigNode.SetValue(string, string, string, bool)` [H], `UI_ScaleEdit` (with `intervals`), `UI_Label`. The per-frame exception trace
  (2,123 lines in one run) is gone.

Not done (the scale):

- The 200 % was **not set**: the scale slider's range is 0 to 1 because the `UI_ScaleEdit` attribute fails (`UI_ScaleEdit.incrementSlide` is
  not found as a `float` or as a `double`), so the value clamps to the slider's current 1 and no change reaches the field.
- Mass and size did not change, because nothing was set; and even with the value set, the sim does not read the module's scale (plan 1750 "Not done").
- The launch of the reloaded craft did not finish within the run (no final JSON); the checkpoint before it is in `C:\tmp\ts3-run7`.

Tests: quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1313 of 1313 passed (2 new: `ConfigParserTests`), ModHost.Native 68 of
68, Sim 6175 passed, 1 skipped (of 6176). No `warning CS` line in the quick-tier output. The godot head and the solution are rebuilt
once more in the merge worktree before the push (see the report).

Pictures (`C:\tmp\ts3-shots`): `tweakscale-set-run7.png` (after the slider set: `Scale: 1.25`, `TweakScale is: Active`) and
`tweakscale-reloaded-run7.png` (the saved craft loaded back: the same window, `Loaded TweakScale harness.craft`). Both show the stock fuel tank at its
stock size and the slider at its right end. Nothing in them changed from the stock tank.

Next step (for the owner's decision): the type of `UI_ScaleEdit.incrementSlide` (read the attribute's named-argument blob in the mod DLL, not a guess),
then the sim's read of the module's scale.
