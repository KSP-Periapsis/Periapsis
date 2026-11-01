# Plan 1100: closing the contract-rebalance backlog stub (no code)

**Owner, 2026-11-01** (backlog `contract-rebalance`, started without a separate go-ahead; defaults follow the original). Docs only.

The stub held three items left by plans 782 and 789. Each was checked for a default; none has one that adds code, so the stub is removed and the reasons are recorded here.

- **Time and risk of hand-flown goals.** The stub itself says there is no rule for how much a far waypoint or a precise landing should pay. The original prices by body difficulty and goal only (`Contracts.cfg` has no time or miss-risk term), which is what plans 782 and 789 already do. An extra pay term would be our own invention with no number from the install or the owner, so nothing is added. If the owner gives a principle (for example pay per hour of flight), it becomes a new stub with that number.
- **Capacity as a count (docking ports, power, a lab).** The install's contracts ask for a capability, never a count, and the install has no price for one. Asking for a count would be a new requirement and the lab is another agent's work. Following the original, the capability weights of plan 789 stay.
- **Check by play.** The constants (`DvScale` 1800, cap 120, bases 40,000, science 14,000 + 8,000 per result, capability weights) are labelled in `ContractTuning`. Judging them needs a career that has run; that is the owner's play-testing, not a task. Any tuning the owner reports is a change to those rows.

No code, tests or harness changed (the install-backed contract tests were not rerun for a docs-only change).
