# Astra — JARVIS Desktop AI Assistant

> 一个 Windows 桌面 AI 智能助手，科幻风格 HUD 界面 + 记忆系统 + ReAct Agent + 多步 Planner。

**Astra** 将 LLM 推理、系统控制、持久记忆和虚拟人格融合为一个 JARVIS 式的桌面伙伴。

---

## 核心特性

| 模块 | 说明 |
|------|------|
| **科幻 HUD** | WPF 赛博朋克风格悬浮窗，旋转核心动画、扫描线、脉冲光环 |
| **智能对话** | 基于 DeepSeek LLM 的多轮对话，支持流式 SSE 响应 |
| **ReAct Agent** | Thought → Action → Observation → Reflection 思考-行动循环，并行工具执行 |
| **多步 Planner** | LLM 自动拆解复杂任务为子任务，拓扑排序依赖，逐步执行 |
| **持久记忆** | 语义检索 + 中文分词，LLM 自动提取记忆，fire-and-forget 后台写入 |
| **系统监控** | 实时 CPU / 内存 / GPU / 电池 / 网络监控 |
| **工具执行** | 客户端 + 服务端双端工具（打开应用、文件搜索、计算、时间等） |
| **虚拟人格** | 可配置人格参数（专业度、幽默、好奇心、主动性），上下线问候语 |

---

## 架构

```
┌─────────────────────────────────────────────┐
│               WPF 前端 (.NET 8)              │
│  HUDWindow (HUD)  +  ChatWindow (对话)       │
│  MVVM: ChatViewModel + MainViewModel         │
│  SSE 流式渲染: ReAct 步骤 + Plan 进度        │
│  客户端工具: open_application / file_search  │
└──────────────────┬──────────────────────────┘
                   │ HTTP + SSE (X-Auth-Token)
┌──────────────────▼──────────────────────────┐
│           FastAPI 后端 (Python 3.11)         │
│  /chat  /chat/stream  /tool/execute          │
│  /memory/query  /health                      │
│                                               │
│  ┌──────────┐ ┌──────────┐ ┌─────────────┐  │
│  │ Planner  │ │ReAct Loop│ │Memory Mgr   │  │
│  │ 任务拆解 │ │ 思考-行动 │ │ 对话+语义检索│  │
│  │ 拓扑排序 │ │ 并行工具 │ │ 记忆提取     │  │
│  └──────────┘ └──────────┘ └─────────────┘  │
│                                               │
│  LLM Client (DeepSeek)  ·  Tool Manager      │
└──────────────────┬──────────────────────────┘
                   │
┌──────────────────▼──────────────────────────┐
│              SQLite (user.db)                 │
│  conversation | memory | preference          │
│  event        | setting                      │
└─────────────────────────────────────────────┘
```

---

## 技术栈

| 层 | 技术 |
|----|------|
| **前端** | .NET 8 / WPF / CommunityToolkit.Mvvm |
| **后端** | Python 3.11 / FastAPI / Uvicorn / httpx |
| **AI** | DeepSeek (deepseek-chat) / OpenAI 兼容 API |
| **存储** | SQLite |
| **通信** | HTTP REST + SSE (Server-Sent Events) |

---

## 快速开始

### 环境要求

- **Python** 3.11+
- **.NET SDK** 8.0
- **Windows** 10/11（WPF 依赖）

### 1. 配置 LLM API Key

在 `config/setting.json` 中已有默认配置，再创建 `config/setting.local.json`（不入 Git）：

```json
{
  "llm": {
    "apiKey": "sk-your-deepseek-api-key"
  }
}
```

也可覆盖其他配置（服务器端口、监控间隔等），详见 `config/setting.json`。

### 2. 启动后端

```bash
scripts\start-server.bat
```

此脚本会自动：创建 venv → 安装依赖 → 启动 FastAPI（http://127.0.0.1:23333）

也可以手动启动：

```bash
cd server
python -m venv venv
venv\Scripts\activate
pip install -r requirements.txt
uvicorn app.main:app --host 127.0.0.1 --port 23333 --reload
```

### 3. 启动前端

```bash
scripts\start-client.bat
```

此脚本会自动 `dotnet build` Release 模式并启动 HUD 窗口。

也可以手动：

