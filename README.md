<p align="center">
  <img src="docs/cunmou.svg" width="80" alt="寸眸 cunmou 图标">
</p>
<h1 align="center">寸眸 cunmou</h1>
<p align="center"><strong>方寸之间，尽收眼底。</strong></p>
<p align="center">Windows 无声录屏工具。录制、保存 MP4 和一键压缩都在本机完成。</p>
<p align="center"><strong>Windows · 0.2.1 预览版 · 便携免安装 · MIT</strong></p>
<p align="center">
  <a href="https://github.com/zhengo/LocalScreenRecorder/releases/download/windows-native-v0.2.1/LocalScreenRecorder-Windows-Native-0.2.1.zip"><strong>下载 Windows 原生版 · 129.9 KiB</strong></a>
  &nbsp; · &nbsp;
  <a href="https://github.com/zhengo/LocalScreenRecorder/releases/download/windows-ff-v0.2.1/LocalScreenRecorder-Windows-FF-0.2.1.zip"><strong>下载 FF 版 · 128.5 KiB</strong></a>
  &nbsp; · &nbsp;
  <a href="docs/English.md">English</a>
</p>

<p align="center"><img src="docs/recorder.png" width="528" alt="录屏主界面，包含屏幕选择、清晰度、鼠标与快捷键选项、保存路径和一键压缩"></p>

**解压后双击 `寸眸.exe` 即可使用。** 从「本地录屏」升级时，请先在托盘退出旧程序。新版本沿用原来的默认录像目录，旧录像无需搬动。

## 选哪个版本

**第一次使用，先试原生版。** 电脑里已有 FFmpeg、经常录长教程或在意成片体积，可以选 FF 版。两版都离线运行，只录画面，**不录麦克风或系统声音**。

