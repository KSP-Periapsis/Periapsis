# Parts whose model lives in an absent mod are listed (main's catalogue)

**Found by:** plan 1638 (experimental branch), the 16-mod editor run. **Code:** main's part catalogue (`data/Parts`), not the native layer.

DMagic ships 13 parts in `DMagicOrbitalScience/UniversalStorage/` whose MODEL urls point into a `UniversalStorage/` folder of another mod, with no
`:NEEDS` gate on the PART node. Without that mod our catalogue lists them, the editor draws the placeholder box, and their science modules throw in
`OnStart` (no animation on the missing model): 7 of the editor run's 7 remaining mod exceptions, 30 of 38 in the layer test before they were left out.

Diagnosis so far: the original's part loader does not list a part whose model cannot be found [H: not checked against the shipped game]. Candidate
fix: the catalogue leaves out a part when every MODEL url (or the `mesh`) resolves to no file, and reports it as a load problem. Until then the
harness `editor-part-mods` counts such parts as `MissingDependency` instead of failing.
