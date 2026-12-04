# Windows 发布

## 便携版

版本号来自源码。当前 1.1.0-dev.1 包含本地编辑，1.0.0 发布标签对应只读版本。

在 Windows x64 安装 .NET 10 SDK 后，从仓库根目录运行以下命令。首次打包需连接 NuGet 获取脚本中固定版本的运行时。关闭正在使用的旧版 EXE 后再打包。

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\packaging\Publish-Windows.ps1
```

脚本在 `packaging/output/` 下生成便携目录、ZIP 和 SHA-256 校验文件。ZIP 内含自包含 EXE、玩家说明、项目许可及运行时声明。启动时原生组件会解压到用户临时目录。对外分发时一起提供构建该版本的完整源码。

## 后续安装包

打包时排除整个 `game-data/`，也不要跟随其中的快捷方式收集文件。

计划将 .NET 的 `win-x64` 自包含发布目录打成安装包，输出到被 Git 忽略的 `packaging/output/`。构建方案见[桌面端架构](../docs/architecture.md)。安装包制作、版本信息、卸载和许可证展示由 T-007 实现。

软件内置模板和图片、模型、音频素材应只来自已审查的 `templates/` 内容；打包时保留作者与授权信息，并排除游戏本体资源。

玩家版随包提供运行时、离线校验规则和精选模板，不包含密钥、用户草稿或下载缓存。发布页关联对应源码标签、构建说明和安装包校验值。在未安装开发工具和 .NET 桌面运行时的 Windows 11 x64 环境中验证离线安装、启动和基础操作。升级或卸载不得误删个人作品与备份。
