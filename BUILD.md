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

专项检查在仓库根目录运行。宿主和输出检查会短暂显示合成画面，需交互式 Windows 桌面。输出检查额外需要 Python 3 标准库。

~~~powershell
./tests/check-host.ps1
./tests/check-files.ps1
./tests/check-output.ps1
~~~

宿主检查覆盖同一热键冲突、释放与读取、无效管道消息、重复激活、关闭后重开。文件检查覆盖中文目录、原子替换、防覆盖及快速保存重名。输出检查通过独立测试入口调用 CaptureForm 的生产输出方法，校验取消零字节、PNG 长宽、校验和及解压像素，不代表真实聊天客户端联调。

## 一键回归

在 Windows 交互式桌面运行 `./tests/run-all.ps1`。首次构建需 .NET 8 SDK 从 NuGet 还原 ZXing.Net 0.16.11。Windows 识别接口引用系统 WinMetadata，OCR 回归使用简体中文和英语（美国）语言包。系统语言缺失时，请先在 Windows 语言选项安装文字识别。发布时随附 third-party/Apache-2.0.txt。

脚本分别运行 csc 与 SDK 构建、自检、Review 检查和所有 check-*.ps1 专项脚本。贴图检查会创建重叠的真实窗口并检查系统命中，运行时请避免其他置顶窗口遮挡。OCR、历史、贴图、工程和条码测试仅使用合成样本。真实多屏硬件、输入法、聊天客户端、长时间稳定性仍需另行验收。

## 录屏依赖与专项测试

录屏使用外部进程。仓库不提交 FFmpeg 二进制。install-recording.ps1 从 PyPI 的 imageio-ffmpeg 0.6.0 Windows x64 wheel 提取 FFmpeg 7.1 essentials（gyan.dev，构建参数含 --enable-gpl、--enable-version3、--enable-libx264 和 --enable-libwebp）。脚本固定下载地址、包和可执行文件的 SHA-256。可通过 -OfflineWheel 传入同版本离线包。若另行分发该二进制，需单独核查该构建的许可及对应源码提供条件。测试使用外部编码器，产品包不捆绑它。

~~~powershell
./install-recording.ps1
./install-recording.ps1 -Destination ./bin/Release/net48
python -m pip install Pillow
./tests/run-all.ps1
~~~

也可设置环境变量 QUICKSHOT_FFMPEG 指向已有 FFmpeg 供测试脚本使用。录屏测试会在桌面显示专用色块窗口并采集其 401 × 251 像素区域，运行期间不要遮挡。长截图测试也会采集测试窗口区域。临时测试视频解码后清除。音频测试使用合成噪声与静音，不打开硬件输入。1080p30 为合成视频编码测试，不能证明真实桌面持续达到该帧率。
