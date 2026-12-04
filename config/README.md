# 配置

首次配置时，将 `config.example.json` 复制为 `config.local.json`，在 `gameDirectory` 中填写包含 `images` 和 `audio` 的游戏安装目录。JSON 路径可以用正斜杠。该本地配置由素材映射脚本读取，已被 Git 忽略。

## 本地游戏素材映射

在仓库根目录运行以下命令。执行策略只对这一次 PowerShell 进程生效。

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\Map-GameAssets.ps1
```

在资源管理器中打开 `game-data/assets/`。图片、音频、动画、特效、字体和布局分别放在 `images/`、`audio/`、`animations/`、`effects/`、`fonts/`、`layouts/`。双击快捷方式会进入游戏原目录，编辑或删除其中的文件会直接影响游戏。

`index.csv` 按来源目录分组，记录相对游戏根目录的路径、字节数和图片文件头检查结果。可按 `relativePath` 筛选，如 `images/hero/` 或 `images/item/`。索引保留图集描述和场景文件的原路径，便于查找依赖。图片文件头匹配只说明签名符合扩展名，不保证能解码。空白表示未检查该类型。

游戏更新或迁移后，先将 `game-data/assets/` 改名备份，核对本地配置后重新运行。映射仅供本机查阅，整个 `game-data/` 不入库、不打包。
