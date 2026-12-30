# 寸眸决策记录

[项目规则](../AGENTS.md) · [功能需求](FEATURES.md) · [Bug](BUGS.md) · [版本](https://github.com/zhengo/LocalScreenRecorder/releases)

## D-001 两种 Windows 实现共用正式发行页

| 项目 | 记录 |
|---|---|
| 选定方案 | 从 Windows 0.2.1 起，同一正式发行页提供原生版和 FF 版两个独立 ZIP，以及按文件名对应的 SHA256SUMS.txt。 |
| 依据 | 统一下载入口便于按运行环境选择版本。见 [0.2.1 发行说明与源码提交](https://github.com/zhengo/LocalScreenRecorder/releases/tag/windows-v0.2.1)。 |
| 未采用方案 | 分别把两个预览发行页作为主要下载入口。这样用户进入单个发行页时看不到另一种实现的便携包。 |
| 约束 | 保留旧版本与历史下载。原生版和 FF 版分别标明源码提交、依赖及验收结果，FF 版由用户自行准备 FFmpeg。发行格式、标签、包名或路径变更前与品牌方同步，核对下载链接和校验清单。 |
