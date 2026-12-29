<img src="cunmou.svg" width="72" alt="cunmou logo">

# cunmou · 寸眸

方寸之间，尽收眼底。

[中文](../README.md) · Windows 0.2.0 preview · MIT · Portable · Offline

**cunmou** is a silent screen recorder for Windows, formerly called 本地录屏 (Local Screen Recorder). Recording and compression run entirely on your PC. Images on this page preview the new mountain icon and development build. The 0.2.0 downloads still use the original name and icon.

Save a display recording as an H.264 MP4. Pause and resume without leaving gaps in the video. Use the tray controls, highlight clicks, or show selected shortcuts. Compression keeps the original and only saves a smaller copy after a decode check.

<img src="recorder.png" width="528" alt="Recorder controls, display selection, quality and folder">

| | Windows Native | FF |
|---|---|---|
| Download | [Native ZIP, 45.3 KiB](https://github.com/zhengo/LocalScreenRecorder/releases/download/windows-native-v0.2.0/LocalScreenRecorder-Windows-Native-0.2.0.zip) | [FF ZIP, 43.8 KiB](https://github.com/zhengo/LocalScreenRecorder/releases/download/windows-ff-v0.2.0/LocalScreenRecorder-Windows-FF-0.2.0.zip) |
| Source | [windows-native](https://github.com/zhengo/LocalScreenRecorder/tree/windows-native) | [main](https://github.com/zhengo/LocalScreenRecorder/tree/main) |
| Runtime | Windows Media Foundation with H.264 encoding | Supply an FFmpeg build with libx264 beside the app or on PATH |
| Compress MP4 | One video and optional single AAC track | First video and compatible audio tracks |
| Best for | Simple setup and lower recording memory in our test | Smaller files in our test |

Extract the ZIP and open `本地录屏.exe`. The UI is in Chinese. Both editions use .NET Framework and were tested on Windows 11 x64. The builds are unsigned. Verify the ZIP against the SHA-256 in the [release notes](https://github.com/zhengo/LocalScreenRecorder/releases). The FF download excludes FFmpeg.

**Start** 开始录制 · **Pause** 暂停录制 · **Resume** 继续录制 · **Stop and save** 停止并保存 · **Compress** 一键压缩

Closing the window minimizes to the tray by default. Recording continues. Hover for 250 ms when idle or 900 ms during recording. Use the right-click menu to exit.

![Recording controls](recording.png)

In the development build, the tray uses a gold ring for idle, a red dot for recording and two gold bars for pause. These are actual 32 px tray icons at 200% scaling on Windows 11.

![Idle](tray-idle.png) Idle　 ![Recording](tray-recording.png) Recording　 ![Paused](tray-paused.png) Paused

**Privacy.** No microphone or system audio is captured. Optional shortcut hints are off by default and limited to selected commands during recording. The app skips recognized text fields and unknown focus, and does not store key logs. Pause before sensitive actions. Anything visible on the display can appear in the video.

**CAD test.** Both editions delivered 30 distinct frames per second during pan and zoom in a short 3072 × 1920 DXGI test. Native averaged 8.57% CPU and 326 MiB working set, versus 10.16% and 468 MiB for FF including its encoder process. For 11.47 seconds of footage, Native produced 46.30 MB and FF produced 22.46 MB. Results vary with hardware, drivers and workload.

**Build.** Run `platforms\windows\Build.ps1` from the selected branch using Windows PowerShell. The optional `Test.ps1` uses FFmpeg and FFprobe to create and inspect fixtures. The Native app itself runs without either tool.

[MIT license](../LICENSE) · Third-party software retains its own license.
