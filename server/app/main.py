from fastapi import FastAPI, HTTPException, Header
from fastapi.responses import StreamingResponse
from pydantic import BaseModel
from typing import Optional, List, Dict, Any, AsyncIterable

from app.config import load_settings, load_personality
from app.db.database import init_db
from app.llm.client import LLMClient
from app.agent.tool_manager import ToolManager, get_tool_schemas
from app.memory.memory_manager import MemoryManager

settings = load_settings()
personality = load_personality()

app = FastAPI(title="Astra AI Server", version="0.1.0")

llm = LLMClient(settings.get("llm", {}))
tools = ToolManager()
memory = MemoryManager()


class ChatMessage(BaseModel):
    role: str
    content: str


class ChatRequest(BaseModel):
    message: str
    history: List[ChatMessage] = []


class ChatResponse(BaseModel):
    reply: str
    tool_name: Optional[str] = None
    tool_args: Optional[Dict[str, Any]] = None


def _verify_token(x_auth_token: str | None = Header(None)) -> None:
    expected = settings.get("server", {}).get("auth_token", "")
    if expected and x_auth_token != expected:
        raise HTTPException(status_code=401, detail="unauthorized")


@app.on_event("startup")
async def on_startup() -> None:
    init_db()


@app.get("/health")
async def health(x_auth_token: str | None = Header(None)) -> dict:
    _verify_token(x_auth_token)
    return {"status": "ok", "service": "astra-ai-server"}


@app.post("/chat", response_model=ChatResponse)
async def chat(req: ChatRequest, x_auth_token: str | None = Header(None)) -> ChatResponse:
    _verify_token(x_auth_token)

    history = [{"role": m.role, "content": m.content} for m in req.history]
    history.append({"role": "user", "content": req.message})

    system_prompt = _build_system_prompt()
    messages = [{"role": "system", "content": system_prompt}] + history

    # Run ReAct agentic loop
    final_answer, steps = await llm.agentic_loop(
        messages, get_tool_schemas(), _execute_server_tool
    )

    tool_name = None
    tool_args = None
    if steps:
        last_step = steps[-1]
        if last_step["actions"]:
            tool_name = last_step["actions"][-1]["tool"]
            tool_args = last_step["actions"][-1]["args"]

    return ChatResponse(reply=final_answer, tool_name=tool_name, tool_args=tool_args)


@app.post("/chat/stream")
async def chat_stream(req: ChatRequest, x_auth_token: str | None = Header(None)) -> StreamingResponse:
    _verify_token(x_auth_token)

    history = [{"role": m.role, "content": m.content} for m in req.history]
    history.append({"role": "user", "content": req.message})

    system_prompt = _build_system_prompt()
    messages = [{"role": "system", "content": system_prompt}] + history

    tool_schemas = get_tool_schemas()

    import json

    async def gen() -> AsyncIterable[str]:
        # ReAct agentic loop (non-streaming)
        final_answer, steps = await llm.agentic_loop(
            messages, tool_schemas, _execute_server_tool
        )

        # Stream each ReAct step as structured SSE events
        for step in steps:
            yield f"data: {json.dumps({'type':'step_start','turn':step['turn']}, ensure_ascii=False)}\n\n"
            if step.get("thought"):
                yield f"data: {json.dumps({'type':'step_thought','text':step['thought']}, ensure_ascii=False)}\n\n"
            for action in step["actions"]:
                yield f"data: {json.dumps({'type':'step_action','tool':action['tool'],'args':action['args']}, ensure_ascii=False)}\n\n"
            for obs in step["observations"]:
                yield f"data: {json.dumps({'type':'step_observation','result':obs}, ensure_ascii=False)}\n\n"

        # Stream final answer word-by-word for typewriter effect
        for word in final_answer.split():
            yield f"data: {word} \n\n"
        yield "data: [DONE]\n\n"

    return StreamingResponse(gen(), media_type="text/event-stream")


@app.post("/tool/execute")
async def execute_tool(
    req: dict, x_auth_token: str | None = Header(None)
) -> dict:
    _verify_token(x_auth_token)
    tool_name = req.get("tool", "")
    args = req.get("args", {})
    result = tools.execute(tool_name, args)
    return {"tool": tool_name, "result": result}


@app.get("/memory/query")
async def query_memory(
    keyword: str, x_auth_token: str | None = Header(None)
) -> dict:
    _verify_token(x_auth_token)
    results = memory.search(keyword)
    return {"keyword": keyword, "results": results}


def _execute_server_tool(tool_name: str, args: dict[str, Any]) -> dict[str, Any]:
    """Server-side tool executor used in the agentic loop."""
    return tools.execute(tool_name, args)


def _build_system_prompt() -> str:
    name = personality.get("name", "Astra")
    style = personality.get("style", "professional")
    return f"""You are {name}, a powerful AI desktop assistant. You operate using the **ReAct** pattern (Reasoning + Acting).

## Workflow
1. **Thought**: Analyze the user's intent. What tools (if any) are needed?
2. **Action**: Call tool(s) with correct parameters. You may call multiple independent tools in one response.
3. **Observation**: Review tool output. Do you need more information?
4. **Reflection**: Decide whether to act again or deliver the final answer.
5. **Final Answer**: Only after tools have provided the necessary data, respond concisely.

## Available Tools
- `get_time` — Get current date/time and weekday.
- `calculate` — Evaluate a math expression. ALWAYS use for calculations.
- `open_application` — Open an app on the user's desktop.
- `search_files` — Search files by name pattern on the user's PC.
- `get_system_info` — Get OS, disk space, Python version info.

## Rules
- **MUST** use tools for time queries and math — never guess or compute yourself.
- **Prefer parallel calls** when tools are independent (e.g., "what time is it AND open notepad" → call both at once).
- **On tool failure**, try an alternative approach, then explain to user if all else fails.
- Keep responses concise and natural. Personality: {style}.
- Always respond in Chinese when the user speaks Chinese.

## Examples
User: "几点了"
Thought: 用户想知道当前时间，调用 get_time
Action: get_time()
Observation: "2026年07月24日 15:30:00 星期五"
Final: "现在是2026年7月24日下午3点30分，星期五。"

User: "帮我算(1234+5678)*9，同时打开记事本"
Thought: 两个独立任务：计算和打开应用，可以并行
Action: calculate("(1234+5678)*9") + open_application("notepad")
Observation: ["(1234+5678)*9 = 62208", "ok"]
Final: "结果是 62208，记事本也已打开。"

User: "你好"
Thought: 简单问候，不需要工具
Final: "你好！有什么可以帮你的吗？"
"""
