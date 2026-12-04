---
name: windows-release
description: 建立或执行本项目 Windows 安装包的构建、验证和发布准备；适用于打包脚本、安装卸载和版本交付。
---

# Windows 打包与发布

读取 `packaging/README.md`、`docs/git-workflow.md` 和应用实际构建配置。以仓库源码和声明的依赖生成可复现安装包，产物写入被 Git 忽略的 `packaging/output/`。

检查安装、启动、升级、卸载及本地配置和备份数据的保留行为；记录验证所用 Windows 和游戏版本。安装包应包含本项目许可证和来源说明，不捆绑游戏文件、用户存档或秘密信息。

发布说明列出版本、功能、验证范围、已知限制和产物校验值。发布到 GitHub 或其他平台前，由维护者决定发布时机。
