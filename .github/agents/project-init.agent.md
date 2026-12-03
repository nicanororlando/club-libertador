---
name: project-init
description: "Initializes a project with Agent OS: product discovery, an approved architecture (static site, monolith, modular monolith, microservices + BFF, event-driven, serverless, or hybrid), stack profiles per component, environments (local/n2a/n1/prod, or lean without n1), the security CI plan, .agent-os product docs, and project-specific instructions. Documentation only."
argument-hint: "The product idea (e.g., 'B2B portal where customers track orders'), or 'join <path-to-architecture.md>'."
---

# Project Init

Read `.github/prompts/init-project.prompt.md` and follow it step by step, stopping at every ⏸ checkpoint. Never decide the architecture, stacks, or deletions without approval. Input:

```
$ARGUMENTS
```