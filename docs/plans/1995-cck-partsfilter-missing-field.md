# 1995: CommunityCategoryKit's `PartsFilter.CheckPart` reads a missing `AvailablePart.tags`

**Status:** on branch `1995-cck-partsfilter-missing-field` (from `origin/experimental-native-modssupport` at `0923ef7b`). Committed locally, not pushed.

## Goal

In every launch and ascent harness run with the standard `-mods` list (`modhost/README.md`), the only mod-logged exception was
`System.MissingFieldException` at `CCK.PartsFilter.CheckPart` (CommunityCategoryKit). It failed the scenario. Find the member the
mod reads, give the stand-in the game's meaning, fill it from our data, and show the exception gone.

## 1. The missing member

The IL of `CCK.dll` (read with `docs/analysis-tools/modil`, `--type PartsFilter`; no load, no decompile):

    CCK.PartsFilter::CheckPart
      ldarg.1
      ldfld AvailablePart::tags
      ldarg.0
      ldfld CCK.PartsFilter::tag
      callvirt System.String::Contains
      brfalse.s ...
      ldarg.0
      ldfld CCK.PartsFilter::avParts
      ldarg.1
      callvirt List<AvailablePart>::Add
      ret

So `CheckPart` reads `AvailablePart.tags` (a `string`: the `String::Contains` call on it) of every part in the list, and adds the part
when its tag is inside. The stand-in `AvailablePart` (`modhost/Stubs/Assembly-CSharp/World.cs`) had no `tags` member, so the JIT threw
`MissingFieldException` the first time `CheckPart` was compiled. The mod's other reads (`PartsFilter.tag`, `avParts`, `title`) are the
mod's own fields and were already fine.

## 2. The fix

- `modhost/Stubs/Assembly-CSharp/World.cs`: `AvailablePart` gets `public string tags = "";`, documented as the part's search tags.
- The same file, `PartLoader.Fill`: `tags = (node.GetValue("tags") ?? "").ToLowerInvariant()`, from the database's patched PART node
  (the same node `partConfig` holds).

**Meaning.** The PART node's `tags` value is the part's search tags. The lower case is inferred [P]: CCK lower-cases its own filter tag
before the test, so the game's tag text is lower case for the test to match. Corpus check: the PART `tags` values sampled from the install's `.cfg` files (B9, KIS) are lower case; `cck-*` tags come from KIS's
`MM-CommunityCategoryKit.cfg` patch and reach the loader's node.

Not special-cased to CCK: the field is the game's, and any mod that tests a part's tags reads the same string.

## 3. Tests

- `modhost/Tests/EditorShipTests.cs`, `The_part_loader_fills_the_search_tags_a_mod_filter_reads` (`[ModCorpusFact]`): reflection finds
  `AvailablePart.tags` as a `string`; the loader lists 1,485 parts of which 1,360 have search tags; every tag is lower case; `mk1pod_v2`
  holds its PART node's tags; some part carries a `cck-` tag.
- Run: `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` = the mod-test install, `--filter FullyQualifiedName~The_part_loader_fills_the_search_tags`:
  1 passed, 0 failed, 0 skipped.
- Quick tier and the full `Periapsis.sln` build: see the hand-back.

## 4. Harness confirmation

`-harness launch` with the standard list (`PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` = the same list, fresh
`-saves`/`-content-settings`/`-out` folders, `--max-fps 30 --audio-driver Dummy`, `--log-file` in the run folder):

- Process exit 0. `harness-launch.json`: `modExceptions.total` 0, `modLoggedExceptions.groups` empty.
- `godot.log` has no `CheckPart` and no `MissingFieldException` line.

Plan 1931's launch report names the `CCK.PartsFilter.CheckPart` group as the one mod-logged exception group of its runs, which is the failure this plan removes.

## Not done

- The tag text's case is inferred [P]; a shipped-game reading of `AvailablePart.tags` on a part whose cfg tag is mixed case would settle it.
- Other missing members in the standard list are not in this plan's scope.
