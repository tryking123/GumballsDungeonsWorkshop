# AI 开发流程

借鉴参考项目的“规划 → 设计 → 实现 → 审查 → 发布”流程，按本项目规模执行。

![GumballsDungeonsWorkshop AI 开发与社区模板贡献流程](images/ai-workflow.svg)

图中蓝色为人类负责的环节，绿色为 AI 辅助的环节，橙色虚线表示审查反馈。版式参考 [windy10v10ai/game 的流程图](https://github.com/windy10v10ai/game/blob/develop/docs/ai-workflow_ZH.md)，内容按本项目实际技能与 `develop`、`main` 分支编写。

1. **规划**：在 `tasks/TODO.md` 或 Issue 记录用户目标、范围和验收条件；缺陷记录复现信息。
2. **设计**：涉及架构、游戏文件写入或安装行为时，先在任务或 Issue 中说明方案和风险，再实施。
3. **实现**：阅读 `AGENTS.md`、相关目录说明和现有代码，保持改动聚焦。长期有效的结构约定写进模块 README。
4. **验证与审查**：运行相关检查。PR 写明改动、验证命令和结果、未验证内容；界面变化提供截图。
5. **发布**：确认 Windows 安装与卸载可用、安装包来源与许可证清晰，再发布版本；发布须人工决定。

社区冈爆、道具和地图模板的 AI 辅助提交与审核见 [模板贡献说明](template-contributions.md)。

AI 可以协助各阶段，但不得把未执行的检查写成已通过，也不得把游戏素材、个人路径或密钥加入仓库。

各类任务可按 [项目技能索引](skills.md) 选择对应的操作指南。
