---
name: sync-instructions
description: "Detects drift between the project and its instructions (components, stacks, commands, structure, CI, environments, architecture) and applies an approved update."
argument-hint: "What changed (e.g., 'add a .NET orders service at services/orders-svc'), or blank for a full scan."
---

# Sync Instructions

Read `.github/prompts/sync-instructions.prompt.md` and follow it step by step. Never apply an unapproved instruction change. Input:

```
$ARGUMENTS
```