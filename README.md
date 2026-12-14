# GumballsDungeonsWorkshop

面向 Steam 版《不思议迷宫》的开源 Windows 11 x64 工具。

[下载最新正式版](https://github.com/tryking123/GumballsDungeonsWorkshop/releases/latest) · [版本记录](版本记录/README.md) · [玩家说明](packaging/使用说明.txt)

解压后双击 `GumballsWorkshop.exe`。可自动查找游戏、分类搜索、预览标准图片和试听音频。[鸣钟序幕](docs/images/prelude.png)可以自动播放，点击展开本段，再点击进入下一段。主窗口左下角可检查正式版更新，或预览反馈并通过 GitHub 网页提交。

当前源码支持同账号当前档快照和恢复，以及冈布奥、技能、阵营、道具使用效果、单件装备和套装属性、地图怪物与 Boss 编辑。**本地编辑仅支持 Steam 构建 25202915，不能直接修改角色余额和星级。** 操作、风险与实测范围见[本地编辑说明](docs/local-editing.md)。

[DLC 导入](docs/dlc-import.md)可按四个阵营浏览 264 名冈布奥，按角色、天赋或专属名称搜索。旧图鉴点“预览升级”即可保留名单并启用出战、链接和挂树。在“本地编辑 → DLC 冈布奥 · 属性与技能”修改已导入的队员。部分专属采用端游改编效果，签到、扫荡、砸罐等奖励不接入。写入前请结束探索并备份进度。全量队伍和技能已做离线检查，仍待最终版游戏内实测。

**[1.2.4 便携包](版本记录/v1.2.4.md)附带 `世界树.dlc`。** 完整解压即可使用。从 1.2.3 及更早版本切换时需手动解压新版，旧版在线更新器只支持原来的六个文件。1.2.4 可在「在线更新 → 获取最新 DLC」中单独下载正式版提供的兼容数据包。1.2.3 仍需通过「选择数据包」打开本机文件。

主窗口和 DLC 导入窗口均可打开[诊断日志](docs/dlc-import.md#诊断日志)，查看工坊操作和游戏错误，支持刷新、查找、导出和在另一台电脑上打开。日志不会自动上传，分享前请检查个人信息。

本项目是社区项目，与游戏开发商、发行商及 Valve 无官方关联。仓库保存本项目代码、文档及经授权的社区模板和素材，不收录游戏安装文件、提取的游戏资源、存档或用户数据。

[自定义技能与道具](specification/creations.md)支持独立挂载装备、选用自定义掉落和按冈布奥配置出战携带。在冈布奥的 **专属技能 → 自定义技能** 中可选用个人作品，确认预览后绑定该角色。[叠层被动、主动技能与 AI 创作](specification/stack-skills.md)可用于模拟战斗、制作图标与特效，或通过对话生成候选稿。

主窗口的 **内置模板** 提供[心之钢](templates/items/README.md)与[剑心犹在 ＋ 无敌斩](templates/gumballs/README.md)。选择后可离线预览，按需导入个人库。

## 后续目标

1. 编辑用户自己的本地存档和基础游戏配置。
2. 自定义冈爆及其局外养成：遵循统一的数据规范，同时允许自定义被动效果和出战效果。
3. 自定义道具：建立统一的数据规范，支持定义道具属性与效果，具体能力以游戏格式验证结果为准。
4. 自定义地图列为远期规划，当前只保留需求入口。

软件内置经过审查的冈布奥技能和道具模板。贡献者可以用 AI 辅助制作自定义数据和素材，通过 PR 提交。地图模板可先收集，地图编辑和应用仍属远期规划。

功能边界和分期见 [产品范围](docs/product-scope.md)。实际文件格式、可修改字段和游戏兼容性需要后续验证。

## 使用与参与

- 玩家从发布页下载便携包，无需安装 .NET、配置 AI 或登录。
- 开发者可按[贡献指南](CONTRIBUTING.md)从源码改进功能、复现并修复问题。
- 创作者可按[项目技能](docs/skills.md)使用自己的 AI 工具，也可在桌面软件里接入自己的 AI 服务。作品默认保存在本地，下载与投稿均由用户主动选择。

安装向导、创作校验工具和线上内容库尚未发布，设计见[创作与素材分发方案](docs/content-distribution.md)。

## 目录

| 路径 | 用途 |
| --- | --- |
| `src/` | C# 桌面端源代码，模块划分见[架构说明](docs/architecture.md) |
| `packaging/` | Windows 安装包制作脚本和说明 |
| `tasks/` | 待办任务清单 |
| `bugs/` | 缺陷清单 |
| `config/` | 可提交的配置示例；本机配置不入库 |
| `docs/` | 产品范围、AI 开发和 Git 工作规范 |
| [`specification/`](specification/README.md) | 技能描述与效果的键值、占位符和扩展规范 |
| `templates/` | 社区贡献的冈爆、道具、地图模板及配套素材 |
| `game-data/assets/` | [本地游戏素材映射](config/README.md)，在本机生成，不入库或打包 |
| `.agents/skills/` | 项目专用 AI 技能 |
| [`.claude/`](.claude/references/README.md) | Claude Code 项目规则、设置和技能入口 |
| `.github/` | Issue 和 PR 模板 |

## 本地开发

1. 使用 Windows 11 x64 开发环境。
2. 安装 .NET 10 x64 SDK，在仓库根目录运行 `dotnet run --project src/Workshop.Desktop`。见[源码说明](src/README.md)和[打包说明](packaging/README.md)。
3. 可选用[素材映射脚本](config/README.md)生成本机索引。桌面端直接读取游戏目录，无需先生成索引。开发进度见[任务清单](tasks/TODO.md)。

贡献流程见 [CONTRIBUTING.md](CONTRIBUTING.md)。本项目代码按 [GNU GPL v3](LICENSE) 授权；游戏文件不在此授权范围内。

AI 技能及适用场景见 [项目技能](docs/skills.md)。
