# 1560: no notice for newly offered contracts

**Fixes:** known-bugs "No notification for newly offered contracts".

## Problem

Owner 2026-11-07: "please remove notifications of new missions". Every contracts tick that made offers posted a
Contract message (one line, or "N new contracts are on offer") that the head shows as a toast.

## Change

`DemoFreePlaySession.Contracts.cs`: an `Offered` notice posts nothing; the batch counter and `FlushOfferedNotice`
are removed. Accepted, completed, failed, expired, cancelled and parameter notices are unchanged. Mission Control
still lists the offers. `CareerToasts.Qualifies` needed no change (it never listed offers).

## Test

`MissionControl422Tests.New_offers_post_no_message_but_are_listed` (offers exist, no offer message after a tick or a
refresh); the existing accept/complete/fail test still checks the other notices.

## Outcome

Filled in at merge.
