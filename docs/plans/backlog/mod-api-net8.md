# Backlog: move the mod API to net8.0

**Owner, 2026-10-28:** queued, not started.

`api/Periapsis.Api.csproj` (the plugin surface) still targets netstandard2.1. That target existed so the Unity head could load
it; plan 723 removed the Unity head and kept the API's target only out of caution. The only loader now is the mod host
(`modhost/`, net8.0), so plugins already run on .NET 8.

**Do:** retarget `api/` to net8.0, and the test plugins under `tests/Periapsis.Mods.*` that target netstandard2.1; drop any
polyfills or workarounds the API carries for netstandard2.1; update the modding docs that say plugins build against
netstandard2.1. No third-party mods exist yet, so nothing breaks outside the repo.

**Done when:** the solution builds net8.0 only (no netstandard2.1 left in any project), the mod tests pass, and the docs name
net8.0 as the plugin target.
