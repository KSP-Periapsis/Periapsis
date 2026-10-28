# 718-self-updater.md - The game checks GitHub Releases at start and offers to update itself

## Goal

When the player starts Periapsis, the game looks (in the background, once) for a newer build on the project's GitHub Releases. If there is one, it asks the player: install now, later, or skip this version. On "install" it downloads the build for this OS, checks it, replaces the installed files and restarts into the new version; the previous build is kept so a bad update can be undone. It works on Windows, macOS and Linux (ADR-015), has an opt-out and a Stable / Dev channel choice in settings, and never runs in a harness run. Offline or failing, it is silent: the game starts as before.

## Owner decisions (2026-10-28)

- Source: releases of the project's GitHub repository.
- On game start it checks and **asks** (never silent install).
- Cadence: **one release a week** for now (nightly is too often; revisit when the repo is public).
- Two channels, **stable** and **dev**, selectable in settings.
- Windows, macOS and Linux.

## What exists (investigation)

- **Version.** `eng/BuildVersion.targets` (plan 641) makes `YYYY.MM.DD.N` (commit date, commits that day) plus short hash and `-dirty`; `sim/Diagnostics/BuildVersion.cs` formats it, `BuildInfo.Display` reads it. Without git it is `dev`. The calendar part is already totally ordered by (date, N), so version comparison needs no new scheme. Caveat: N counts commits on that date in the checked-out history, so builds from different branches on one day can tie or invert; releases are built from `main` only, which keeps N monotonic per day.
- **Packaging.** `.github/workflows/distributable-build.yml` (plans 651/652, manual `workflow_dispatch`) builds the double-precision engine and templates per OS (cached), runs `godot/build-export.{ps1,sh}` (plan 650: install-content and personal-path checks), archives (Windows: folder zipped, Linux: `.tar.gz`, macOS: `ditto` zip of `Periapsis.app`) and, with `release` ticked, makes a **draft pre-release** `v<version>` with `periapsis-<version>-{windows.zip,linux.tar.gz,macos.zip}` attached and generated notes. macOS is unsigned and not notarised. There is no checksum file, no schedule, no stable/dev distinction.
- **Release tag/version.** The workflow's version is `2026.10.25.3-a1b2c3d` (hash joined with a dash), tag `v` + that. Comparison must use the first four numeric parts only.
- **Settings.** `godot/Scripts/Settings/SettingsService.cs` over `Periapsis.Data.Settings.GameSettingsFile`/`GameSettingsStore` (shared file, `With...` copies keep unknown keys). Harness runs never touch the player's file.
- **ExternalOpen** (`godot/Scripts/Ui/BugReporter.cs`) opens an address or folder and under `Stub` only records it (scripted run). The updater needs the same stub discipline for network and for the swap.
- **Boot flow.** `godot/Scripts/Boot/BootFlow.cs` shows the start menu; the check starts there.
- Repository: `github.com/onack/Periapsis` (private today). A private repo cannot be queried anonymously, so while it is private the updater uses a read-only token (section 8); once public it queries anonymously (open question 1, answered). Nothing from the install is involved: updates ship Periapsis's own files only.

## Solution

### 1. Release pipeline (what must be produced)

