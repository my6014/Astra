# Astra 通信契约（C# ↔ Python）

> 基础地址：`http://127.0.0.1:23333`
> 认证：Header `X-Auth-Token: <token>`
> 编码：UTF-8 / JSON

---

## 1. 健康检查

```
GET /health
```

**响应**：

```json
{ "status": "ok", "service": "astra-ai-server" }
```

---

## 2. 对话（同步）

```
POST /chat
Content-Type: application/json
```

**请求体**：

```json
{
  "message": "你好",
  "history": [
    { "role": "user", "content": "之前说的事" },
    { "role": "assistant", "content": "好的" }
  ]
}
```

**响应**：

```json
{
  "reply": "你好，我是 Astra。",
  "tool_name": null,
  "tool_args": null
}
```

| 字段      | 类型   | 说明                                   |
| --------- | ------ | -------------------------------------- |
| reply     | string | AI 回复文本                             |
| tool_name | string | 调用的工具名（可选）                    |
| tool_args | object | 工具参数（可选）                        |

---

## 3. 对话（流式 / SSE）

```
POST /chat/stream
Content-Type: application/json
Accept: text/event-stream
```

**请求体**：同 `/chat`

**响应**：SSE 流，每行 `data: <token>`，结束行 `data: [DONE]`

```
data: 你

data: 好

data: [DONE]
```

---

## 4. 工具执行

```
POST /tool/execute
Content-Type: application/json
```

**请求体**：

```json
{
  "tool": "open_application",
  "args": { "app": "chrome" }
}
```

**响应**：

```json
{
  "tool": "open_application",
  "result": { "ok": true, "message": "opened chrome" }
}
```

---

## 5. 记忆查询

```
GET /memory/query?keyword=工作
```

**响应**：

```json
{
  "keyword": "工作",
  "results": [
    {
      "id": 1,
      "type": "preference",
      "content": "喜欢晚上工作",
      "created_at": "2026-07-22T20:00:00"
    }
  ]
}
```

---

## 6. 错误响应

```json
{ "detail": "unauthorized" }
```

HTTP 状态码：
- 401 — 认证失败
- 400 — 请求参数错误
- 500 — 服务端错误

---

## 7. 内置工具列表（阶段 0 占位）

| 工具名      | 说明              | 参数        |
| ----------- | ----------------- | ----------- |
| `echo`      | 回显（测试用）    | `message`   |
| `get_time`  | 获取当前时间      | —           |

更多工具（open_application / search_file 等）将在阶段 3 实现并通过 C# 侧执行。
