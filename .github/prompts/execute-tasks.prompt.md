---
agent: 'agent'
description: 'Execute the tasks of an existing spec with TDD, run the validation gate, and commit and push each completed parent task'
---

# Execute Tasks

Input: the spec folder (default: the newest in `.agent-os/specs/`) and optionally the parent task numbers (default: all unchecked). Run every parent task without pausing, unless a blocking issue occurs.

## 1. Prepare

- Read `tasks.md` and `sub-specs/technical-spec.md`. Read `sub-specs/api-spec.md` or `database-schema.md` only for tasks that change endpoints or stored data. From `spec.md` read only **Expected Deliverable** (for the final verification)
- Read each touched component's `<component>.overview.instructions.md` once. Its other scoped files load automatically when you edit under its path; open one only when you need a specific rule
- Open a product doc only when a task names it, and only the named section (search, then a ranged read)
- If a dev server you need to restart is running, ask before stopping it
- Set up the branch per `workflow.instructions.md`

### Token discipline

- Never re-read a file that's already in context. Locate with search, then read line ranges; never open lockfiles, generated files (`mockServiceWorker.js`, build output, reports), or large reference files beyond the line ranges a task cites
- Run tests and gates with quiet reporters (failures only, for example `vitest run --reporter=dot`, `playwright test --reporter=line`, `./gradlew -q`, `dotnet test --verbosity quiet`) and read only the tail of long output; on a failure, rerun just the failing test with detail
- Run e2e suites once per parent task (at its verify step), not after every subtask
- Keep progress notes, commit messages, and the summary short
- For specs with heavy parent tasks, the developer may run one parent task per session (`tasks-execute {spec} {n}`); treat the checked boxes in `tasks.md` as the state

## 2. Each parent task

**Instruction tasks** ("Prepare architecture docs and instructions", "Update instructions with measured facts") run `.github/prompts/sync-instructions.prompt.md` with the spec's approved Instruction Impact. They are validated with its checks (placeholders, markers, globs, links) instead of tests, then committed as in step 4.

**Code tasks:**

1. **Tests first:** write the tests the component requires for this change, run them, and confirm they fail for the right reason
2. **Implement** subtask by subtask in the owning component and module. Reuse before you write. Apply the component's Spec & Task Requirements. Check off each subtask (`[x]`) when it's done
3. **Verify:** run the task's tests, then the gate of every touched component. Fix what you broke. After 3 different failed approaches, add `⚠️ Blocking issue: [description]` under the subtask and continue with the next independent parent task
4. **Commit and push:** check off the parent task, commit `<type>[(<component>)]: <summary>`, and push. If the push fails, add `⚠️ Push failed: [reason]` under the task and continue

## 3. Finish

- Run the full gate of every touched component; never commit failing tests. When feasible, run the new automation specs against the local stack (`TARGET_ENV=local`, with the web app in real-API mode)
- Commit any leftovers (`chore: complete [spec] tasks`), push, and confirm with `git status -sb`
- Check off a roadmap item only if this spec certainly completes it
- **Drift check** (`workflow.instructions.md`, "Instructions are code"): list the proposed instruction changes; apply them only after approval

## 4. Summary

```markdown
## ✅ Done
1. **[Feature]** - [one sentence]
## ⚠️ Issues          (if any)
## 👀 Verify          (browser steps, requests, or commands; environments to check after merge: n2a → n1 → prod; no n1 in lean mode)
## 📦 Branch          [name] · [N] commits · [pushed | ⚠️ not pushed: reason]
## 🧭 Instruction drift (if any; awaiting approval)
```
