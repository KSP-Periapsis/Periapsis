# 1621 task: modhost native DLL layer, slice 10

Plan: `1621-modhost-slice10.md`. Done by one delegated agent on the experimental branch `experimental-native-modssupport`.

## Steps
- [x] Goal 0: plan 1620's Outcome and task doc pointed at each other; the task doc now has a Runs table with 1620's numbers, the Outcome lists the tests.
- [x] Census: references into every game-side assembly (`Assembly-CSharp*`, `UnityEngine`, `UnityEngine.*`) are counted, stood in for or not (`GameRefs`/`GameMissing`,
  `LastAssemblyCounts`, an `ASSEMBLY` line per referenced assembly); the plan-1620 stand-in measure is kept beside it.
- [x] `Stubs/Assembly-CSharp/Engines.cs`: `EngineType`, `Propellant`, `ModuleEngines`, `ModuleEnginesFX`, `MultiModeEngine`, `ModuleRCS`, `ModuleRCSFX`; `Vessel.staticPressurekPa`,
  `GameHooks.EnginesDrawResources`; `PartModuleList.GetEnumerator` returns the list's enumerator; `AnimationState.blendMode`.
- [x] `KSPField`: `guiUnits` is a property, `guiActiveUnfocused` and `unfocusedRange` fields (the corpus's named-argument kinds); before, reading the attribute threw and the field was left out.
- [x] The world gives `PartResourceLibrary` the install's resource densities (`GameHooks.ResourceDensity` was never set).
- [x] `NearFuturePropulsionFromDllTests`: `VariableISPEngine` from NearFuturePropulsion.dll on `vasimr-125` against the port at 0, 25, 50 and 100 %.
- [x] `Stubs/UnityEngine.CoreModule/Camera.cs` (`Camera`, `CameraClearFlags`, `DepthTextureMode`, `TransparencySortMode`, `RenderTexture`).
- [x] `Stubs/UnityEngine.CoreModule/RectTransform.cs`: `RectTransform` (replaces the object's `Transform` when added), `RequireComponent`, `Object.Instantiate`, `UnityEvent`/`UnityAction`.
- [x] New stand-in assemblies `UnityEngine.UIModule` (`Canvas`, `CanvasGroup`, `CanvasRenderer`, `RenderMode`, `RectTransformUtility`), `UnityEngine.UI` (event system, graphics,
  selectables, layout types; `CanvasUiRecorder`), `UnityEngine.AssetBundleModule` (`AssetBundle`, loads nothing); added to `StandIns`, the solution and the Godot head's alias list.
- [x] `GuiRecorder.Contributors`/`AddWindow`/`TryTakeAnswer`/`TakeMove`: the canvas recorder adds its windows to the same pass; `CanvasUiTests`.
- [x] Text: `ExternalGuiTextEdit.Selection`/`Selected`/`Replace`/`Wrap`, `ExternalClipboard`; Godot `ExternalGuiLayer`: text areas wrap and take Enter, Ctrl+A/C/X/V, Shift+arrows select,
  typing replaces the selection; `GUIUtility.systemCopyBuffer` is the head's clipboard.

## Runs
See the Outcome of `1621-modhost-slice10.md` (all numbers are there; this file lists the steps only).
