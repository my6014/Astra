# Astra 开发进度

> 最后更新：2026-07-24

## 当前阶段：Phase 1（基础）进行中

---

## 已完成 ✅

### Phase 0：项目骨架（已完成）

- [x] **项目结构搭建** — 前后端分离，目录规范
  - `client/` WPF 前端（.NET 8）
  - `server/` FastAPI 后端（Python）
  - `config/` 配置文件
  - `docs/` 文档
  - `scripts/` 启动脚本
- [x] **文档体系** — PRD / Design / API Contract / Progress
- [x] **配置体系**
  - `setting.json`（模板，入库）
  - `setting.local.json`（敏感信息，不入库）
  - `personality.json`（人格配置）
  - 深度合并策略：C# 和 Python 两端一致
- [x] **数据库初始化** — SQLite 5 张表
  - `conversation` / `memory` / `preference` / `event` / `setting`
- [x] **FastAPI 后端骨架**
  - 路由：`/health` `/chat` `/chat/stream` `/tool/execute` `/memory/query`
  - 认证：`X-Auth-Token` 本地 token
  - LLM 客户端：OpenAI 兼容协议（默认 DeepSeek）
  - Tool Manager 雏形（内置 `get_time` / `echo`）
- [x] **WPF 前端骨架**
  - .sln 三项目结构：`Astra.Core` / `Astra.Agent` / `Astra.Hud`
  - MVVM 框架：CommunityToolkit.Mvvm
  - HUD 主窗口：无边框、透明、置顶、可拖动
  - AI 核心动画：旋转 + 扫描 + 脉冲 + 发光
  - 系统监控：CPU / 内存实时进度条
  - AI 状态显示：ONLINE / Server connected / offline

### Phase 1：基础能力（进行中）

- [x] **聊天窗口 UI**（[ChatWindow.xaml](file:///d:/all_projects/Astra/client/Astra.Hud/ChatWindow.xaml)）
  - 独立窗口，点击 CHAT 按钮或核心发光点弹出
  - 科幻风格：青色主题、Consolas 字体、发光效果
  - 对话气泡：YOU 右侧深青，ASTRA 左侧浅青
  - 输入框：多行支持，Enter 发送，Shift+Enter 换行
  - SEND 按钮
- [x] **聊天 ViewModel**（[ChatViewModel.cs](file:///d:/all_projects/Astra/client/Astra.Core/ViewModels/ChatViewModel.cs)）
  - 消息列表管理
  - 发送命令（CanExecute 控制）
  - 流式打字机效果（SSE 接收，逐字更新）
  - 历史消息构建（正确传递上下文）
- [x] **ChatMessage 可观察** — 继承 `ObservableObject`，流式更新自动刷新 UI
- [x] **LLM 真实对话** — DeepSeek `deepseek-chat` 接入验证通过
- [x] **人格系统生效** — `personality.json` 注入 system prompt

---

## 进行中 🔄

无（Phase 1 核心功能已完成，等待用户验收）

---

## 待办 📋

### Phase 1 剩余

- [ ] **对话持久化** — 聊天记录存 SQLite `conversation` 表，启动加载历史
- [ ] **通知系统** — HUD 主动提醒气泡组件
- [ ] **视觉打磨** — 动画更流畅、窗口弹出过渡、加载状态

### Phase 2：智能（计划中）

- [ ] **LangGraph 接入** — Agent 框架升级
- [ ] **Function Calling** — LLM 自动调度工具
- [ ] **工具实现**
  - `open_application` — 打开浏览器 / IDE / 文件
  - `search_file` — 文件搜索
  - `get_system_status` — 系统状态查询
  - `send_notification` — 主动提醒
- [ ] **记忆系统**
  - 短期记忆：对话上下文窗口
  - 长期记忆：偏好自动抽取写入 `preference` 表
  - 事件记忆：历史事件查询
- [ ] **软件控制** — 打开/关闭指定程序
- [ ] **文件助手** — 搜索、打开、分类文件

### Phase 3：生命感（规划）

- [ ] **语音交互** — 输入 + 输出
- [ ] **主动行为** — 基于时间 / 使用状态 / 用户习惯的主动提醒
- [ ] **情绪系统** — AI 根据交互表现情绪变化
- [ ] **视觉感知** — 摄像头 / 屏幕理解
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
| Agent 框架 | LangGraph（计划 Phase 2 接入） | - |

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
| [PRD.md](file:///d:/all_projects/Astra/docs/PRD.md) | 产品需求文档 |
| [Design.md](file:///d:/all_projects/Astra/docs/Design.md) | 系统设计文档 |
| [API_Contract.md](file:///d:/all_projects/Astra/docs/API_Contract.md) | 前后端通信契约 |
| [Progress.md](file:///d:/all_projects/Astra/docs/Progress.md) | 开发进度（本文件） |
| [setting.json](file:///d:/all_projects/Astra/config/setting.json) | 全局配置模板 |
| [setting.local.json](file:///d:/all_projects/Astra/config/setting.local.json) | 本地敏感配置（不入库） |
| [personality.json](file:///d:/all_projects/Astra/config/personality.json) | Astra 人格配置 |
| [HUDWindow.xaml](file:///d:/all_projects/Astra/client/Astra.Hud/HUDWindow.xaml) | HUD 主窗口 |
| [ChatWindow.xaml](file:///d:/all_projects/Astra/client/Astra.Hud/ChatWindow.xaml) | 聊天窗口 |
| [main.py](file:///d:/all_projects/Astra/server/app/main.py) | FastAPI 入口 |
| [llm/client.py](file:///d:/all_projects/Astra/server/app/llm/client.py) | LLM 客户端 |
| [tool_manager.py](file:///d:/all_projects/Astra/server/app/agent/tool_manager.py) | 工具管理器 |
