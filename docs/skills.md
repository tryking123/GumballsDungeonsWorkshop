# 项目技能

技能正文统一维护在 `.agents/skills/<名称>/SKILL.md`。Codex 使用这些文件，Claude Code 通过 `.claude/skills/` 下的同名入口读取它们。其他工具可按下表手动读取。

在项目根目录打开 Claude Code，例如输入 `/plan-task 规划存档备份与恢复`。项目设置和入口维护方式见 [Claude Code 使用说明](../.claude/references/README.md)。

| 技能 | 使用场景 |
| --- | --- |
| [`plan-task`](../.agents/skills/plan-task/SKILL.md) | 将想法或缺陷整理为有验收条件的任务 |
| [`inspect-game-data`](../.agents/skills/inspect-game-data/SKILL.md) | 只读识别游戏、存档和配置数据 |
| [`edit-local-data`](../.agents/skills/edit-local-data/SKILL.md) | 实现本地存档与配置的安全编辑 |
| [`validate-game`](../.agents/skills/validate-game/SKILL.md) | 启动游戏，以独立测试档验证编辑效果并还原 |
| [`custom-gumball`](../.agents/skills/custom-gumball/SKILL.md) | 建立自定义冈爆、局外养成和效果规范 |
| [`design-skill`](../.agents/skills/design-skill/SKILL.md) | 用桌面端同一份设计规范，通过对话创作普通专属、叠层被动、联动连斩或耗能状态技能 |
| [`custom-item`](../.agents/skills/custom-item/SKILL.md) | 建立自定义道具的数据和效果规范 |
| [`contribute-template`](../.agents/skills/contribute-template/SKILL.md) | 协助创作和审查社区模板及配套素材 |
| [`windows-release`](../.agents/skills/windows-release/SKILL.md) | 制作与验证 Windows 安装包 |

地图编辑仍是远期规划，确定格式和功能后再创建专用技能。
