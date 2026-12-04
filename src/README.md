# 软件源代码

Windows 11 x64 安装 .NET 10 SDK 后，在仓库根目录运行：

```powershell
dotnet build Workshop.slnx -c Release
dotnet run --project src/Workshop.Desktop
```

Core 提供素材模型、草稿字段、范围校验与跨等级复制。Infrastructure 定位 Steam 库，读取素材，校验安装版本，解析配置和管理单文件备份。Desktop 使用 WPF 绑定素材和编辑表单，预览差异并请求确认。见[本地编辑与验证](../docs/local-editing.md)和[桌面端架构](../docs/architecture.md)。游戏原件不得复制到这里。
