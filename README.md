# APImoniter

Windows 11 x64 离线托盘样机。面板显示单个演示 Key 的本地固定用量数据，包括统计区间、刷新时间、请求数、Token、演示费用和模型分类。

## 开发与运行

在项目根目录使用 M0 准备的 .NET 10 x64 便携 SDK。NuGet 还原需要网络，后续编译、快测和运行可离线执行。

使用 PowerShell 执行以下命令。还原使用 NuGet 官方公共源。

~~~powershell
$dotnet = Join-Path $env:LOCALAPPDATA 'APImoniter/dotnet/10.0.404/dotnet.exe'
& $dotnet restore APImoniter.slnx
& $dotnet test tests/APImoniter.Core.Tests/APImoniter.Core.Tests.csproj --no-restore
& $dotnet build src/APImoniter.Desktop/APImoniter.Desktop.csproj --no-restore
& $dotnet src/APImoniter.Desktop/bin/Debug/net10.0-windows/win-x64/APImoniter.Desktop.dll
~~~

直接运行同目录的 Debug exe 时，可在当前 PowerShell 会话设置 DOTNET_ROOT_X64 指向便携 .NET 10 SDK 目录。

## 验收

- 单击托盘图标显示或隐藏面板，右键可打开、刷新或退出。面板支持 Tab、方向键、F5 刷新和 Esc 隐藏。关闭面板后托盘仍在，再次启动保持一个实例。
- 切换场景会刷新。依次查看正常、已知零、无记录、部分未知和模拟失败。刷新失败会保留上次成功的统计区间和时间。距上次成功满 60 秒后标为过期，休眠恢复后按当前时间计算。
- 正式目录产物另行验收。在受支持的 Windows 11 x64 隔离环境中，以标准用户断网运行自包含 win-x64 产物，检查托盘流程、休眠恢复及 100% 和 150% 显示缩放。
