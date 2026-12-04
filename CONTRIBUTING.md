# 贡献指南

欢迎提交问题、文档和代码。开发前请先阅读 [AI 开发流程](docs/ai-workflow.md) 和 [Git 规范](docs/git-workflow.md)。

## 提交问题

- 新功能先在 `tasks/TODO.md` 或 GitHub Issue 中说明目标、用户场景和验收条件。
- 缺陷先在 `bugs/BUGS.md` 或 GitHub Issue 中记录复现步骤、预期结果、实际结果、系统与游戏版本；不要上传存档或包含个人信息的日志。
- 较大改动先讨论方案；小型文档或明显错误可以直接提交 PR。

## 提交代码

1. 从最新 `develop` 创建分支，命名和提交格式见 `docs/git-workflow.md`。
2. 保持改动聚焦，并更新相关文档或任务状态。
3. 运行适用的检查；在 PR 中准确写出已验证和未验证的部分。
4. 日常 PR 以 `develop` 为目标分支，关联相应 Issue。界面改动附截图；发布时由维护者将 `develop` 合入 `main`。

贡献代码需有合法授权，并按本仓库的 GNU GPL v3 授权。不要提交第三方游戏素材或秘密信息。

## 贡献自定义模板

在 `templates/gumballs/`、`templates/items/` 或 `templates/maps/` 中选择对应类别；配套素材放入 `templates/assets/` 的图片、模型或音频目录。可使用 AI 辅助制作，并按 [模板贡献说明](docs/template-contributions.md) 标明作者、来源、授权、适用版本和验证情况。通过 PR 提交到 `develop`，由维护者审核后决定是否收录到软件内置模板库。未经验证的模板不得标记为可在游戏中使用。