| | Windows 原生版 | FF 版 |
|---|---|---|
| 下载与校验 | [原生版发行说明](https://github.com/zhengo/LocalScreenRecorder/releases/tag/windows-native-v0.2.1) · [SHA-256](https://github.com/zhengo/LocalScreenRecorder/releases/download/windows-native-v0.2.1/LocalScreenRecorder-Windows-Native-0.2.1.zip.sha256) | [FF 版发行说明](https://github.com/zhengo/LocalScreenRecorder/releases/tag/windows-ff-v0.2.1) · [SHA-256](https://github.com/zhengo/LocalScreenRecorder/releases/download/windows-ff-v0.2.1/LocalScreenRecorder-Windows-FF-0.2.1.zip.sha256) |
| 运行条件 | Windows 媒体组件可用，支持 H.264 编码 | 自备支持 libx264 的 `ffmpeg.exe`，放到程序旁或加入 PATH |
| 编码 | Media Foundation，允许使用硬件编码，初始化失败再尝试软件路径 | FFmpeg 调用 libx264，CPU 编码 |
| 压缩已有 MP4 | 单路视频，可带一条 AAC 音轨 | 首路视频，复制 MP4 兼容的音轨，可保留多条 |
| 适合 | 免配 FFmpeg，录制时希望少占内存 | 更在意文件大小，或系统媒体组件不可用 |
| 源码 | [windows-native](https://github.com/zhengo/LocalScreenRecorder/tree/windows-native) | [main](https://github.com/zhengo/LocalScreenRecorder/tree/main) |

两个 ZIP 都只含程序、说明和 MIT 许可，**FF 版体积未计入 FFmpeg**。同时下载两版时，请分别解压到不同目录。两版均使用 Windows 的 .NET Framework，已在 Windows 11 x64 上验证，尚未签名。下载时请选上面的便携包，GitHub 自动生成的 Source code 包只含源码。

## 第一次录制

1. 选屏幕和清晰度。默认适配 1920 × 1080，较小屏幕不放大。录 CAD 尺寸、代码或细线时选 **原始分辨率**。性能不足可用 720p、24 帧。
2. 在保存位置旁点 **更改** 选目录，或点 **打开** 直接查看。默认保存在系统“视频”目录下的“本地录屏”。
3. 点 **开始录制**，看到“正在录制”后再操作。可以随时暂停、继续。暂停期间不抓屏，暂停时长不进入成片。
4. 点 **停止并保存**，等到“已保存”后再打开录像。录制前建议用十秒钟试录，核对屏幕、文字大小和播放效果。

### 关闭窗口后怎么控制

默认关闭到托盘。点 × 后，录制或压缩仍会继续。把鼠标停在托盘图标上即可打开面板，开始录制需要手动点击。右键可退出程序。

**0.2.1 的托盘图标不再显示 REC。** 状态符号居中放大，山形背景淡化。停止时出现白色方块，保存完成约 1.2 秒后恢复空心环。下表使用两版在 Windows 11 通知区实测一致的 32 × 32 像素图标（200% 缩放）。

| 待机 | 录制中 | 已暂停 | 停止并保存 |
|:---:|:---:|:---:|:---:|
| ![金色空心环](docs/tray-idle.png) | ![红色实心圆](docs/tray-recording.png) | ![金色双竖](docs/tray-paused.png) | ![白色方块](docs/tray-saving.png) |

暂停后点 **继续**，图标会重新变为红色实心圆。托盘图标若藏在折叠区，先点任务栏上的上箭头。

| 待机 · 约 0.25 秒 | 录制中 · 约 0.9 秒 | 已暂停 · 约 0.9 秒 |
|:---:|:---:|:---:|
| ![打开软件或开始录制](docs/idle.png) | ![暂停或停止并保存](docs/recording.png) | ![继续或停止并保存](docs/paused.png) |

### 录完压缩

点击 **一键压缩** 处理最近录像。没有最近录像时，可以选择已有 MP4。程序保留分辨率，先压缩再解码检查。通过检查且文件更小时，才会在原目录另存带“压缩”标记的副本。原片始终保留。转码有损，精细标注请保留原片。

<p align="center"><img src="docs/progress.png" width="500" alt="一键压缩时，窗口底部显示阶段、进度条和百分比"></p>

### 隐私与操作提示

默认显示鼠标，可选点击光圈。快捷键提示默认关闭。开启后仅在录制时识别预设命令，如 Ctrl + S、方向键和 Esc，在成片左上角短暂显示。普通文字和单独的字母、数字不显示。检测到输入控件、密码框、文本光标或无法确认焦点时跳过。程序不读剪贴板，不保存键盘日志。

**敏感操作前请暂停。** 快捷键过滤无法遮盖屏幕上已有的密码、通知或私人内容。程序会请求系统排除录屏窗口，实际结果受系统和捕获方式影响。锁屏、安全桌面和受保护内容不在支持范围内。

## CAD 实录参考（0.2.0）

以下是 0.2.0 的短测记录。0.2.1 复测了系统托盘、合成录制、暂停恢复、解码和压缩，未重跑 CAD 性能测试。

在同一台 Windows 11 x64 电脑上，用 eDrawings 打开无敏感信息的法兰 DXF 样图。两次均使用 DXGI，原始分辨率 3072 × 1920，保留鼠标，关闭快捷键提示。每段约 11.47 秒，共 344 帧。静止画面中，细字如 `12.58`、`R3.25` 和 `±0.05` 的数值都可辨认。

| 本机短测 | Windows 原生版 | FF 版 |
|---|---:|---:|
| 平移 / 缩放有效帧率 | 30 / 30 fps | 30 / 30 fps |
| 录制期间平均 CPU | 8.57% | 10.16% |
| 录制期间平均工作集 | 325.6 MiB | 467.9 MiB |
| 窗口待机 / 托盘静置后工作集 | 45.2 / 7.7 MiB | 45.2 / 6.7 MiB |
| 停止后最初几秒的工作集 | 210.5 MiB | 73.7 MiB |
| 原片 → 压缩副本 | 46.30 → 15.52 MB | 22.46 → 4.59 MB |

<details>
<summary>测试方法、差异和局限</summary>

- Core Ultra 7 155H，22 个逻辑处理器。用测试程序加载对应版本的真实窗口与录制流程，驱动同样的平移和缩放。按画面标记区分运动区间，排除标记后对解码图像做相邻帧差分。原生版平移 108 帧、缩放 90 帧，FF 版平移 107 帧、缩放 90 帧，运动段均未发现连续重复画面。原片和压缩版都通过了全片解码检查。
- CPU 按全机算力折算，约每 200 毫秒采样工作集。FF 版录制时包含 FFmpeg 子进程。窗口隐藏且空闲约 12 秒后会请求 Windows 回收闲置工作集，托盘数值在隐藏约 13 秒后采样。工作集只表示当前驻留的内存。原生版停止后短期占用较高。
- 两版编码参数不同，压缩后的体积不能直接代表画质。原生版是否使用硬件编码取决于系统、驱动与分辨率，本次未单独确认实际编码设备。未覆盖其他电脑、长时间录制、精简系统或所有外部 MP4。30 帧是目标，负载过高时可能补帧。

</details>

## 从源码构建

选择上方对应分支，在项目根目录使用 Windows PowerShell 运行以下命令。使用系统 .NET Framework 4.x 的 C# 编译器，无需还原 NuGet 包。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\platforms\windows\Build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\platforms\windows\Test.ps1
```

FF 版生成到 `out\windows-ff-c1\寸眸.exe`，原生版生成到 `out\windows-native-c1\寸眸.exe`。完整开发自检需在 PATH 中提供 FFmpeg 和 FFprobe，用来生成测试片并独立检查结果。原生版测试在启动待测程序时移除它们的搜索路径。合成自检不抓取桌面。

## 许可

项目代码使用 [MIT 许可证](LICENSE)，允许商用、修改和再分发，须保留版权声明和许可文本。FFmpeg 及其组件遵循各自许可证，未随本项目分发。
