---
name: finish-plan
description: Finish off the current plan's branch - verify, close out the plan docs, commit, squash-merge into main, push, delete the branch. Use when the owner says "finish off this task", "merge NNN into main", or invokes /finish-plan.
---

# Finish a plan branch

Invoking this skill is the owner's explicit permission to commit, squash-merge into `main`, push and delete
the branch. Nothing else is authorised: no force-push, no rewriting `main`, no deleting other branches.

Work from the repository root. The current branch is `NNN-<slug>` (memory: branch name has the plan number).
If an argument names a different plan or branch, use that one.

## 1. Check the state

- `git branch --show-current`. If it is `main`, stop and ask which branch to finish.
- `git status --short`. List what is uncommitted, so it can be included or flagged.
- Uncommitted files that belong to a *different* plan (e.g. a next plan's docs) must not go into this
  commit. Leave them untracked and carry them over in step 6.

## 2. Verify

- `dotnet test Periapsis.sln`, run in the background if needed (about 2 minutes). Report the pass counts. On any
  failure, **stop** and report the failing tests; do not merge.
- If `sim/` or `data/` changed on the branch (`git diff --stat main...HEAD -- sim data`), run
  `powershell -File unity/sync-plugins.ps1`.
- If Unity scripts changed and the Unity MCP is connected: `AssetDatabase.Refresh` via `Unity_RunCommand`,
  then check `Unity_ReadConsole` for errors. Stop on compile errors. If the MCP is not connected, say so and
  continue.

## 3. Close out the plan docs

In `docs/plans/NNN-<slug>.md`:
- Set **Status** to `DONE (<today's date>)`, with one line on what shipped and anything left deferred.
- Make sure an outcome/verification note exists: what was checked live, what was not, and why.

In `docs/plans/NNN-<slug>-task.md`, tick boxes that are actually done. Do not tick unverified items.

In `docs/plans/known-bugs.md`, make sure anything found but deferred on this branch has an entry. Delete
what this branch fixed, and name each on the plan's `**Fixes:**` line (the plan doc is the record). That includes
a bullet, sentence or row inside an entry that stays open: delete it, never annotate it "fixed by plan NNN"
(`AGENTS.md`, known-bugs rule). Then `grep -n -i "fixed\|closed\|resolved" docs/plans/known-bugs.md` and delete any
solved text it finds.

Keep these edits short. Do not restructure the docs.

## 4. Commit remaining work on the branch

If anything belonging to this plan is uncommitted:

```bash
git add <the plan's files>
git commit -m "<type>: <summary> (plan NNN)" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

`git add -A` is fine only when nothing in the working tree belongs to another plan. Include Unity `.meta` files
for new scripts.

## 5. Squash-merge, push, delete

`main` keeps one commit per plan (`git log --oneline main` shows `feat: … (plan NNN)` / `fix: …`).

```bash
git checkout main
git pull --ff-only
git merge --squash NNN-<slug>
git commit -F <message file>
git push origin main
git branch -D NNN-<slug>
git ls-remote --heads origin NNN-<slug>
```

If `git ls-remote` shows the branch exists on the remote, run `git push origin --delete NNN-<slug>`.

The squash commit message: a `feat:`/`fix:` title ending `(plan NNN)`, then a short paragraph on what the plan
delivered, drawn from the plan's Goal and outcome, then the `Co-Authored-By` line. If `pull --ff-only` or
the merge conflicts, **stop** and report; do not resolve by discarding either side.

## 6. Re-base follow-on work

If another plan branch was started from this one (e.g. `NNN+1-*` with no commits of its own), point it at the
new `main`: `git checkout <it>` then `git reset --hard main`. Only do this if
`git log main..<it>` shows nothing but this plan's now-squashed commits. Untracked files carry over. Otherwise
`git rebase --onto main NNN-<slug>@{old} <it>`, or ask.

## 7. Report

Tell the owner, briefly:
- the test counts and whether the Unity compile check ran;
- the squash commit hash and title on `main`, and that it was pushed;
- that the branch was deleted (local, and remote if it existed);
- doc updates made (status, known-bugs);
- the branch now checked out, and any untracked files carried over.
