# HappyMeal

## Work items

Work items are in Azure DevOps (`juampidev/HappyMeal`), never in GitHub issues.
A number such as 48 is a work item ID. Read it with the project connector.
GitHub holds only the code, pull requests and CI.

## Issue planning and documentation

When defining, implementing, or closing an issue, read and apply the
[plan-feature](../ai-tools/skills/planning/plan-feature/SKILL.md) skill.
Store story documents in `docs/stories/<identifier>/README.md` from the repository
root. Agree on the plan with the user before implementing and preserve that plan
when completing the closing section. Write story and issue documents in English by
default, even when the user talks in another language. Use another language only
when the user requests it.

For business refinement before technical planning, use
[refine-feature](../ai-tools/skills/planning/refine-feature/SKILL.md).
Both reusable skills are maintained in the sibling `ai-tools` repository under
`skills/planning/` and are available to Codex through the user's `.agents/skills`
links. Keep project-specific conventions in this repository.

## Documentation

- Wiki: `HappyMeal.wiki` (Azure DevOps), configured in `.workflow/project.json`.
- ADRs: in `docs/adr/`, with four-digit numbers, and also published in the wiki as a
  subpage of `Technical-decisions`, which lists them. The repository file is the source.
- Functional pages: in the wiki, under `Functional`.
- Operational pages: in the wiki, under `Operations`. `Backups` and `Deployments` stay
  where they are.
- Status of a published ADR: `Accepted`
- Language: English

Backend-specific instructions are in
[Happymeal-BE/AGENTS.md](Happymeal-BE/AGENTS.md).
