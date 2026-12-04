# 软件源代码

Windows 11 x64 安装 .NET 10 SDK 后，在仓库根目录运行：

```powershell
dotnet build Workshop.slnx -c Release
dotnet run --project src/Workshop.Desktop
```

Core 提供素材模型、分类和搜索。Infrastructure 定位 Steam 库、扫描文件并识别图片签名。Desktop 使用 WPF 绑定扫描状态与结果，按需显示预览。后续规划见[桌面端架构](../docs/architecture.md)。游戏原件不得复制到这里。
