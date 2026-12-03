# 2118: KAS winch with a grappling hook on its node: "Release" does nothing

**Status:** on branch `2118-kas-winch-coupled-release` (from `experimental-native-modssupport`, tip 391e612b). Committed locally, not pushed, not merged.

## Problem

Owner, 2026-11-30, in game on the modded install (KAS and KIS, native mod host): a W-50 winch (`KAS.W1`) with a KAS Grappling Hook (`KAS.GrapplingHook`,
link type `MdCable`) on the winch's bottom node, built in the editor. In flight the winch window opens (plan 2109), and "Release" "does absolutely
nothing": the window's cable length goes from 0 to 50 m, but the hook does not drop away and hang on the cable.

## Cause

Read with `docs/analysis-tools/modil` (method bodies of the KAS DLL; nothing kept). What the original does for a winch with the hook on its node:

1. At load the winch's `CheckCoupleNode` finds the hook attached to its `bottom` node, and links the connector to it (`LinkToTarget`, actor API): the
   connector state is `Docked`, the link state `Linked`. The winch is `coupleMode = NeverCouple`.
2. "Release cable" (`KASLinkWinch.ReleaseCable`) on a locked connector sets the connector state to `Plugged` when linked (else `Deployed`) and the cable to
   its maximum length. Leaving `Docked`, the joint's `SetCoupleOnLinkMode(false)` runs (log: "Change coupling mode: COUPLED => ATTACHED"): KAS's
   `LinkUtils.DecoupleParts` clears the nodes between the winch and the hook, calls the hook's `Part.decouple(0)` (or `Part.Undock(info)` when it kept
   vessel info) and `vessel.CycleAllAutoStrut()`. The game makes the hook and what hangs under it a vessel of its own; the cable joint holds it.

The native host broke this in three places, one behind the other:

