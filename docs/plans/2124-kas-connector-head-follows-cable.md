# 2124: a bare KAS connector's head hangs on the end of the cable

## Problem (owner, 2026-12-01)

With nothing on the winch, a released connector showed a grey box about 1 m across beside a ball at the winch (first fix, in plan 2122's addendum: the box was the
connector's invisible interaction collider on the part-trigger layer, no longer drawn). After that the cable ended in nothing: the connector's head model (the black
ball) stayed at the winch. In the original game it hangs on the cable's end with the connector body.

## Diagnosis

- KAS's cable renderer reads, per end of the cable, a joint config from the part config (`sourceJoint`, `targetJoint`: sphere sizes, the head model's path
  `*CommonConnector*/head`, where it attaches). Every one of them was empty in the stand-ins (`sphereOffset` 0, `modelPath` ''), so no head model was ever put on the end.
- Cause 1: KAS's utility library reads those fields from the module's config node only while the part loader is busy (`PartLoader.IsReady()` false: a prefab's
  load) and copies them from the prefab once it is ready. The stand-in loader said "ready" always, so the prefab's load read nothing and every instance copied nothing.
- Cause 2: the path `*CommonConnector*/head` names the model of the winch's second `MODEL` block by its url. The stand-ins named both roots after the model files
  (both files' root is `KAS_05winch_radial`), so the wildcard found nothing.
- Cause 3: KAS takes the head model object out of the part's model, renames it and puts it on the cable's end. The head draws a part's model from the file, so it
  neither hid the object of the file nor drew the moved one (a model object the mod relocates was not a render object), and the moved object had no texture or
  texture coordinates (the stand-in model build kept neither).

## Change

- `PartLoader.PeriapsisCompiling` (stub) and `NativePartHost.PrefabOf`: the loader is not ready while a prefab's modules load.
- `NativePartHost.BuildModel`: each `MODEL` block's root object is named by the block's url (`RootUrls`, set by `ModelRoots`), after the clips are bound.
- `ModelObjectVisibility.MeshReplaced`: a built model renderer whose object got a new parent or a new name counts as replaced: the render channel draws it where the
  mod put it, and the head hides the file's object by the name it was built with (`BuiltName`).
- `NativePartHost.BuildModelObject` side: the built mesh keeps the file's texture coordinates (`MeshOf`), and each drawn object's material names its main texture
  (`RootExtracts`, `ApplyTextures`, next to the model file) so the render object carries a texture file.
- Harness `kas-cable`: every drawn mod mesh's length and cross-section are logged against the sizes KAS gives (cable 0.035 m, connector head 0.150 m; 10 % over) and
  a thicker one reads FAIL.

## Tests (`modhost/Tests/KasFromDllTests.cs`, `PERIAPSIS_MOD_CORPUS`)

- `Kas_bare_winch_lets_its_connector_hang_on_the_cable_and_lowers_it`: after Release the head model is within 5 cm of the connector body, 4.1 m down; the drawn
  head mesh has the size of the file's mesh (0.12 x 0.12 x 0.15 m, 10 %); no drawn mesh over 0.2 m across (the 1 m cube is gone); the cable's two end nodes are
  where the cable length says (retracted to 1.38 m, extended to 2.36 m); reeled in to 0 m the head is back at its place in the winch (0 m from it).
- Without the fix (the loader ready while loading): the head object does not exist and the test fails at "the cable renderer made no head model".

## Open

- The connector body's centre is the head's centre, 0.15 m from where the cable meets it (KAS's `modelPipeAttachAt`), so the body hangs 0.19 m farther than the cable.
- A mod's `Instantiate`d copy of a model object is not a render object (only a moved or replaced built object is).
