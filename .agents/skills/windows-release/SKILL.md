---
name: windows-release
description: 建立或执行本项目 Windows 安装包的构建、验证和发布准备；适用于打包脚本、安装卸载和版本交付。
---

# Windows 打包与发布

读取 `packaging/README.md`、`docs/git-workflow.md` 和应用实际构建配置。以仓库源码和声明的依赖生成可复现安装包，产物写入被 Git 忽略的 `packaging/output/`。

检查安装、启动、升级、卸载及本地配置和备份数据的保留行为；记录验证所用 Windows 和游戏版本。安装包应包含本项目许可证和来源说明。维护者明确随版本发布的 DLC 必须逐项登记到 `packaging/ReleaseDlc.json`，同步放入便携包和独立 DLC 包，并运行 `tools/Check-Release.ps1` 核对。清单外的游戏文件、用户存档和秘密信息不得打包。DLC 数据不入库，不放进源码包。

封版前先在 [版本记录](../../../版本记录/README.md) 添加对应版本文件并更新索引，核对源码版本、说明和下载链接。发布说明列出功能、验证范围、已知限制和产物校验值。发布到 GitHub 或其他平台前，由维护者决定发布时机。正式发布后检查在线更新器能否识别和校验该版本。
