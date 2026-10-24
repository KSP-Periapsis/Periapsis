# 599 - No notice when a contract offer is withdrawn

Owner choice, 2026-10-24: "We do not need notifications that a contract offer has been withdrawn, not in flight and not ever really."

## Change

An unaccepted offer that passes its expiry is still set to `Withdrawn` (weights adjust as before), but `ContractEngine.Tick` no longer raises a `Withdrawn` notice, and the session's notice switch posts nothing for that kind. Offers just disappear from Mission Control. Notices for accepted contracts (completed, failed, deadline, cancelled) are unchanged.

## Outcome

`Contracts421Tests.An_offer_that_is_not_accepted_in_time_is_withdrawn_...` now asserts no `Withdrawn` notice.
