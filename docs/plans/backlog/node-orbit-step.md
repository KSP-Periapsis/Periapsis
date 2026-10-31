# Manoeuvre node: move to the next or previous orbit

**Owner, 2026-10-31.** Clicking a manoeuvre node should offer moving it one orbit later or earlier (its time plus or minus
the orbital period at the node), as the original's node gizmo does. Placement is the implementer's choice: on the node's
click gizmo or in the node window, whichever is cleaner (owner: "up to you, just make it clean"). Moving earlier must not
go before the current time; on an escape (no period) the buttons are disabled.
