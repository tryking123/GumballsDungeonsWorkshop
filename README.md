# GumballsDungeonsWorkshop

面向 Steam 版《不思议迷宫》的开源 Windows 工具。项目处于初始化阶段，目前以开发电脑的 Windows 11 x64（构建号 26300）为首个支持目标，其他系统版本尚未验证。

本项目是社区项目，与游戏开发商、发行商及 Valve 无官方关联。仓库保存本项目代码、文档及经授权的社区模板和素材，不收录游戏安装文件、提取的游戏资源、存档或用户数据。

## 目标

1. 编辑用户自己的本地存档和基础游戏配置。
2. 自定义冈爆及其局外养成：遵循统一的数据规范，同时允许自定义被动效果和出战效果。
3. 自定义道具：建立统一的数据规范，支持定义道具属性与效果，具体能力以游戏格式验证结果为准。
4. 自定义地图列为远期规划，当前只保留需求入口。

软件将内置经过审查的社区冈爆、道具和地图模板，以及模板需要的原创图片、3D 模型等素材。贡献者可以用 AI 辅助制作自定义数据和素材，通过 PR 提交；模板格式与游戏兼容性仍需验证。地图模板可先收集，地图编辑和应用仍属远期规划。

功能边界和分期见 [产品范围](docs/product-scope.md)。实际文件格式、可修改字段和游戏兼容性需要后续验证。

## 目录

| 路径 | 用途 |
| --- | --- |
| `src/` | 软件源代码；确定技术栈后再建立具体模块 |
| `packaging/` | Windows 安装包制作脚本和说明 |
| `tasks/` | 待办任务清单 |
| `bugs/` | 缺陷清单 |
| `config/` | 可提交的配置示例；本机配置不入库 |
| `docs/` | 产品范围、AI 开发和 Git 工作规范 |
| `templates/` | 社区贡献的冈爆、道具、地图模板及配套素材 |
| `.agents/skills/` | 项目专用 AI 技能 |
| [`.claude/`](.claude/references/README.md) | Claude Code 项目规则、设置和技能入口 |
| `.github/` | Issue 和 PR 模板 |

## 本地开发

1. 使用 Windows 11 x64 开发环境。
2. 将 `config/config.example.json` 复制为 `config/config.local.json`，填写本机游戏目录。开发电脑上的目录为 `F:\steam\steamapps\common\slime`，此路径仅用于本地配置。
3. 从 [`tasks/TODO.md`](tasks/TODO.md) 选择任务。技术栈和可运行程序尚未确定，因此当前没有构建或安装命令。

贡献流程见 [CONTRIBUTING.md](CONTRIBUTING.md)。本项目代码按 [GNU GPL v3](LICENSE) 授权；游戏文件不在此授权范围内。

AI 技能及适用场景见 [项目技能](docs/skills.md)。
