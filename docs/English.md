<img src="cunmou.svg" width="72" alt="cunmou logo">

# cunmou · 寸眸

方寸之间，尽收眼底。

[中文](../README.md) · Windows 0.2.1 preview · MIT · Portable · Offline

**cunmou** is a silent screen recorder for Windows, formerly called 本地录屏 (Local Screen Recorder). Recording and compression run entirely on your PC. Version 0.2.1 introduces the mountain icon and centered, text-free tray controls. Exit the old app from its tray menu before upgrading. Your default recordings folder stays the same.

Save a display recording as an H.264 MP4. Pause and resume without leaving gaps in the video. Use the tray controls, highlight clicks, or show selected shortcuts. Compression keeps the original and only saves a smaller copy after a decode check.

<img src="recorder.png" width="528" alt="Recorder controls, display selection, quality and folder">

| | Windows Native | FF |
|---|---|---|
| Download | [Native ZIP, 129.9 KiB](https://github.com/zhengo/LocalScreenRecorder/releases/download/windows-native-v0.2.1/LocalScreenRecorder-Windows-Native-0.2.1.zip) | [FF ZIP, 128.5 KiB](https://github.com/zhengo/LocalScreenRecorder/releases/download/windows-ff-v0.2.1/LocalScreenRecorder-Windows-FF-0.2.1.zip) |
| Release notes and verification | [Native](https://github.com/zhengo/LocalScreenRecorder/releases/tag/windows-native-v0.2.1) · [SHA-256](https://github.com/zhengo/LocalScreenRecorder/releases/download/windows-native-v0.2.1/LocalScreenRecorder-Windows-Native-0.2.1.zip.sha256) | [FF](https://github.com/zhengo/LocalScreenRecorder/releases/tag/windows-ff-v0.2.1) · [SHA-256](https://github.com/zhengo/LocalScreenRecorder/releases/download/windows-ff-v0.2.1/LocalScreenRecorder-Windows-FF-0.2.1.zip.sha256) |
| Source | [windows-native](https://github.com/zhengo/LocalScreenRecorder/tree/windows-native) | [main](https://github.com/zhengo/LocalScreenRecorder/tree/main) |
| Runtime | Windows Media Foundation with H.264 encoding | Supply an FFmpeg build with libx264 beside the app or on PATH |
| Compress MP4 | One video and optional single AAC track | First video and compatible audio tracks |
| Best for | Simple setup and lower recording memory in our test | Smaller files in our test |

Extract the ZIP and open `寸眸.exe`. The UI is in Chinese. Both editions use .NET Framework and were tested on Windows 11 x64. The builds are unsigned. Verify the ZIP against the SHA-256 in the [release notes](https://github.com/zhengo/LocalScreenRecorder/releases). The FF download excludes FFmpeg.

**Start** 开始录制 · **Pause** 暂停录制 · **Resume** 继续录制 · **Stop and save** 停止并保存 · **Compress** 一键压缩

Closing the window minimizes to the tray by default. Recording continues. Hover for 250 ms when idle or 900 ms during recording. Use the right-click menu to exit.

![Recording controls](recording.png)

Both editions displayed the same 32 × 32 px icons in the Windows 11 notification area at 200% scaling. After you stop, the square remains visible for about 1.2 seconds after saving, then the idle ring returns.

| Idle | Recording | Paused | Stop and save |
|:---:|:---:|:---:|:---:|
| ![Gold ring](tray-idle.png) | ![Red circle](tray-recording.png) | ![Gold pause bars](tray-paused.png) | ![White square](tray-saving.png) |

**Privacy.** No microphone or system audio is captured. Optional shortcut hints are off by default and limited to selected commands during recording. The app skips recognized text fields and unknown focus, and does not store key logs. Pause before sensitive actions. Anything visible on the display can appear in the video.

**CAD test (0.2.0).** Both editions delivered 30 distinct frames per second during pan and zoom in a short 3072 × 1920 DXGI test. Native averaged 8.57% CPU and 326 MiB working set, versus 10.16% and 468 MiB for FF including its encoder process. For 11.47 seconds of footage, Native produced 46.30 MB and FF produced 22.46 MB. Results vary with hardware, drivers and workload. For 0.2.1 we retested the tray, synthetic recording, pause and resume, decoding and compression. The CAD benchmark has not been repeated.

**Build.** Run `platforms\windows\Build.ps1` from the selected branch using Windows PowerShell. The executable is `out\windows-native-c1\寸眸.exe` for Native and `out\windows-ff-c1\寸眸.exe` for FF. The optional `Test.ps1` uses FFmpeg and FFprobe to create and inspect fixtures. The Native app itself runs without either tool.

[MIT license](../LICENSE) · Third-party software retains its own license.
