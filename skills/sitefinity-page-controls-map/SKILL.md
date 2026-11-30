---
name: sitefinity-page-controls-map
description: Retired. This skill was merged into sitefinity-page-inspector - use that skill instead. You can delete this skill's folder.
---

# Retired: merged into `sitefinity-page-inspector`

Everything this skill covered - the `sf_object_data` / `sf_control_properties` columns, the two-level `Settings` property hierarchy, `SiblingId` render order and the read SQL - now lives in **`sitefinity-page-inspector`**, alongside the MCP inspection tools. The full table-by-table reference stays in `sitefinity-database-structure`.

Use `sitefinity-page-inspector` instead of this skill.

## Removing this placeholder

Skill installers update skills you already have but never delete them, so this placeholder replaced the old content to keep a stale copy from competing with the merged skill. To remove it:

- **Installed with `install-skills.ps1`:** re-run it; it deletes retired skills automatically.
- **Installed with `npx skills`:** delete the `sitefinity-page-controls-map` folder from your skills directory (for example `~/.agents/skills/` and the agent folders that link to it, such as `~/.claude/skills/`).
