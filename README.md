# 霸王的大陆 HD

这是《霸王的大陆 HD》的公开源码。项目使用 Godot .NET 和 C#，为本机游戏提供单人战役界面，支持鼠标、键盘和手柄。

当前界面包含城市情报、出征名单和辎重安排、战场行军、计策、交锋军令与战报。调动武将和运输物资可直达其他任意本军城池，每次消耗一枚命令书。战场可直接点击相邻敌军，在右栏确认攻击。

## 在 Windows 上运行

1. 安装 x64 .NET SDK，目标框架为 `net10.0`。将 Godot 4.8 .NET 编辑器解压到 `.tools/Godot_v4.8-stable_mono_win64`。需要导出 Windows 版时，另行安装对应的导出模板。
2. 使用你有权使用的兼容简体汉化 ROM 和模拟核心，分别放在 `local/game.nes` 和 `.tools/fceumm/fceumm_libretro.dll`。程序会核对支持的版本。
3. 从仓库根目录运行以下命令。

```powershell
. ./tools/Env.ps1
dotnet build src/BawangHD.Game/BawangHD.Game.csproj
& $Editor --path src/BawangHD.Game
```

运行 `./tools/Package.ps1 -Preview` 可在本机生成 Windows 开发预览。构建说明见[开发环境](docs/开发环境.md)，操作见[游戏说明](docs/游戏说明.txt)。

公开仓库提供源码、自制美术及附有出处的素材。ROM、模拟器二进制、存档、调试截图、音轨及其转谱工具保留在本机。背景配乐为可选本机资源。素材许可与署名见[素材来源](docs/素材来源.md)。