- A scheduled workflow (`release-weekly.yml`, cron weekly, plus `workflow_dispatch`) that reuses the existing build jobs (refactor `distributable-build.yml` into a `workflow_call` workflow rather than copying it), builds from `main` and publishes a **non-draft** release.
- **Stable** = a release without the prerelease flag; **dev** = a prerelease. Proposal: the weekly build is published as a prerelease (dev); a stable release is a dev build the owner promotes (unticks "pre-release", or a `workflow_dispatch` input `stable: true`). Dev players see every release, stable players only promoted ones (open questions 2, 3).
- Tag `v<YYYY.MM.DD.N>` (hash dropped from the tag; it stays in the title/body and in the build's `BuildInfo`).
- Assets per release, fixed names: `periapsis-<version>-windows.zip`, `-linux.tar.gz`, `-macos.zip` and `SHA256SUMS` (one line per archive, made in the release job).
- Every archive carries `update-manifest.json` (version, platform) at its root so the updater can verify what it unpacked is the version it asked for.

### 2. Version comparison and channel query (pure, in `sim/`, no Godot)

- `UpdateVersion`: parse `YYYY.MM.DD.N[-hash]` from a tag or `BuildInfo`; compare as four integers; a `dev` or unparsable local version = unknown (no offer); a `-dirty` local build is never offered anything.
- Query: `GET https://api.github.com/repos/<owner>/<repo>/releases?per_page=10`, unauthenticated, one request per start (limit 60/hour/IP is ample). Skip `draft`; stable keeps `prerelease == false`, dev keeps all; take the highest version, not the first listed. Pick the asset for the running platform by the fixed name pattern; no matching asset = no offer. Send `If-None-Match` with the last ETag (a 304 does not count against the rate limit) and a `User-Agent`.
- The repository (`owner/repo`) is one constant, shared with `BugReporter`'s repository setting.
- Pure functions `Parse`, `Compare`, `SelectRelease(json, channel, platform, current)` returning an offer (version, notes capped, asset url, sha256, size) or null; unit-tested with canned JSON (drafts, prereleases, missing asset, malformed JSON).

### 3. When it runs and what the player sees

- After the start menu appears, once per launch, on a worker thread (never on the main thread, plan 401). Throttled by a stored `lastCheck` (not more than once per 12 hours).
- If an offer exists and its version is not the stored `declinedVersion`: a modal on the start menu (UiKit/UiTheme): current -> new version, first lines of the notes (GitHub's generated notes), and just **Yes** / **No**. **No** records the version as declined and the dialog says the player can update any time from Settings. It is asked again only when a newer version than the declined one appears. No "Later", no repeat reminders, no persistent label on the start menu (the Settings button below is the only standing reminder).
- Never in a harness run (`ExternalOpen.Stub`), never while a game is loaded.
- Settings gets an "Updates" group: **Check for updates at start** (on by default, the opt-out), **Channel** Stable / Dev (default Stable), **Check now**, installed version, an **Update** button shown when a newer version is available (also after declining), **Restore previous version**. Keys `updates.enabled`, `updates.channel`, `updates.declinedVersion`, `updates.lastCheckUtc`, `updates.etag` in `GameSettingsFile` via the `With...` pattern (the frozen Unity head ignores them).
- Switching Dev to Stable never downgrades by itself; it only offers a newer stable.

### 4. Download and verification

- Download the platform archive and `SHA256SUMS` over HTTPS to `<userdata>/Updates/<version>/`, with progress and Cancel. Size must match the API's `size`; the archive's SHA-256 must equal its `SHA256SUMS` line, else delete and abort with a message.
- This guards against corrupt or partial downloads, not a compromised repository (both files come from the same release). Signature checking is out of scope (open question 5).
- Unpack to `staged/`, read `update-manifest.json`, confirm version and platform and that the main executable exists. Nothing in the install folder is touched until all of that passes.

### 5. Replacing the running app, per OS

The game's files cannot be overwritten while it runs (Windows locks them; elsewhere a half-written tree is unsafe), so a **separate process** does the swap after the game exits, and it must not run from the folder being replaced.

- **Common.** The game copies the helper to `<userdata>/Updates/helper/` and starts it with: parent PID, install folder, staged folder, backup folder, executable to relaunch; then quits. The helper waits for the PID to exit (timeout 30 s), moves the install contents to `<userdata>/Updates/backup/<oldversion>/` (rename, copy+delete fallback), moves the staged files in, writes `last-update.json` (from, to, time, result), relaunches. On any failure it restores the backup and relaunches the old build. At the next start the game reads `last-update.json` and tells the player ("Updated to X" or "Update failed, restored X: reason").
- **Windows.** The build is a folder (exe, pck, dlls). If the folder is not writable (Program Files), do not elevate in v1: open the Releases page instead. Retry for a few seconds on antivirus locks.
- **Linux.** A folder with `Periapsis.x86_64` and data; keep the executable bit when unpacking the tar. Not writable: open the Releases page.
- **macOS.** The unit is `Periapsis.app`; replace the bundle with `ditto` (keeps attributes) and clear any quarantine attribute (`xattr -dr com.apple.quarantine`) on the new bundle. A file downloaded by our own process is not quarantined by the OS, so the in-app update is smoother than a browser download of the unsigned app. App Translocation (path contains `/AppTranslocation/`, bundle read-only): ask the player to move the app to Applications first.
- **To settle in a spike (block 5):** how the Godot export lays out files per OS (pck embedded or beside, where `Periapsis.Godot.dll` goes) and the helper's form. **Decided (our choice, owner delegated): the game's own executable run in an `--apply-update` mode from a copy in the user-data folder** (no second app to build and ship). The spike only confirms the file layout; a separate updater app is the fallback only if the layout makes the copy impractical.

### 6. Rollback

- Exactly one previous build is kept in `<userdata>/Updates/backup/<version>/` (replaced by the next update). Settings "Restore previous version (X)" runs the same swap in the opposite direction. Automatic rollback: the helper restores on swap or relaunch failure; the new build writes a `started-ok` marker once at the start menu, and if it is missing 60 s after relaunch the helper restores the old build.
- Saves and settings live in per-user data outside the install folder, so neither an update nor a rollback touches them. A newer build may write saves an older one cannot read: rollback warns (open question 6).

### 7. Failure, offline and opt-out

- A failed check (no network, HTTP error, rate limit, bad JSON, 8 s timeout) logs one line and shows nothing at start; only **Check now** reports the reason. Rate limit or 403: back off to the next window.
- Failure while downloading, verifying or staging: a message with the reason, install untouched, a button to open the Releases page (`ExternalOpen`).
- Opt-out: `updates.enabled = false` makes no request at all. `PERIAPSIS_NO_UPDATE_CHECK=1` does the same (CI, kiosk). A `dev` build never checks.
- Privacy: only what an HTTPS request to api.github.com carries (IP, `User-Agent: Periapsis/<version>`); no identifiers, no telemetry. The settings text says so.

### 8. Private-repo access token (owner decision, 2026-10-28)

- While the repo is private, a **fine-grained personal access token, read-only (Contents: read), limited to this one repository**, is embedded at build time from a CI secret (e.g. `UPDATE_READ_TOKEN`) through the generated build-info file. It is never committed. A build without it (local builds, forks) has no token.
- The token is sent as `Authorization: Bearer <token>` on the releases API request and on asset downloads (private assets are fetched through the API asset URL with `Accept: application/octet-stream`; the redirect to the storage host must not forward the header). It is never logged, never written to settings, and scrubbed from bug reports (`BugReport.ScrubPaths` neighbourhood).
- **No token = anonymous request.** The code works both ways: when the repo goes public the secret is removed and the same build queries anonymously. But a build that is **private-era and has no token** while the repo is still private would only get 404s; treat a 404/401/403 as "no offer" silently (Check now says "updates unavailable").
- Accepted risks (owner): a fine-grained token expires (at most one year unless the organisation allows no expiry), so the secret needs renewing and old builds stop checking after expiry (rotate before it lapses, note the date in the release docs); anyone who extracts it from a build can read the repository's source; secrecy is not a concern.
- Fine-grained token on a user-owned repo and Contents: read also reads source, not only releases; there is no releases-only scope. Create it with the minimum: one repository, Contents read, shortest expiry that fits the weekly cadence plan.

## Out of scope

Delta updates, silent background installs, code signing and notarisation (own plan), a changelog browser, the Unity head (frozen, ADR-017), Windows auto-elevation, installers (.msi, .dmg, .deb).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `.github/workflows/release-weekly.yml` | New | Weekly scheduled release (prerelease = dev), promote-to-stable input |
| `.github/workflows/distributable-build.yml` | Modify | Reusable (`workflow_call`); `SHA256SUMS` in the release job |
| `godot/build-export.ps1`, `godot/build-export.sh` | Modify | Write `update-manifest.json` into the build |
| `sim/Updates/UpdateVersion.cs`, `UpdateChannel.cs`, `ReleaseSelector.cs`, `UpdateOffer.cs` | New | Pure parsing, comparison, channel and asset selection |
| `data/Settings/GameSettingsFile.cs` and its store | Modify | `updates.*` keys through `With...` |
| `godot/Scripts/Updates/UpdateService.cs` | New | Background check, ETag, throttle, download, verify, stage |
| `godot/Scripts/Updates/UpdateApplier.cs` | New | Swap process mode, per-OS swap, backup, restore, `last-update.json` |
| `godot/Scripts/Updates/UpdateDialog.cs` | New | Offer, progress and result dialogs (UiKit) |
| `godot/Scripts/Boot/BootFlow.cs`, start menu | Modify | Start the check; Yes/No dialog; show last-update result (no persistent label) |
| Godot settings screen | Modify | Updates group |
| `godot/Scripts/Hub/UpdateCheck.cs` and `BootFlow` registration | New | Harness scenario `update` against a local fake release server |
| `tests/Periapsis.Sim.Tests/Updates/*` | New | Version and selection tests |
| `docs/07-architecture-decisions.md`, `docs/00-project-plan.md` | Modify | ADR for the updater; check the box |

## Implementation Order

1. Pure logic in `sim/` with tests.
2. Settings keys and the Settings screen group.
3. `UpdateService` check and start-menu offer dialog, with the harness `update` scenario on a local fake server (apply stubbed).
4. Download, checksum, stage, manifest verification.
5. Helper-form spike, then `UpdateApplier` for Windows, Linux, macOS; rollback and `last-update.json`.
6. Release workflows: reusable build, `SHA256SUMS`, manifest, weekly schedule, stable promotion.
7. Docs and ADR; end-to-end test over two real consecutive releases per OS (macOS and Linux run by the owner).

## Acceptance

- Unit tests for version comparison and selection pass; `dotnet test Periapsis.sln` prints two `Passed!` lines.
- `-harness update` (fake server on localhost, temp folders, `ExternalOpen.Stub`, never the player's settings): an offer appears for a newer release on the chosen channel and not for equal, older, draft or other-platform ones; a checksum mismatch leaves the install tree byte-identical; apply swaps a fake install tree and restore brings it back; opt-out makes no request.
- A real weekly release run yields three archives, `SHA256SUMS` and the manifest; the previous release updates to it on each OS, keeping saves and settings.

## Open questions for the owner

1. **Public repo. ANSWERED (owner, 2026-10-28):** the repo stays private for now, only to test with a few people before going public; secrecy is not a concern. Use an embedded read-only token (section 8) and drop it when the repo goes public.
2. **Release flow. ANSWERED (2026-10-28):** the weekly workflow publishes a dev prerelease automatically; the owner promotes one to stable.
3. **Meaning of the channels. ANSWERED:** dev = every weekly build, stable = one the owner promoted.
4. **Windows install. ANSWERED:** just a zip for now (generally: no installer); unwritable folder falls back to the Releases page.
5. **Signing. ANSWERED:** a plain SHA-256 checksum is enough for now; no signing.
6. **Rollback and saves. ANSWERED:** no refusal and no minimum-version gate now; saves are fairly stable and will aim for backward compatibility. A warning about possibly breaking saves may come later (backlog note, not in this plan).
7. **Helper form. ANSWERED (our choice):** the game's own executable in `--apply-update` mode.
8. **Nag policy. ANSWERED:** no nagging. The dialog is Yes/No; No declines this version and it is asked again only for a newer one; Settings has an Update button when an update is available.
9. **Release notes. ANSWERED:** GitHub's generated notes.

No open questions remain. The owner approved the plan for implementation on 2026-10-28.

## Outcome (2026-10-28)

Implemented as planned, with these differences and findings:

- **Spike (integrated helper, Windows).** The export is `Periapsis.exe` + `Periapsis.pck` + a `data_Periapsis.Godot_windows_x86_64` folder, 158 MB, flat in one folder, so the install unit is that folder and the helper is a copy of the whole folder made in the player's data folder (a copy of the executable alone cannot run). On the real export the copy, started `--headless -- --apply-update`, swapped the builds, relaunched the game, saw its start marker and exited in 9 s; with a "new build" that exits at once it rolled back to the old build and recorded `restored`. Linux (a folder, same code, `File.Copy` keeps the mode bits) and macOS (a `.app`, copied and extracted with `ditto`) have no machine here and are unrun: the first update on each is a check.
- **ETag dropped.** A 304 carries no body and the offer would be lost; with one request per 12 hours (5000 an hour with the token, 60 without) there is no need.
- **The start marker** (`started-ok.json`) is written on the first frame of every start (`UpdateService._Ready`), not at the start menu: a player who quits at the install-folder picker is not a failed start. A build that exits without it within the watch time (90 s) is rolled back; one that is still running after it is accepted.
- **The manifest** is written by the workflow (`update-manifest.json` at the archive root; for macOS beside `Periapsis.app` in the zip), not by `godot/build-export.*`.
- **Release names.** The tag and the assets use the calendar version without the hash; the workflow keeps the hash in the build's own version string.
- **Settings keys** (`updates.enabled`, `.channel`, `.declinedVersion`, `.lastCheckUtc`) live in the Godot head's section of the settings file (`UpdateSettings`), not a new top-level category.
- **Token** as section 8; `UpdateClient` sends it only to the API host and follows the archive's redirect without it. The CI secret `UPDATE_READ_TOKEN` is passed to both export steps.
- **Not done / not run:** the workflows were not triggered (YAML only reviewed, not run); Linux and macOS swaps; a real release; a Windows install under Program Files (reported, release page opened).
