# Astra 开发进度

> 最后更新：2026-08-09

## 当前阶段：Phase 2.4（稳定化与桌宠化）进行中

> 后续工作的优先级、验收标准和里程碑见 [Improvement_Roadmap.md](Improvement_Roadmap.md)。当前阶段优先提升可靠性、安全性和日常可用性，再扩展语音、多 Agent 等能力。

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
用户消息 → 记忆检索 (RAG) → Planner 判断复杂度
  ├─ 简单任务 → ReAct agentic loop
  │    ├─ Thought: LLM 分析意图
  │    ├─ Action: 并行调用工具 (asyncio.gather)
  │    ├─ Observation: 工具结果回填
  │    ├─ Reflection: 判断是否需要更多工具
  │    └─ Final Answer: 流式输出到客户端
  └─ 复杂任务 → 拆解为 Subtask 计划
       ├─ SubTask 1 (ReAct loop) → 结果
       ├─ SubTask 2 (ReAct loop, 依赖 1) → 结果
       ├─ ...
       └─ 汇总 → Final Answer

后台: LLM 提取记忆 → memory.remember() → 对话持久化

SSE 事件流:
  简单: step_start → step_thought → step_action → step_observation → text → [DONE]
  复杂: plan_created → subtask_start → (ReAct steps...) → subtask_done → ... → plan_complete → text → [DONE]
```

---

## 进行中 🔄

### Phase 2.4：稳定化与桌宠化

- [x] 紧凑桌宠主窗、拖动和边缘吸附
- [x] 系统托盘、显示隐藏和置顶切换
- [x] 桌宠位置与置顶状态持久化
- [x] 桌宠与聊天工作台分离
- [x] 客户端配置目录发现、`snake_case` 深度覆盖、启动校验和原子保存
- [ ] 服务端配置模型与客户端完全对齐
- [x] 客户端 JSONL 结构化日志、崩溃记录和关键状态转换日志
- [ ] 服务端结构化日志、请求 ID 和关键静默异常治理
- [x] 服务端健康自动探测、指数退避重连与状态刷新
- [x] 原生 Windows CPU 与真实物理内存指标
- [x] 客户端单实例控制
- [ ] Python 服务端进程托管
- [x] 客户端稳定性测试：配置、日志、系统指标和健康状态转换
- [ ] 服务端、协议层和完整端到端测试
- [ ] 可信工具协议、权限确认和结果回传

### P1：聊天工作台（第一批）

- [x] 停止当前生成并保留已接收内容
- [x] 重新生成最后一条 Astra 回复
- [x] 流式请求取消，隐藏或关闭聊天窗口时清理在途请求
- [x] SSE 文本按约 30 FPS 合并刷新，降低布局频率
- [x] 消息列表启用回收式 UI 虚拟化与智能跟随滚动
- [x] ReAct 步骤集合变更可即时刷新
- [ ] 编辑历史消息后重发
- [ ] Markdown、代码块、复制和链接处理
- [ ] 会话列表、搜索、重命名和删除
- [ ] 超长消息与大量 ReAct 步骤渲染上限

完整计划见 [Improvement_Roadmap.md](Improvement_Roadmap.md)。

### Phase 2.2：RAG 持久记忆（本次完成）

- [x] **对话持久化** — 每轮对话自动存入 `conversation` 表
- [x] **语义记忆检索** — 中文分词 + token 重叠打分，无需 embedding 模型
- [x] **LLM 记忆提取** — 每轮对话后，LLM 提取用户事实（低 token 消耗）
- [x] **System Prompt 注入** — 相关记忆 + 最近对话自动注入上下文
- [x] **记忆 CRUD** — `remember` / `recall` / `forget` / `recall_all`
- [x] **后台 Fire-and-Forget** — 记忆提取不阻塞用户响应
- [x] **数据库迁移** — 自动为旧数据库添加 `category` 列

### RAG 数据流

```
用户消息 → 关键词分词 → memory.recall(query) → 匹配记忆
         → DB 加载最近对话
         → 注入 system prompt（记忆 + 最近上下文）
         → ReAct Agentic Loop → 最终回答
         → 后台: LLM.extract_memories() → memory.remember()
         → 对话存入 conversation 表
