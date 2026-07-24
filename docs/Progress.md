# Astra 开发进度

> 最后更新：2026-07-24

## 当前阶段：Phase 2（智能）进行中

---

## 已完成 ✅

### Phase 0：项目骨架

- [x] **项目结构搭建** — 前后端分离，目录规范
- [x] **文档体系** — PRD / Design / API Contract / Progress
- [x] **配置体系** — setting.json + setting.local.json + personality.json
- [x] **数据库初始化** — SQLite 5 张表
- [x] **FastAPI 后端骨架** — 路由 / 认证 / LLM 客户端
- [x] **WPF 前端骨架** — MVVM + HUD + 系统监控

### Phase 1：基础能力

- [x] **聊天窗口 UI** — 独立窗口，科幻风格，Enter 发送
- [x] **ChatViewModel** — MVVM 消息管理，SSE 流式打字机效果
- [x] **LLM 真实对话** — DeepSeek deepseek-chat 接入
- [x] **人格系统** — personality.json → system prompt

### Phase 2.0：LLM 工具调用链

- [x] **Function Calling 基础** — DeepSeek tool calling 接入
  - `llm/client.py` — `chat_with_tools()` + `agentic_loop()`
  - 工具 schema 以 OpenAI 兼容格式传递
- [x] **服务端工具** — `get_time`, `calculate`, `open_application`
- [x] **客户端-服务端工具桥** — `[CLIENT_ACTION]` 协议，客户端执行 open_application
- [x] **结构化 SSE** — `StreamEvent` discriminated union（Text / StepStart / StepAction 等）

### Phase 2.1：ReAct 智能 Agent（本次完成）

- [x] **ReAct 思考链** — Thought → Action → Observation → Reflection
  - `agentic_loop` 捕获每轮 LLM 的「思考」文本
  - 每轮 step 包含：thought, actions, observations
- [x] **并行工具执行** — `asyncio.gather` 同时执行多个独立工具
- [x] **工具失败恢复** — 失败时注入 guidance prompt，引导 LLM 尝试替代方案
- [x] **System Prompt 升级** — ReAct 指令 + few-shot 示例 + 工具使用规则
- [x] **客户端 ReAct UI** — 聊天窗口显示思考步骤（[Thinking] → [Action] → [Result]）
  - `ReActStepInfo` / `ReActActionItem` 模型
  - `BoolToVisibilityConverter` / `StringToVisibilityConverter`
  - 思考步骤折叠在 ASTRA 气泡内，青色暗色区分
- [x] **新增工具**
  - `search_files` — 文件搜索（服务端通配符匹配）
  - `get_system_info` — 系统信息（OS / 磁盘 / Python 版本）
- [x] **流式优化** — agentic loop 结束后直接流式输出 final_answer（无需额外 API 调用）

### 当前工具清单

| 工具 | 执行位置 | 用途 |
|------|----------|------|
| `get_time` | 服务端 | 当前日期时间 |
| `calculate` | 服务端 | 安全数学计算 |
| `search_files` | 服务端 | 文件搜索 |
| `get_system_info` | 服务端 | 系统信息 |
| `open_application` | 客户端 | 打开桌面应用 |

### 架构亮点

```
用户消息 → ReAct Agentic Loop (server)
  ├─ Thought: LLM 分析意图
  ├─ Action: 并行调用工具 (asyncio.gather)
  ├─ Observation: 工具结果回填
  ├─ Reflection: 判断是否需要更多工具
  └─ Final Answer: 流式输出到客户端

SSE 事件流:
  step_start → step_thought → step_action → step_observation → ... → text chunks → [DONE]
```

---

## 进行中 🔄

无

---

## 待办 📋

### Phase 2 剩余

- [ ] **RAG 记忆检索** — 对话前从 SQLite `memory` 表检索相关历史
- [ ] **对话持久化** — 聊天记录存 `conversation` 表
- [ ] **多步 Planner** — 复杂任务自动拆解子任务
- [ ] **Semantic Kernel 评估** — 调研 Microsoft SK 替换现有 Agent 层
- [ ] **通知系统** — HUD 主动提醒气泡
- [ ] **视觉打磨** — 动画过渡、加载状态、弹出效果

### Phase 3：生命感（规划）

- [ ] **语音交互** — 输入 + 输出
- [ ] **主动行为** — 基于时间/习惯的主动提醒
- [ ] **情绪系统** — AI 根据交互表现情绪变化
- [ ] **视觉感知** — 摄像头/屏幕理解
- [ ] **自主规划** — 多步任务自动拆解
- [ ] **多 Agent 协作**

---

## 技术栈

| 层 | 技术 | 版本 |
|----|------|------|
| 前端 | WPF + .NET | 8.0 |
| MVVM | CommunityToolkit.Mvvm | 8.2.2 |
| 后端 | FastAPI + Python | 3.11+ |
| LLM | DeepSeek (OpenAI 兼容) | deepseek-chat |
| 数据库 | SQLite | 原生 sqlite3 |
| Agent 模式 | ReAct (自研) | - |

---

## 启动方式

```bat
:: 启动后端
scripts\start-server.bat

:: 启动前端（需要 .NET 8 SDK）
dotnet run --project client\Astra.Hud\Astra.Hud.csproj
```

---

## 关键文件索引

| 文件 | 说明 |
|------|------|
| [PRD.md](PRD.md) | 产品需求文档 |
| [Design.md](Design.md) | 系统设计文档 |
| [API_Contract.md](API_Contract.md) | 前后端通信契约 |
| [Progress.md](Progress.md) | 开发进度（本文件） |
| [setting.json](../config/setting.json) | 全局配置模板 |
| [setting.local.json](../config/setting.local.json) | 本地敏感配置（不入库） |
| [personality.json](../config/personality.json) | Astra 人格配置 |
| [main.py](../server/app/main.py) | FastAPI 入口 + ReAct system prompt |
| [client.py](../server/app/llm/client.py) | LLM 客户端 + ReAct agentic loop |
| [tool_manager.py](../server/app/agent/tool_manager.py) | 工具管理器 + schema |
| [ChatViewModel.cs](../client/Astra.Core/ViewModels/ChatViewModel.cs) | 聊天 VM + ReAct 步骤处理 |
| [ChatMessage.cs](../client/Astra.Core/Models/ChatMessage.cs) | 消息/步骤/事件模型 |
| [AIServerClient.cs](../client/Astra.Core/Services/AIServerClient.cs) | SSE 解析 + 结构化事件 |
| [ChatWindow.xaml](../client/Astra.Hud/ChatWindow.xaml) | 聊天窗口 + ReAct 步骤 UI |
| [ChatConverters.cs](../client/Astra.Hud/Converters/ChatConverters.cs) | WPF 值转换器 |
