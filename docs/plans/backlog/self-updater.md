# Backlog: self-updater

**Goal.** The game checks for a newer build and updates itself (owner idea, 2026-10-28).

**Known so far.** The build already carries its version (`BuildInfo.Display`, plan 641), and a scripted run never opens a browser or folder (`ExternalOpen.Stub`). Nothing is published yet, so there is no release channel to check.

**Open (owner):**
- Where releases come from (GitHub Releases of the public repo is the obvious choice once it is public), and whether builds are signed.
- Check only and tell the player, or download and replace (the running executable cannot overwrite itself on Windows: a small launcher or a restart step does the swap).
- When to check (at start, from the main menu, never in a harness run), and an opt-out in settings.
- Channels (stable vs nightly) and rollback to the previous build.
- All three platforms (ADR-015): Windows, macOS, Linux each need a working swap path.
- Nothing from the install is involved; updates ship only Periapsis's own files.
