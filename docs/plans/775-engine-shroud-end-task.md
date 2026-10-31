# Task 775: engine shroud end

1. `PartVisibility.EndShroudAtBottomNode`: scale a shroud hanging more than 0.05 m below `node_stack_bottom` to end on it.
2. `EditorCheck.Shroud.cs` sweep (`-harness editor-variants -shroud775 sweep`), failing on the three conditions in the plan.
3. Remove the known-bugs entry. Build godot with 0 warnings; quick tier tests.
