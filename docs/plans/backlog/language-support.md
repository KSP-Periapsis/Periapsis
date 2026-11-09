# Backlog: language support (what is left)

The mechanism is built (plans 1461, 1466, 1467, 1468, 1539, 1546, 1557, 1595): the game language is the install's dictionary block, mods follow it with a per-key
fallback to their `en-us`, our own text is `data/Strings/<code>.cfg` in `en-us`, `zh-cn`, `es-es`, `ru`, `de-de`, `fr-fr`, `pt-br`, and the UI font covers CJK and Cyrillic.
`-language <code>` forces a language for a harness run; every harness report lists raw keys and missing glyphs on screen. `data/Strings` holds 1498 keys.

**Still English (in rough order of how often a player meets it):**
- Texts built in `DemoFreePlaySession` from several parts (flight messages, launch and control refusals: `LaunchRefusal`, `ControlRules.Refusal`, `LimitViolations.Text`), `ManoeuvreEditing` text, the stage labels.
- Rule texts of `sim/Science` (`ScienceModuleRules.BodyRefusal`, `ScienceUsage`, `ScienceLab`, `ScienceTransmit`), `CrewTraits` level refusals, `EvaFacilityRefusal`.
- `MissionControlWindow` detail lines and `MissionControlModel` texts, contract situation words, the rest of `PartWindow`, `UiKit` leftovers, the KAL and alarm-clock models' composites.
- The stage list rows (`Stage 7`), the `VERTICAL VELOCITY` caption, and the ru tool rail labels "Карта сканирования" / "Данные сканирования", which are wider than the rail.
- `DebugWindow` and harness-only output stay English on purpose.
A census of `"[A-Z][a-z]+ [a-z]` literals in `sim/Presentation` and `godot/Scripts/Ui` sizes it.

**Rules learned:** a text that starts or ends with a space is a trap (the table value is trimmed): write it without and let the caller add it. A count-plural text is folded into a count-neutral wording (Russian has three forms). A key reused by English text must be checked for sense in each language. A `const` text that tests compare becomes a property. Never move strings a loader must byte-match, install-provided `#autoLOC` text, or harness-only output.

**Not verified by a native speaker:** every translation is machine-written.
