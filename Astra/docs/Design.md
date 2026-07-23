# Astra 系统设计文档（Design Doc）

> 配套文档：[PRD.md](./PRD.md)

---

## 1. 总体架构

```
                 User
                  |
        --------------------
        |                  |
   Voice Interface   Text Interface
                  |
              AI Core
        --------------------
        |        |          |
       LLM    Memory    Planner
                  |
            Tool Manager
     -------------------------
     |          |             |
  System       File       Application
                  |
             Windows OS
```

---

## 2. 技术架构

### 2.1 前端层（HUD）

**职责**：HUD 渲染 / 动画 / 用户交互

**技术栈**：

```
C#
 └ WPF
    └ MVVM
       └ DirectX / WPF Animation
```

### 2.2 AI 服务层

**技术栈**：

```
Python
 └ FastAPI
    └ LLM API
       └ Agent Framework
          └ Memory
```

### 2.3 数据层

**存储**：SQLite `user.db`

**核心表**：

- `conversation` — 对话历史
- `memory` — 长期记忆
- `preference` — 用户偏好
- `event` — 事件日志
- `setting` — 系统设置

---

## 3. 模块设计

### 3.1 HUD 模块

```
HUDWindow
 ├ CoreAnimation      // AI 核心旋转 / 扫描动画
 ├ StatusPanel        // 系统状态展示
 ├ ChatPanel          // 对话窗口
 └ Notification       // 主动提醒气泡
```

### 3.2 AI Core

**职责**：对话 / 意图识别 / 调度

**流程**：

```
User Input
   ↓
LLM 分析
   ↓
判断意图:
   ├ 聊天? → 直接回复
   └ 任务? → 调用工具
   ↓
返回结果
```

### 3.3 Agent Tool 系统

**设计原则**：每个能力作为一个独立工具。

**工具示例**：

```python
open_application()
search_file()
get_system_status()
send_notification()
```

**调用流程**：

```
User: 打开 Chrome

Agent:
  tool = open_application
  args = { app: "chrome" }
```

---

## 4. 人格系统设计

**配置文件**：`personality.json`

```json
{
  "name": "Astra",
  "style": "professional",
  "humor": 0.5,
  "initiative": 0.7
}
```

人格参数影响 LLM 的 system prompt 构造与回复风格。

---

## 5. 记忆系统

**三层结构**：

### 5.1 短期记忆

- 当前聊天上下文
- 等同于 LLM context window

### 5.2 长期记忆

- 用户偏好：喜欢晚上工作 / 喜欢简洁回答

### 5.3 事件记忆

- 历史事件流水
- 例：`2026-07-22 打开 VS Code 完成项目`

---

## 6. UI 设计规范

### 风格关键词

- Cyberpunk
- Holographic
- Minimal

### 主色

| 用途 | 颜色   | 色值     |
| ---- | ------ | -------- |
| 主色 | 蓝青色 | `#00FFFF` |

### 视觉元素

- 圆环
- 网格
- 扫描线
- 波形

---

## 7. 开发路线（Phase 划分）

### Phase 1 — 基础（1-2 周）

- WPF 窗口骨架
- HUD 界面
- AI 文字聊天
- 系统状态监控

### Phase 2 — 智能（2-4 周）

- Agent 工具系统
- 文件操作
- 软件控制
- Memory 系统

### Phase 3 — 生命感（1-2 个月）

- 语音输入 / 输出
- 主动行为
- 情绪系统
- 视觉感知

---

## 8. 后续扩展方向

- 摄像头视觉理解
- 屏幕内容理解
- 自主任务规划
- 多 Agent 协作
- 本地模型部署（脱离云端 API 依赖）
