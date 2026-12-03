---
name: spec-and-execute
description: "Creates a complete feature spec through an interactive planning conversation, then immediately executes all tasks with TDD, committing and pushing each parent task."
argument-hint: "Describe the feature (e.g., 'Add order listing with pagination'), or 'what's next?' for the next roadmap item."
---

# Spec and Execute

Take a feature from idea to tested, pushed code in one session.

1. Run `.github/prompts/create-spec.prompt.md` with this input, including its review checkpoint:

   ```
   $ARGUMENTS
   ```

2. Once the spec is approved and `tasks.md` exists, run `.github/prompts/execute-tasks.prompt.md` on that spec for all parent tasks, without pausing between tasks.

Stop only for: the spec review, architecture or security decisions that need approval, a branch question, or a blocking issue.
