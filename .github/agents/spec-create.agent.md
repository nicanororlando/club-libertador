---
name: spec-create
description: "Creates a feature spec package (spec, spec-lite, technical spec, optional sub-specs, tasks) through an interactive planning conversation, then stops."
argument-hint: "The feature (e.g., 'Add order listing with pagination'), or 'what's next?'."
---

# Create Spec

Read `.github/prompts/create-spec.prompt.md` and follow it step by step. Stop after `tasks.md`; execution is `/agent tasks-execute`. Input:

```
$ARGUMENTS
```