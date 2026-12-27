# Token Pulse

**Windows 上的 Codex 用量看板。** 在悬浮窗里看今天用了多少 Token、缓存命中了多少，以及 5 小时和每周额度何时恢复。打开「模型与比价」，可以用同一批请求比较不同价表下的费用。

[**下载 Windows x64 便携版**](https://github.com/Z401401/Token-Pulse/releases/download/v1.3.4/Token-Pulse-1.3.4-Windows-x64.zip) · [版本与校验文件](https://github.com/Z401401/Token-Pulse/releases/latest) · [使用说明](使用说明.txt) · [MIT 许可证](LICENSE)

<p align="center">
  <img src="docs/mini.png" width="400" alt="Token Pulse 迷你模式，展示近七天用量、命中率和可用额度">
</p>

## 快速开始

需要 Windows 10 或 11 x64、.NET Framework 4.8 和本机 Codex 会话记录。程序未做数字签名。请从本仓库的 Releases 获取便携包，完整解压后再运行。GitHub 自动生成的源码包需要自行编译。

| 想做什么 | 如何打开 |
| --- | --- |
| 看悬浮窗 | 双击 `Start.cmd`，切回 Codex 桌面端。切到其他应用时自动隐藏。 |
| 看用量明细与价格 | 双击 `Compare.cmd`，也可以从悬浮窗点击「模型与比价」。 |
| 在对话中查询 | 可选。使用支持插件的 Codex CLI，双击 `Install-Plugin.cmd`，新开对话后输入「查看本周用量，单列自动审核」。请保留解压目录。 |

拖动空白处移动窗口，拖动边角调整大小。按住 **Ctrl** 滚动鼠标可等比缩放，双击空白处切换迷你模式。更多设置、升级和卸载步骤见[使用说明](使用说明.txt)。

## 看板与比价

下图由程序使用模拟数据渲染。点击图片可查看大图。

<table>
<tr>
<td width="28%" valign="top"><img src="docs/panel.png" alt="悬浮窗，显示输入、输出、缓存命中率、用量趋势和额度"></td>
<td width="72%" valign="top"><img src="docs/compare.png" alt="独立比价窗口，显示各模型用量、价格区间和自动审核明细"><br><br>
<b>趋势</b>　选择今日、本周、近 7 天、全部或最近一次。点击图表标题展开，悬停查看分时明细。<br><br>
<b>价格</b>　比较公开价、手填单价或不同倍率。支持人民币折算和按请求计算的长上下文阶梯价。<br><br>
<b>审核</b>　自动安全审核单独列出，主用量、趋势、命中率和估价均排除这部分请求。
</td>
</tr>
</table>

### 如何理解数字

- **输入命中率**等于缓存读取量除以输入量。总量为输入加输出，缓存读取已包含在输入中。没有正数写入记录时隐藏缓存写入栏。未提供输出缓存命中数时，界面显示输出占总量的比例。
- **价格区间**反映缓存写入量的不确定性。写入量为零或缺失时，对每次请求的未命中输入分别按普通输入价和写入价计算，逐次取低值和高值后汇总。缺价时只显示已覆盖部分。估价仅供比较，实际扣费以服务商账单为准。
- **统计范围**取决于本机日志。同一日志目录下的多个项目与账号合并统计，未同步的云端明细不计入本地 Token。额度来自最近一次账号快照，切换账号后可能暂时显示旧数据。社区重置预测不能确认个人额度已经恢复。

## 本地数据与网络

Token Pulse 在本机读取 `CODEX_HOME` 或 `%USERPROFILE%\.codex` 中的 `sessions` 和 `archived_sessions`。设置及缓存位于 `%LOCALAPPDATA%\TokenPulse`。独立程序无需输入 API 密钥。使用 Codex 对话查询时，查询结果会进入当前对话。

运行期间，程序默认每 6 小时检查公开模型目录和价格。重置动态另行访问 codex-reset.com。程序请求公开数据时不上传会话内容、账号凭据或本机用量。若希望停止自动请求，在比价窗口把「自动更新」改为「仅手动」，并单独暂停预测与公告。外部服务与随包数据来源见[第三方说明](THIRD_PARTY_NOTICES.md)。

## 从源码构建

在 Windows PowerShell 中进入仓库根目录。使用系统 .NET Framework 的 C# 编译器，无需 NuGet 依赖。

```powershell
.\tests\Run-Tests.ps1
.\build.ps1
.\Compare.cmd
```

编译产物位于 `plugins\token-pulse\TokenPulse.exe`。如只需读取本地统计，可执行以下命令。

```powershell
$data = (& '.\plugins\token-pulse\TokenPulse.exe' --json | Out-String) | ConvertFrom-Json
$data.today
$data.auto_review.today
$data.comparison.today
```

## 反馈与许可

[提交问题](https://github.com/Z401401/Token-Pulse/issues)时请注明系统版本、插件版本和复现步骤。请勿附上原始会话日志、密钥或含账号信息的截图。

Token Pulse 是独立社区项目，与 OpenAI 无隶属关系。项目代码使用 [MIT 许可证](LICENSE)。
