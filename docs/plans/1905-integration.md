# 1905: integration of tonight's mod-host branches

**Status:** on branch `1905-integration` (from `1904-kopernicus-fadestart`, `b31c13c4`). Merges only, plus two conflict resolutions and this doc. Not pushed. Builds: `Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`, 0 warnings, 0 errors.

## 1. Merged branches (in order, `--no-ff`)

| # | branch | brings in (per its own contents) | result |
|---|---|---|---|
| 1 | `1900-mechjeb-burn-cutoff` | 1877, 1880, 1888, 1890, 1894, 1897 (1877 is contained here) | merged; conflict (see 2a) |
| 2 | `1898-barnkit-facilities` | 1889, 1892 | merged clean |
| 3 | `1883-systemheat-loops` | 1881 | merged clean |
| 4 | `1885-systemheat-radiator` | none new beyond 1881 | merged clean |
| 5 | `1882-mechjeb-button` | 1882 (not contained in any earlier target) | merged clean |
| 6 | `1886-mechjeb-full-ascent` | 1886 (not contained in any earlier target) | merged clean |
| 7 | `origin/main` (`6bd60400`, plan 1896) | 1896 | conflict (see 2b) |

**Skipped, already contained in `1904-kopernicus-fadestart`** (checked with `git merge-base --is-ancestor`): 1884, 1887, 1891, 1893, 1895, 1899, 1903. 1889 and 1892 came with 1898; 1880, 1888, 1890, 1894, 1897 and 1877 came with 1900; 1881 came with 1883 and 1885; 1896 came with `origin/main`.

**Not merged, as instructed:** `1901-kis-item-icons`, `1902-mechjeb-ignition-lead` (in progress).

## 2. Conflicts and how they were resolved

a. `docs/plans/known-bugs.md` (merge of 1900). The HEAD side added the open entry "Kopernicus: the sun's body load stops in its material loader (plan 1884)"; the 1900 side had removed a block at the same place. Kept HEAD's open entry, dropped the markers. No solved text was left in.

b. `sim/Physics/PoweredPhysics.cs` (merge of `origin/main`). Both sides carry the same gimbal fix: 1890 (on the 1900 line) and 1896 (on `main`), each subtracting `gimbalTorque` from the thrust-line moment before adding `r x F`. Resolved to one comment line ("Plan 1896 (ported from 1890)"). The resulting file is byte-identical to `origin/main`'s version (`git diff origin/main -- sim/Physics/PoweredPhysics.cs` is empty), so the gimbal subtraction appears once.

## 3. Build and tests

- `dotnet build Periapsis.sln --no-incremental`: 0 Warning(s), 0 Error(s).
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 Warning(s), 0 Error(s).
- Quick tier (`dotnet test Periapsis.sln --no-build --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` = `<install>`):
  - `Periapsis.ModHost.Native.Tests`: Passed 325, Failed 0, Skipped 1 (326)
  - `Periapsis.Data.Tests`: Passed 1335, Failed 0 (1335)
  - `Periapsis.Sim.Tests`: Passed 6196, Failed 0, Skipped 1 (6197)

## 4. Measurements

### Run 1: full mod list, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` = `-mods` (the 1905 brief's list), `-mod-log info`, `--max-fps 30`, `--audio-driver Dummy`, install `<modtest-install>` (read only)

- Kopernicus bodies: `Kopernicus body loaded` lines in `godot.log`: **32**; `Failed to load Body` lines: **0**. Matches plan 1904's 32/32 (17 stock, 15 OPM).
- Mod exceptions (`modExceptions` in `harness-launch.json`): `total` **8**, `digestLogged` 8, `suppressed` 0, `digestSum` 8, **7 distinct digest groups (sites)**:
  - 2 x `KSPTextureLoader.TextureHandleImpl.Destroy` (MissingMethodException)
  - 1 x `Kopernicus.Logger..cctor` / `get_LogDirectory` (IOException in `RemoveDirectoryRecursive`, from `Kopernicus.Injector.Awake`)
  - 1 x `Kopernicus.UI.MissingTexturesPopup.MissingTexturesWindow.Build` (TypeLoadException)
  - 1 x `TweakScale.PrefabDryCostWriter.WriteDryCost` (NullReferenceException)
  - 1 x `TweakScaleCompanion.Frameworks.Waterfall.SanityCheck` (NullReferenceException)
  - 1 x `TweakScaleCompanion.FS.SanityCheck` (NullReferenceException)
  - 1 x `TweakScaleCompanion.KIAS.SanityCheck` (NullReferenceException)
- Compared with the branches' plan docs: plan 1878 reported a digest of 875 exceptions (7 groups; the MechJeb window `DrawGUI` sites). This run has no MechJeb exception group; the `total` field (8) and the digest sum (8) agree here. Plan 1904 gives no exception total.
- Harness altitude at launch with mods: 4029.302 m, vertical 279.4731 m/s (`harness launch: UT 11703,3068 s`).
- Working set 8961 MiB. Two `Texture` RIDs leaked at shutdown (engine warning, not a mod exception).

### Run 2: stock, no mods, install `<install>` (read only)

- Kerbal X `harness launch`: altitude **3887.0114 m**, vertical 264.7625 m/s, UT 11703,3068 s. Matches the brief's 3887.0114 m. (Plans 1538/1541/1556 record 3887.1957 m at 30 Hz; the 0.18 m difference is not explained in this run and was not investigated.)

## 5. Open

- The `total` field and digest reconcile in this run (8 and 8). Plan 1878 noted they did not; not checked further.
- Run 1 altitude with mods (4029.302 m) is not compared to any recorded mod-run figure, because no branch recorded one.
- Not pushed. Not merged into `main`.
