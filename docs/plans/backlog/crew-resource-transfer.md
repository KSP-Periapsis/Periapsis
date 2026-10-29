# Backlog: crew transfer and resource transfer

**Owner, 2026-10-29:** queued, one plan for both. Neither exists today (checked 2026-10-29: the flight Crew window offers
only EVA and the crew report; the Resources window only shows amounts). Follow the original:

- **Crew transfer:** from a crewed part's window, "Transfer crew", then pick a destination part with a free seat, on this
  vessel or a docked one; a blocked hatch refuses it.
- **Resource transfer:** select two or more tanks (the original uses alt + right-click), then In / Out on one moves that
  resource between them at a flow rate. Within one vessel it is always allowed; between vessels or across a decoupler
  it needs the research building's upgrade in a career game (`FacilityLimits.ResourceTransfer`, already defined, read
  nowhere).
- **Setting:** the original's difficulty option "resource transfer obeys crossfeed rules": when on, a transfer only flows
  where the fuel itself could (no transfer through a decoupler without crossfeed; a resource's flow mode is respected).
  Add it to the game settings with the original's default.

**Done when:** both work in flight on one vessel and across a dock, the facility gate and the setting are honoured, with
tests and a harness check.
