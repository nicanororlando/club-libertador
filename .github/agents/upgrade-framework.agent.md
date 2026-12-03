---
name: upgrade-framework
description: "Upgrades an initialized project to a newer Agent OS framework version: replaces unchanged framework files, merges customized ones, re-activates outdated stack profiles while keeping project facts, and preserves managed sections and product docs."
argument-hint: "Target version (e.g. '1.2.0') and/or framework source (git URL or path); blank = latest from the source in .github/agent-os.yml."
---

# Upgrade Framework

Read `.github/prompts/upgrade-framework.prompt.md` and follow it step by step. Never apply an unapproved change. Input:

```
$ARGUMENTS
```
