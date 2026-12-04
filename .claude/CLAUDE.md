# GumballsDungeonsWorkshop 开发约定

@../AGENTS.md

## Claude Code

- 项目技能通过 `/<技能名>` 调用。先读取入口指向的完整技能正文，再按任务范围执行。正文中的仓库路径均相对于项目根目录。
- 按需查阅 [规则与技能导航](references/README.md)。通用规则维护在根目录的 `AGENTS.md`，技能正文维护在 `.agents/skills/`。
