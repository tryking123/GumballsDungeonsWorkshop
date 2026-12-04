# Git 工作规范

本仓库使用 `develop` 作为日常集成分支，`main` 作为稳定发布分支。普通改动从最新 `develop` 创建分支，PR 以 `develop` 为目标；准备发布时再将 `develop` 合入 `main`。

## 分支

- 功能：`feature/<issue-id>-<short-summary>`；没有 Issue 时可用 `feature/<short-summary>`。
- 修复：`fix/<short-summary>`；文档：`docs/<short-summary>`；维护：`chore/<short-summary>`。
- 分支名使用英文小写和连字符。已有未提交改动时先检查归属，避免覆盖他人工作。

## 提交与 PR

- 提交标题用英文单行，最长 72 字符，描述实际改动；只暂存本次任务文件。
- PR 说明目标、主要改动、关联 Issue、实际验证与未验证项。界面变化附截图。
- 功能、修复、文档和维护分支的 PR 合入 `develop`；发布 PR 从 `develop` 合入 `main`，并附版本说明和验证范围。
- 合并前检查 diff、敏感信息、第三方素材和许可证；合并与发布由维护者决定。
- 不强推共享分支，不提交构建产物、安装包和本地配置。
