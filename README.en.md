# Token Pulse

**A Windows desktop overlay for Codex token usage, cache hits, quota windows, and cost estimates.** Read local session logs without an API key. Compare pricing plans against the same requests, or keep the compact bar visible while you work.

[Download v1.4.0 for Windows x64](https://github.com/Z401401/Token-Pulse/releases/download/v1.4.0/Token-Pulse-1.4.0-Windows-x64.zip) · [Release notes and SHA-256](https://github.com/Z401401/Token-Pulse/releases/tag/v1.4.0) · [简体中文](README.md) · [MIT](LICENSE)

<img src="docs/compact-view-wide.png" width="100%" alt="Compact bar showing seven-day usage, cache hit rate, remaining quotas, input and output">

The app interface is in Simplified Chinese. This guide pairs the labels you will see with their English meanings. All screenshots use simulated data.

## Get started

Use Windows 10 or 11 x64 with .NET Framework 4.8. Download the **Windows-x64 ZIP** from Releases and extract the whole folder. The portable build is unsigned. Verify the ZIP against `SHA256SUMS.txt` on the same release page. GitHub's automatic source archives require a build.

- **`Start.cmd`** opens the overlay when the Codex desktop app is in the foreground. Drag a corner to resize, use Ctrl + scroll to zoom, or double-click empty space to collapse it.
- **`Compare.cmd`** opens the standalone usage and pricing window. Select a time range and click a model to isolate its cost.
- **`Outlook.cmd`** opens the reset calendar and bilingual feed. You can also click **重置预测** on the overlay.
- **`Install-Plugin.cmd`** optionally installs the local Codex plugin. Use a Codex CLI with plugin support and keep the extracted directory in place.

## What's new in v1.4.0

<img src="docs/forecast-strip.png" width="100%" alt="Message signal score, combined outlook, global-only forecast, and observation countdown">

Read the four tiles from left to right. The **signal score** describes how the community service interprets a public message. The **combined forecast** includes a global reset or a new banked reset. The **global-only forecast** excludes banked resets. The 24-hour and 48-hour figures are cumulative and should never be added.

The **countdown** follows an explicit deadline when available. If a post gives a clear relative day and Pacific time, Token Pulse can infer the deadline and labels it **按原文换算**. Expiry alone does not confirm a reset.

<img src="docs/calendar-grid.png" width="100%" alt="Two-month reset calendar with verified global dates, the last reset, and banked events">

Calendar dates use UTC. Other times, including the latest global reset and historical peak window, use your computer's time zone. Green marks global resets, orange marks the most recent one, and blue outlines mark banked events.

<img src="docs/tibo-feed.png" width="100%" alt="Posts and replies with Chinese translations and English originals">

Switch between **Tibo 帖子** (posts), **回复** (replies), **全部动态** (combined feed), and **公告与线索** (announcements and clues). Chinese translations come from the source when available. Check the original post before relying on dates or phrasing.

## Understand usage and costs

<img src="docs/model-comparison-140.png" width="100%" alt="Two pricing plans compared using identical example usage, with safety review requests listed separately">

- **主用量** adds input and output once. Cached input is already part of input. **输入命中率** divides cached reads by total input. **输出占比** is the output share of total tokens.
- **自动安全审核** lists `codex-auto-review` separately. Those requests are excluded from main usage, charts, cache rates, and cost estimates.
- **基础估价** uses the recorded counts. When cache writes are zero or missing, the range compares charging uncached input at ordinary and write rates, request by request. **保守估价** sums the higher results. Missing prices prevent a complete comparison. Estimates exclude tools, images, taxes, and plan credits.

## Privacy and limitations

Logs are read from `sessions` and `archived_sessions` in `CODEX_HOME` or `%USERPROFILE%\.codex`. Accounts sharing one directory are combined. Cloud work without a local record is absent from token totals. Personal quota cards use the last local account snapshot.

Public price and model updates run every six hours by default. Community forecasts and posts come from [codex-reset.com](https://codex-reset.com/). These public requests do not include your chat, token counts, or credentials. To stop automatic requests, select **仅手动** for pricing and **暂停** for reset updates. If you query the optional plugin in Codex, the result becomes part of that conversation.

## Build and contribute

Run these commands from the project root in Windows PowerShell.

```powershell
.\tests\Run-Tests.ps1
.\build.ps1
.\Compare.cmd
```

If Token Pulse helps you understand your usage, a **Star** makes the project easier to find again. [Report an issue](https://github.com/Z401401/Token-Pulse/issues) with your Windows version, app version, and steps to reproduce. Please remove personal data from screenshots.

Independent community project. Not affiliated with OpenAI. [Third-party notices](THIRD_PARTY_NOTICES.md).
