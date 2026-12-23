# Windows 发布

## 便携版

版本号来自源码。1.2.4 开始随包提供[世界树 DLC](../docs/dlc-import.md)，在线更新窗口也可单独获取兼容数据包。

在 Windows x64 安装 .NET 10 SDK 和 PowerShell 7.6 以上版本。把本地 `世界树.dlc` 放在仓库的 `手游/file/` 下，或给打包命令传入 `-DlcDirectory <已解压的数据包目录>`。首次打包需连接 NuGet 获取脚本中固定版本的运行时。关闭正在使用的同版 EXE 后，从仓库根目录运行以下命令。

```powershell
dotnet build Workshop.slnx -c Release
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\packaging\Publish-Windows.ps1
pwsh -NoProfile -File .\tools\Check-Release.ps1
```

脚本在 `packaging/output/` 下生成便携目录、便携 ZIP、独立 DLC ZIP 和 UTF-8 的 SHA-256 校验文件。便携包内含自包含 EXE、玩家说明、项目许可、运行时声明和随版本发布的 DLC。两份模板及其图标随 EXE 分发。启动时原生组件会解压到用户临时目录。对外分发时一起提供构建该版本的完整源码。

本地试用可给打包脚本加 `-Preview`，产物会写入独立的 `packaging/output/preview-时间戳/`，源码版本号不变。验收时通过 `-PackagePath` 和 `-DlcPackagePath` 指定该目录下的两份 ZIP。

技能设计规则、49 种效果与 25 种触发的单选目录、素材提示和示例编入 EXE，不依赖开发目录或 Excel。模型服务与密钥由使用者配置。可用 `pwsh -NoProfile -STA -File tools/Check-SkillCards.ps1` 核对编辑器和嵌入规则，用 `pwsh -NoProfile -File tools/Check-AiMaterials.ps1` 在本机回环地址模拟模型请求。

在已安装受支持游戏的开发机上，用 `pwsh -NoProfile -File tools/Check-CardRuntime.ps1` 只读核对技能表，检查五级链、重复卡片、新旧技能共存、绑定和卸载。传入 `-Lua lua5.1` 或 `-Python py`（需安装 lupa.lua51）可同时检查生成脚本的 Lua 5.1 语法。实机结算另行在独立存档验证。

## 随版本发布的 DLC

维护者明确发布的每份 DLC 都要登记到 [ReleaseDlc.json](ReleaseDlc.json)，键为顶层文件名，值为小写 SHA-256。打包和程序读取共用这份清单。便携包将每份 DLC 放在 EXE 旁，独立包只包含同样的 DLC 文件。缺失、摘要不符或超过 64 MiB 时停止打包。禁止扫描目录批量加入其他数据。源码包和 Git 仓库只保留清单和代码，排除 DLC 原件、`手游/`、APK 和提取素材。

独立包命名为 `GumballsWorkshop-<版本>-dlc.zip`。工坊从最新正式版优先获取它，未提供时可从 1.2.4 及之后的便携包中提取。只有匹配当前版本清单的数据会保存到用户目录。独立包的发布信息异常时禁用获取，程序更新仍可使用。

## 正式版与在线更新

封版前在[版本记录](../版本记录/README.md)增加迭代说明。正式发布从合入 `main` 的提交打标签 `v<版本>`，在同一标签生成便携包、独立 DLC 包和源码包。核对素材分发授权，经维护者决定发布后，将三个 ZIP 及包含它们和 EXE 摘要的 `SHA256SUMS.txt` 上传发布页，复查远端大小与 SHA-256。

工坊只在点击入口时访问本项目 GitHub 正式发布页。下载要求三段式版本号、对应的 `GumballsWorkshop-<版本>-win-x64.zip`、GitHub 提供的 SHA-256 和脚本列出的六个基础文件及清单内的 DLC。摘要可校验内容，不能替代数字签名。1.2.3 及更早版本不识别新增文件，需手动下载解压一次。以后增删或改名 DLC 时，同样需核对旧更新器的文件列表并说明升级方式。

更新安装到用户目录的独立版本文件夹，要求支持 Windows 互联网来源标记。保留旧程序、本地设置和备份。重复下载同一目录会停止并提示路径。若需要回退，先用新版恢复旧版可识别的游戏配置，再退出新版，从旧目录启动。1.0.0 用户需手动下载最新便携版一次。

## 后续安装包

打包时排除整个 `game-data/`，也不要跟随其中的快捷方式收集文件。

计划将 .NET 的 `win-x64` 自包含发布目录打成安装包，输出到被 Git 忽略的 `packaging/output/`。构建方案见[桌面端架构](../docs/architecture.md)。安装包制作、版本信息、卸载和许可证展示由 T-007 实现。

软件内置模板和图片、模型、音频素材应只来自已审查的 `templates/` 内容；打包时保留作者与授权信息，并排除游戏本体资源。

玩家版随包提供运行时、离线校验规则和精选模板，不包含密钥、用户草稿或下载缓存。发布页关联对应源码标签、构建说明和安装包校验值。在未安装开发工具和 .NET 桌面运行时的 Windows 11 x64 环境中验证离线安装、启动和基础操作。升级或卸载不得误删个人作品与备份。
