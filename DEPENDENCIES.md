# 依赖和资源清单

## 应用

Windows x64，.NET Framework 4.8，WinForms、GDI+、UI Automation、Windows.Media.Ocr 均使用系统组件。Windows 文字识别语言包由系统提供和管理，版本及磁盘开销因 Windows 版本和语言而异。标准包没有随包提供 OCR 模型、翻译或数学公式模型。增强便携包 QuickShot-OCR.zip 包含本地中英文模型。应用许可证文件见 LICENSE 和 COPYING。

下列托管库嵌入 QuickShot.exe。以下为发布前 DLL 的文件大小，不代表运行时内存。锁定版本及 NuGet 内容摘要见源码 packages.lock.json。

| 组件 | 版本 | 字节 | 随包声明 |
|---|---|---:|---|
| ZXing.Net / zxing.dll | 0.16.11 | 531968 | Michael Jahn 等，Apache-2.0，见 third-party/Apache-2.0.txt |
| NAudio.Core | 2.2.1 | 187904 | Mark Heath 等，MIT，见 third-party/NAudio-MIT.txt |
| NAudio.Wasapi | 2.2.1 | 179200 | 同上 |

## 可选功能

录屏和 WebP 编解码需要外部 FFmpeg。默认不下载、不随包分发。用户可选择本机可信程序，或在程序目录运行 install-recording.ps1。脚本使用 imageio-ffmpeg 0.6.0 Windows x64 wheel 内的 FFmpeg 7.1 essentials，共 87638016 字节。安装前检查 wheel 和二进制 SHA-256，已有不同文件时停止。该构建启用 GPL、version3、libx264 和 libwebp，若另行分发须核对其对应源码与完整许可证义务。

- wheel SHA-256 02fa47c83703c37df6bfe4896aab339013f62bf02c5ebf2dce6da56af04ffc0a
- FFmpeg SHA-256 2ce797a0f88d7f067180338fb227f7b1928ea727bd9a4d7a1d022f7c52af71a3

翻译需另行配置用户信任的服务。应用不包含服务端实现、模型或访问密钥。只有确认发送才会请求。

## 构建和测试

.NET SDK 8.0.418 同补丁带、WiX Toolset 4.0.6、PowerShell、Python 3 和 Pillow 用于构建或测试。openpyxl 用于额外校验 XLSX。这些工具不随应用包分发。使用者需自行确保其开发环境满足各工具许可。

## 可选本地公式组件

0.1.1 起安装包和便携包提供安装脚本及本地工作程序，不携带 Python 运行时、轮子或模型。使用 Windows x64 Python 3.11 及单独的虚拟环境。公式引擎为 Rapid-LaTeX-OCR 0.0.9（上游包标注 Apache-2.0），使用 ONNX Runtime 1.28.0 CPU 推理。预览使用 Matplotlib 3.11.1 MathText，禁用外部 TeX。所有 Python 轮子版本和 SHA-256 见 tools/formula-requirements.txt，四个模型文件来自 RapidAI/RapidLaTeXOCR 发布 v0.0.0，具体名称和 SHA-256 见 install-formula.ps1。代码许可不代表模型权重的再分发授权，另行分发前应逐项核实对应模型和依赖的许可与声明。

本机测试中四个模型文件共 178952787 字节，36 个 Python 轮子共 99324938 字节，安装后 tools/formula 目录约 520 MiB，不含基础 Python。仅用户主动安装时需要下载，运行时通过匿名管道传入图片或文本，工作程序使用本地模型路径。关闭或取消时终止工作进程。应用卸载不删除用户自行安装的虚拟环境和模型。

## 本地文字识别增强便携包

在 Windows x64 和干净的 CPython 3.11 环境下先执行 build.ps1，再运行 python tools/bundle-ocr.py。标准库和运行时取自当前 Python 安装，许可文件位于 tools/ocr/runtime/Scripts/LICENSE.txt。RapidOCR 3.9.2 的 PP-OCRv6 检测和识别模型搭配 ONNX Runtime 1.28.0。依赖版本见 tools/ocr-requirements.txt，各包声明随 packages 目录保留。构建时安装依赖，识别时通过本机管道传递图像和文字。打包过程在独立临时目录进行，不包含便携应用的 Data 目录。该包不含 FFmpeg 或公式模型。
