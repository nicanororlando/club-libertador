# Changelog (Agent OS framework)

Human and `upgrade-framework` reference; not loaded into agent context. Versions follow SemVer: **major** = an initialized project needs manual changes (renamed files, changed managed sections, breaking workflow changes), **minor** = new capabilities, **patch** = fixes and wording. Tag each release `vX.Y.Z` in the framework repository.

## 1.0.0 — 2026-11-27

- Core: always-loaded `core` and `workflow` instructions; managed sections in `copilot-instructions.md` and `README.md`
- Workflows: `project-init`, `sync-instructions`, `upgrade-framework`, `spec-and-execute` (`create-spec` + `execute-tasks`), `product-advisor`, `security-review`
- Playbooks: architecture (decision guide, six styles, API conventions), delivery (local → n2a → n1 → prod), security (OWASP Top 10:2025, API 2023, ASVS 5 L2, LLM 2026, Agentic 2026), testing, observability, hosting & IaC, AI, self-maintenance
- Stacks: `web-react` (default design system adapted from clonify.com), `java-remote`, `net-services`, `automation-playwright`, `infra-terraform`, `ai-python-langgraph`, `_template`
- Templates: `deploy.yml`, `promote.yml`, `security.yml`, `dependabot.yml`, `zap-rules.tsv`
- Tooling: `stacks/activate.ps1` (profile activation, including brownfield root apps via `-RootPaths`), `stacks/KEY-CHOICES.md`, `agent-os.yml` manifest