```

---

## 待办 📋

### Phase 2.3：多步 Planner（本次完成）

- [x] **LLM 任务拆解** — `decompose_task()` 判断任务复杂度并拆分为 subtask JSON
- [x] **依赖拓扑排序** — `_topo_sort()` 按依赖关系排列执行顺序
- [x] **多步执行引擎** — `execute_plan()` 逐个子任务调用 ReAct agentic loop
- [x] **上下文传递** — 前置 subtask 结果自动注入到后续 subtask 的 prompt
- [x] **SSE 事件流** — `plan_created` → `subtask_start` → ReAct steps → `subtask_done` → `plan_complete`
- [x] **客户端计划 UI** — WPF 计划面板，显示 overview + 子任务进度（○→◉→✓/✗）
- [x] **智能降级** — 简单任务（问候、时间查询等）自动跳过 Planner，走原有 agentic loop

### Planner 数据流

```
用户: "整理桌面文件、清理临时文件、生成系统报告"
  ↓
LLM.decompose_task() → Plan {
  overview: "整理桌面、清理临时文件、生成系统报告",
  subtasks: [
    {id:"1", desc:"搜索并整理桌面文件", depends:[]},
    {id:"2", desc:"搜索并清理临时文件", depends:[]},
    {id:"3", desc:"生成系统状态报告", depends:["1","2"]}
  ]
}
  ↓
_topo_sort → 1, 2 并行 → 3 (依赖 1,2 完成)
  ↓
每个 subtask 执行 agentic_loop → ReAct Thought/Action/...
  ↓
汇总: ## overview\n✓ subtask1: ...\n✓ subtask2: ...
```

### SSE 新事件

| 事件 | type | 含义 |
|------|------|------|
| `plan_created` | 计划生成 | overview + subtasks 列表 |
| `subtask_start` | 子任务开始 | subtask_id + description |
| `subtask_done` | 子任务完成 | subtask_id + answer + ok |
| `plan_complete` | 计划完成 | overview + summary |

### Phase 2 剩余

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
| Agent 模式 | ReAct + Planner (自研) | - |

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
| [Improvement_Roadmap.md](Improvement_Roadmap.md) | 改进路线图、优先级与验收标准 |
| [setting.json](../config/setting.json) | 全局配置模板 |
| [setting.local.json](../config/setting.local.json) | 本地敏感配置（不入库） |
| [personality.json](../config/personality.json) | Astra 人格配置 |
| [main.py](../server/app/main.py) | FastAPI 入口 + ReAct system prompt + RAG 集成 |
| [client.py](../server/app/llm/client.py) | LLM 客户端 + ReAct agentic loop + Planner + 记忆提取 |
| [tool_manager.py](../server/app/agent/tool_manager.py) | 工具管理器 + schema |
| [planner.py](../server/app/agent/planner.py) | 多步 Planner（任务拆解+依赖排序+进度事件） |
| [memory_manager.py](../server/app/memory/memory_manager.py) | 记忆管理器（对话/记忆/偏好/事件） |
| [database.py](../server/app/db/database.py) | SQLite 初始化 + 迁移 |
| [ChatViewModel.cs](../client/Astra.Core/ViewModels/ChatViewModel.cs) | 聊天 VM + ReAct 步骤处理 |
| [ChatMessage.cs](../client/Astra.Core/Models/ChatMessage.cs) | 消息/步骤/事件模型 |
| [AIServerClient.cs](../client/Astra.Core/Services/AIServerClient.cs) | SSE 解析 + 结构化事件 |
| [ChatWindow.xaml](../client/Astra.Hud/ChatWindow.xaml) | 聊天窗口 + ReAct 步骤 UI |
| [ChatConverters.cs](../client/Astra.Hud/Converters/ChatConverters.cs) | WPF 值转换器 |