```bash
cd client
dotnet build -c Release
.\Astra.Hud\bin\Release\net8.0-windows\Astra.Hud.exe
```

### 4. 使用

- HUD 窗口会出现在屏幕中央，显示系统状态
- 点击 **CHAT** 按钮打开对话窗口
- 输入消息与 Astra 对话

---

## 项目结构

```
Astra/
├── config/                     # 配置文件
│   ├── setting.json            #   默认配置
│   ├── setting.local.json      #   本地覆盖（API Key 等，不入 Git）
│   └── personality.json        #   虚拟人格参数
├── scripts/                    # 启动脚本
│   ├── start-server.bat
│   └── start-client.bat
├── server/                     # Python 后端
│   ├── requirements.txt
│   └── app/
│       ├── main.py             #   FastAPI 入口 + System Prompt
│       ├── config.py           #   配置加载
│       ├── agent/
│       │   ├── planner.py      #   多步任务 Planner
│       │   └── tool_manager.py #   工具管理器
│       ├── db/
│       │   └── database.py     #   SQLite 初始化 + 迁移
│       ├── llm/
│       │   └── client.py       #   LLM 客户端 + ReAct + Planner
│       └── memory/
│           └── memory_manager.py # 记忆管理器（语义检索 + CRUD）
├── client/                     # .NET WPF 前端
│   ├── Astra.sln
│   ├── Astra.Core/             #   核心 MVVM
│   │   ├── Models/             #     数据模型
│   │   ├── ViewModels/         #     视图模型
│   │   └── Services/           #     服务（HTTP 客户端 + 配置）
│   ├── Astra.Hud/              #   HUD 界面
│   │   ├── HUDWindow.xaml      #     主悬浮窗
│   │   ├── ChatWindow.xaml     #     对话窗口
│   │   └── Converters/         #     WPF 转换器
│   └── Astra.Agent/            #   客户端工具
│       ├── Tools/              #     应用控制
│       ├── FileTools/          #     文件搜索
│       └── SystemMonitor/      #     系统监控
└── docs/                       # 文档
    ├── PRD.md                  #   产品需求文档
    ├── Design.md               #   系统设计文档
    ├── API_Contract.md         #   API 契约
    ├── Progress.md             #   开发进度
    └── Improvement_Roadmap.md  #   改进路线图与质量目标
```

---

## API 端点

| 端点 | 方法 | 说明 |
|------|------|------|
| `/health` | GET | 健康检查 |
| `/chat` | POST | 同步对话 |
| `/chat/stream` | POST | SSE 流式对话（含 Plan + ReAct 事件） |
| `/tool/execute` | POST | 服务端工具执行 |
| `/memory/query` | GET | 记忆关键词查询 |

认证：Header `X-Auth-Token`，默认值 `astra-local`

---

## SSE 事件类型

| 事件 | 说明 |
|------|------|
| `plan_created` | 复杂任务被拆解为子任务计划 |
| `subtask_start` | 某个子任务开始执行 |
| `step_start` | ReAct 思考步骤开始 |
| `step_thought` | AI 的思考过程 |
| `step_action` | 工具调用 |
| `step_observation` | 工具执行结果 |
| `subtask_done` | 子任务完成（含成功/失败状态） |
| `plan_complete` | 全部子任务完成 |
| `text` | 流式文本块 |
| `done` | 对话结束 |

---

## 开发进度

| 阶段 | 状态 | 内容 |
|------|------|------|
| Phase 0 | ✅ | 项目骨架、文档、配置、数据库 |
| Phase 1 | ✅ | 聊天 UI、LLM 对话、人格系统 |
| Phase 2.0 | ✅ | Function Calling、双端工具、SSE |
| Phase 2.1 | ✅ | ReAct Agent、并行工具执行 |
| Phase 2.2 | ✅ | RAG 持久记忆、语义检索 |
| Phase 2.3 | ✅ | 多步 Planner、任务拆解+拓扑排序 |
| Phase 2.x | 🔲 | Semantic Kernel 评估、通知系统 |
| Phase 3 | 🔲 | 语音交互、情绪系统、多 Agent 协作 |

详见 `docs/Progress.md` 和 `docs/Improvement_Roadmap.md`。

---

## License

MIT
