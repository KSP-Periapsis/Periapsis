# Communication overlay: show only the active link

**Owner, 2026-10-31.** The flight map's communication links overlay (tool rail, Overlays) draws every link. Add an
option to show only the active link: a single line from the vessel along the path it actually uses home, choosing the
shortest one when several are possible (owner: "the one with smallest distance"; through relays it is the one path
the signal takes, each hop drawn). The choice lives in the same Overlays row (cycle: all links / active link / off, or
a sub-option), per the tool-rail rule in `AGENTS.md`. **Active link is the default** (owner); "all links" is the extra choice. Built at the overlay's normal refresh rate, nothing per frame.
Harness check by numbers: with two ground stations or relays in reach, active mode draws exactly one path, the shortest.
