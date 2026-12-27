# 更新日志

[返回项目首页](README.md) · [所有正式版本](https://github.com/Z401401/Token-Pulse/releases) · [English](README.en.md)

## v1.4.0 · 2026 年 12 月 27 日

**重置日历、消息评分与 Tibo 双语动态**

[下载 Windows x64 便携包](https://github.com/Z401401/Token-Pulse/releases/download/v1.4.0/Token-Pulse-1.4.0-Windows-x64.zip) · [查看 Release 与 SHA-256 校验文件](https://github.com/Z401401/Token-Pulse/releases/tag/v1.4.0) · [对比 v1.3.4 的代码](https://github.com/Z401401/Token-Pulse/compare/v1.3.4...v1.4.0)

从 v1.3.4 升级后，原来的纯全员预测仍在。新增的综合预测包含重置券，消息评分单独显示。三者采用不同的计算口径，数字可以不同。

<a href="docs/forecast-strip.png"><img src="docs/forecast-strip.png" width="100%" alt="v1.4.0 预测摘要，使用模拟数据"></a>

### 七项更新

| 功能 | 用法 |
| --- | --- |
| 01　消息信号评分 | 查看社区对公开消息的评分。当「信号原文」可用时，点开核对发布时间和原文。 |
| 02　综合预测 | 对照未来 24 和 48 小时内的两组累计概率。综合预测包含全员重置或新增重置券，纯全员预测只统计全员重置。 |
| 03　观察窗口倒计时 | 按秒更新。优先采用来源给出的截止时间。原文明确写出今天或明天及太平洋时间时，可按发帖日期推算并标注来源。时间含糊时不启动倒计时。 |
| 04　上一次全员重置 | 直接查看最近一次全员重置的本地日期和时间，个人额度仍按账号快照显示。 |
| 05　双月历史日历 | 逐月翻阅，悬停查摘要。绿色标记全员重置，橙色标记最近一次，蓝色边框标记重置券。 |
| 06　历史高峰 | 以本机时区显示综合模型统计的历史集中时段。它只能帮助回顾过去。 |
| 07　Tibo 双语动态 | 切换帖子、回复、全部动态和公告。合并重复内容，优先并列显示来源提供的中文机译与原文。没有译文时保留原文。 |

<a href="docs/outlook-140.png"><img src="docs/outlook-140.png" width="100%" alt="重置日历完整窗口，图中时间、概率和消息均为模拟数据"></a>

### 从旧版升级

1. 退出旧版悬浮窗和独立窗口，备份原程序目录。
2. 将 Windows x64 便携包完整解压到原目录。保留 `%LOCALAPPDATA%\TokenPulse` 下的个人设置。
3. 双击 **`Outlook.cmd`** 打开新窗口，或用 `Start.cmd` 启动悬浮窗。使用可选 Codex 插件的用户请在原目录重新运行 `Install-Plugin.cmd`，再开一个新对话。

**网络与时间。** 预测、日历和动态来自独立社区 [codex-reset.com](https://codex-reset.com/)。可在「模型与比价」点击「暂停」停止同步。过期的预测会隐藏，旧动态会标注缓存。日历按 UTC 标记，其他时间按本机时区显示。观察时间结束后仍需核实是否发生重置。

**命令行。** 新增 `--outlook`。原有 `--forecast` 的顶层概率仍代表纯全员重置。新增字段包括 `combined`、`signal_score_percent`、`observation_deadline_local`、`remaining_seconds`、`calendar_utc` 和 `tibo`。缺少可用数据时，不要将空值当成零。

## v1.3.4 · 2026 年 12 月 27 日

**首次公开发布。** [查看该版本](https://github.com/Z401401/Token-Pulse/releases/tag/v1.3.4)

- 可拖动、缩放、折叠的 Windows 悬浮窗，显示 5 小时与每周额度、恢复时间、输入、输出和缓存命中率。
- 支持按时段查看曲线和柱形图、按模型比价、手填单价和人民币折算。
- 自动安全审核独立展示。主用量、命中率、趋势图和价格估算排除审核记录。