- **KAS never looked for the hook.** The flight's parts come one at a time and the host linked each to its parent after both had started. KAS looks at
  its node when the part starts (`OnStartFinished`, and `OnPartUnpack` through `ValidateCoupling`, which needs the node's part to be there). The hook was
  not linked yet: the winch's link state stayed `Available`, the connector `Locked`, and Release only paid the cable out.
- **The decoupling calls were missing or no-ops.** `Part.decouple` did nothing, and `Part.Undock(DockedVesselInfo)`, `Part.FindPartThroughNodes` and
  `Vessel.CycleAllAutoStrut` did not exist (the last threw `MissingMethodException` in the state machine's leave handler of `Docked`).
- **Nothing split the flight's vessel.** A part a mod takes off its parent stayed part of the sim's vessel: no second vessel, no rope.

## Change

- `modhost/Runtime/NativeModuleProvider.cs`: when a flight part is linked to its parent (`LinkFlightPart`) the original's `GameEvents.onPartCouple` is raised
  for the pair, which KAS's link modules answer by checking their node again (it is how the winch finds the hook).
- `modhost/Stubs/Assembly-CSharp`: `Part.decouple` takes the part off its parent (children, nodes) and raises `onPartDeCouple`, `onVesselCreate`,
  `onPartDeCoupleNewVesselComplete`, `onPartDeCoupleComplete`; `Part.Undock(DockedVesselInfo)`, `Part.FindPartThroughNodes(Part, Part)`,
  `Vessel.CycleAllAutoStrut()` and `Vessel.PeriapsisLeaveCrossfeed`.
- `modhost/Runtime/NativeModuleProvider.Decouple.cs` (new): the provider moves the decoupled subtree to a stand-in vessel of its own at once (the mod keeps
  reading `part.vessel`), re-keys its part registries, and holds the request (`TakeDecoupleRequests`); `ConfirmDecouple` renames the provisional vessel to
  the key of the piece the flight made. The parts stay the same objects: the winch's cable joint is anchored to them.
- `sim/World/ExternalModules.cs`: `IExternalModuleProvider.TakeDecoupleRequests` and `ConfirmDecouple` (defaults: none), `ExternalDecoupleRequest`.
- `sim/Presentation/DemoFreePlaySession.ExternalModules.cs`: `ApplyExternalDecouples` at the head of the external step splits the vessel with the
  same `SplitAtParts` a stage's decoupler uses, moves the part hosts to the piece's key and confirms it; a refused split is reported on stderr.
- `modhost/Runtime/NativeWorld.cs`: `RenameVessel`. The cable's rope needed no change: `SyncVesselLinks` sees the joint's two parts in two vessels now and
  makes the session's rope at the joint's length.
- Harness: `-harness kas-cable` with `PERIAPSIS_KAS_WINDOW=1 PERIAPSIS_KAS_HOOK=1` (a craft that already has the hook; no port craft) logs vessels, links,
  rest length and hook distance each second (`godot/Scripts/Harness/Flight/KasCableCheck.cs`; the close camera is `Boot.FrameKasCable`).
- Docs: `sim/Docs/ModCompatibilityNotes.cs` (KAS row) and `docs/43-mod-compatibility.md`, `known-bugs.md` (the KAS entry: no `Part.Couple`).

## Tests (`modhost/Tests/KasFromDllTests.cs`, `PERIAPSIS_MOD_CORPUS`)

- `Kas_winch_with_a_hook_on_its_node_releases_the_hook_on_the_cable`: probe core, battery, `KAS.W1`, `KAS.GrapplingHook` attached by nodes, in flight on the
  pad. At start the winch's link state is `Linked`, one vessel, no session link. Release cable (part menu event): cable 50 m, two vessels (the hook alone in
  the second), one session link of 50 m rest; Retract cable (6 s): cable 42.98 m, rest 43.02 m; no exception logged.
- `Kas_winch_window_release_lets_a_coupled_hook_hang_on_the_cable`: the same through the window's Release button (`GuiInput`): two vessels, one link, 0
  exceptions.
- The other nine `KasFromDllTests` still pass (10 of 10 in one run with the first new test; the window test passed on its own). A later run of the KAS, vessel
  link and KIS tests together had 27 tests, 11 passed and 16 failed only in the corpus guard (`the mod corpus was changed during this run`: another agent's
  mod run rewrote FAR's settings file in the shared copy while it ran; no test body failed). Quick tier: Data 1393, ModHost 570 (8 skipped), Sim 6278
  (1 skipped), all passed.

## Outcome

- Before: Release took the cable to 50 m and nothing else (one vessel, no link, the winch's link state `Available`, the hook never found). After: the
  winch links to the hook at load, Release splits the hook off as a vessel of its own and the session holds a 50 m rope between the two.
- Harness, `-harness kas-cable -mods KAS -site pad -sun-elevation 80` with `PERIAPSIS_MODHOST_NATIVE=1 PERIAPSIS_MODHOST_NATIVE_MODS=KAS PERIAPSIS_QUALITY=0
  PERIAPSIS_KAS_WINDOW=1 PERIAPSIS_KAS_HOOK=1 PERIAPSIS_HUD=off`, `--max-fps 30 --audio-driver Dummy`, the modded copy as `-install`, temporary `-saves`
  and settings under `C:\tmp\w2118-out`: `vessels 1` until the Release click at 5 s, `vessels 2, session links 1, rest 50.000 m` from 6 s, the hook 0.99 m
  from the winch craft (the craft stands on the pad, the hook on the ground under it), no exception in the log. The picture shows the winch with the
  grappling hook under it and the cable between them (the hook is drawn as its own vessel). The window with the HUD on reads "50.0m / 1.116m" (cable length /
  real length), Release greyed.
- The rope's picture: the mod's cable mesh is one render object (`KAS.W1_101`, 70 points, 64 triangles, about 1.1 m long); a slack rope is the real
  distance, so it is short while the hook is under the winch.

## Open

- `Part.Couple` is not built (a recoupling, the dart attaching to a part, `coupleMode` other than `NeverCouple`).
- The hook's drop is not seen over air: the harness stands on the pad, so the hook rests on the ground. Not run: a winch high over the ground, a hook
  hanging free (the rope's swing is the session's, plan 1877).
- `onPartCouple` is raised at load for every linked pair, which the original does not do; no other loaded mod reacted in the tests run (KAS only). Other
  mod sets were not run with it.
- The split uses the sim's decoupler split without ejection; the piece is named "<craft>-debris" as a stage piece is.
