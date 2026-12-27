# 第三方数据与许可

MIT 许可证适用于 Token Pulse 项目代码。下列公开数据来自各自的上游项目，随包保留上游许可文本。

| 随包文件 | 来源与处理 | 上游许可 |
| --- | --- | --- |
| `starter-prices.json` | 从 [LiteLLM 公开价表](https://github.com/BerriAI/litellm/blob/main/model_prices_and_context_window.json) 提取模型标识与计价字段，转换为插件价表格式。 | [LiteLLM 许可](licenses/litellm-LICENSE)，Copyright (c) 2023 Berri AI |
| `starter-models.json` | 从 [Codex 模型清单](https://github.com/openai/codex/blob/main/codex-rs/models-manager/models.json) 提取型号，转换为启动快照。 | [Apache-2.0](licenses/codex-LICENSE) · [NOTICE](licenses/codex-NOTICE) |
| `starter-models.json` | 从 [OpenAI Python SDK](https://github.com/openai/openai-python/tree/main/src/openai/types/shared) 中的 Chat 和 Responses 模型类型提取型号，合并为启动快照。 | [Apache-2.0](licenses/openai-python-LICENSE) |

运行时可访问 [OpenRouter 公开模型数据](https://openrouter.ai/api/v1/models) 或用户指定的公开价表。全员重置预测和动态来自 [codex-reset.com](https://codex-reset.com/)。这些在线服务独立运营，返回内容由各自来源负责。

本项目没有打包用户账号、会话日志、个人站点配置或预测缓存。文档预览中的数字和站点为模拟数据。
