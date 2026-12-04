# 项目技能

技能放在 `.agents/skills/<名称>/SKILL.md`，使用 `name` 和 `description` 元数据说明用途。支持项目技能发现的 AI 工具可按描述加载；其他工具可通过根目录 `AGENTS.md` 的索引手动读取。技能提供任务操作指导，具体需求仍以任务和用户要求为准。

| 技能 | 使用场景 |
| --- | --- |
| [`plan-task`](../.agents/skills/plan-task/SKILL.md) | 将想法或缺陷整理为有验收条件的任务 |
| [`inspect-game-data`](../.agents/skills/inspect-game-data/SKILL.md) | 只读识别游戏、存档和配置数据 |
| [`edit-local-data`](../.agents/skills/edit-local-data/SKILL.md) | 实现本地存档与配置的安全编辑 |
| [`custom-gumball`](../.agents/skills/custom-gumball/SKILL.md) | 建立自定义冈爆、局外养成和效果规范 |
| [`custom-item`](../.agents/skills/custom-item/SKILL.md) | 建立自定义道具的数据和效果规范 |
| [`contribute-template`](../.agents/skills/contribute-template/SKILL.md) | 协助创作和审查社区模板及配套素材 |
| [`windows-release`](../.agents/skills/windows-release/SKILL.md) | 制作与验证 Windows 安装包 |

地图编辑仍是远期规划，确定格式和功能后再创建专用技能。
