# Claude Code 使用说明

从仓库根目录启动 Claude Code。[项目入口](../CLAUDE.md) 导入根目录的 [AGENTS.md](../../AGENTS.md)。在对话中输入 `/` 查找项目技能，例如 `/contribute-template 检查道具模板的图片引用和授权说明`。

## 按任务查阅

| 任务 | 参考文件 |
| --- | --- |
| 规划与验收 | [产品范围](../../docs/product-scope.md)、[任务清单](../../tasks/TODO.md)、[缺陷清单](../../bugs/BUGS.md) |
| 开发与审查 | [AI 开发流程](../../docs/ai-workflow.md)、[技能索引](../../docs/skills.md) |
| 子智能体协作 | [启用条件、分工与交接](../../docs/subagents.md) |
| 调查游戏目录 | [本地配置说明](../../config/README.md) |
| 提交社区模板或素材 | [模板贡献说明](../../docs/template-contributions.md)、[素材目录](../../templates/assets/README.md) |
| 提交、合并与发布 | [Git 规范](../../docs/git-workflow.md)、[Windows 打包说明](../../packaging/README.md) |

## 维护规则与设置

- `.claude/skills/<名称>/SKILL.md` 只保留技能名称、描述和正文链接。调整步骤时只修改 `.agents/skills/` 下的正文。增删技能或修改名称、描述时，同步更新对应入口和技能索引。
- [项目设置](../settings.json) 仅声明编辑器校验所用的 JSON Schema。构建步骤见[源码说明](../../src/README.md)，不自动执行提交钩子。
- 个人设置放在 `.claude/settings.local.json`，个人说明放在仓库根目录的 `CLAUDE.local.md`。两者均由 Git 忽略。
- 维护者的中文提交格式只适用于维护者本人和代其提交的 AI，其他贡献者可沿用自己的习惯。
