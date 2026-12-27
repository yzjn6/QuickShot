# 构建与回归

基线提交 995d803。原始 QuickShot.zip 留在本地，SHA-256 为 D4A2A4FD84DEAB66370EAEDEC6D3B37797AB154DE211B8E6F5244A9C1571E0D9。

Windows x64 使用 .NET 8 SDK 构建，运行时沿用系统 .NET Framework 4.8，保留 WinForms 和 GDI+。标准构建使用 dotnet build -c Release。缺少开发包的离线环境可以使用本机已安装的 4.8 程序集。

~~~powershell
dotnet build -c Release -p:UseInstalledFramework=true
./bin/Release/net48/QuickShot.exe --selftest | Out-Host
./tests/build-review.ps1
./_local_/Review.exe --check | Out-Host
~~~

原有 build.ps1 仍可直接编译根目录 QuickShot.exe。Program 负责启动，CaptureForm 管理截图窗口与输出，Editing 加载工具配置，Shapes 提供标注绘制。自检使用合成图。Review 的 --startup 会采集当前桌面，仅供交互环境测量。
