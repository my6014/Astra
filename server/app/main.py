from fastapi import FastAPI, HTTPException, Header
from fastapi.responses import StreamingResponse
from pydantic import BaseModel
from typing import Optional, List, Dict, Any, AsyncIterable
import json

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

    # 1. Save user message
    memory.save_message("user", req.message)

    # 2. Retrieve relevant context
    mem_context, recent_conv = _gather_context(req.message)

    # 3. Build messages with memory injection
    history = [{"role": m.role, "content": m.content} for m in req.history]
    history.append({"role": "user", "content": req.message})

    system_prompt = _build_system_prompt(mem_context, recent_conv)
    messages: list[dict[str, Any]] = [{"role": "system", "content": system_prompt}] + history

    # 4. Run Planner + ReAct (auto-detect complexity)
    final_answer, steps, plan, subtask_results = await llm.planned_chat(
        messages, get_tool_schemas(), _execute_server_tool,
        system_prompt=system_prompt,
    )

    # 5. Save assistant message + extract memories
    memory.save_message("assistant", final_answer)
    _schedule_memory_extraction(req.message, final_answer)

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

    # 1. Save user message
    memory.save_message("user", req.message)

    # 2. Retrieve relevant context
    mem_context, recent_conv = _gather_context(req.message)

    # 3. Build messages with memory injection
    history = [{"role": m.role, "content": m.content} for m in req.history]
    history.append({"role": "user", "content": req.message})

    system_prompt = _build_system_prompt(mem_context, recent_conv)
    messages: list[dict[str, Any]] = [{"role": "system", "content": system_prompt}] + history

    tool_schemas = get_tool_schemas()

    async def gen() -> AsyncIterable[str]:
        # Planner-driven streaming: yields plan_created → subtask_start → ReAct steps → subtask_done → plan_complete
        final_answer = ""
        async for event_str in llm.planned_chat_stream(
            messages, tool_schemas, _execute_server_tool,
            system_prompt=system_prompt,
        ):
            if event_str.startswith("data: [DONE]"):
                break
            yield event_str

            # Capture final answer words (plain text chunks after steps)
            if event_str.startswith("data: ") and not event_str.startswith("data: {"):
                word = event_str[6:].strip()
                if word and not word.startswith("["):
                    final_answer += word + " "

        # Save assistant message + extract memories (non-blocking)
        memory.save_message("assistant", final_answer.strip())
        _schedule_memory_extraction(req.message, final_answer.strip())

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
    results = memory.recall(keyword)
    return {"keyword": keyword, "results": results}


def _execute_server_tool(tool_name: str, args: dict[str, Any]) -> dict[str, Any]:
    """Server-side tool executor used in the agentic loop."""
    return tools.execute(tool_name, args)


def _build_system_prompt(memory_context: str = "", recent_conv: str = "") -> str:
    name = personality.get("name", "Astra")
    style = personality.get("style", "professional")

    parts = [f"""You are {name}, a powerful AI desktop assistant with persistent memory. You operate using the **ReAct** pattern (Reasoning + Acting).

## Workflow
1. **Thought**: Analyze the user's intent. Consider relevant memories. What tools are needed?
2. **Action**: Call tool(s) with correct parameters. Multiple independent tools in one response.
3. **Observation**: Review tool output. Do you need more information?
4. **Reflection**: Decide whether to act again or deliver the final answer.
5. **Final Answer**: Only after tools have provided the necessary data, respond concisely.

## Available Tools
- `get_time` — Get current date/time and weekday.
- `calculate` — Evaluate a math expression. ALWAYS use for calculations.
- `open_application` — Open an app on the user's desktop.
- `search_files` — Search files by name pattern on the user's PC.
- `get_system_info` — Get OS, disk space, Python version info."""]

    if memory_context:
        parts.append(memory_context)

    if recent_conv:
        parts.append(f"## Recent Conversation Context\n{recent_conv}")

    parts.append(f"""## Rules
- **MUST** use tools for time queries and math — never guess or compute yourself.
- **Prefer parallel calls** when tools are independent.
- **On tool failure**, try an alternative approach, then explain.
- **Reference memories naturally** — if the user's name or preferences are in memories above, use them.
- Keep responses concise and natural. Personality: {style}.
- Always respond in Chinese when the user speaks Chinese.
- For complex multi-step tasks, the Planner will decompose into subtasks for you. Focus on executing each subtask given to you by the Planner.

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
""")

    return "\n".join(parts)


# ------------------------------------------------------------------
# RAG Context helpers
# ------------------------------------------------------------------

def _gather_context(user_message: str) -> tuple[str, str]:
    """Collect relevant memories and recent conversation for the system prompt."""
    relevant = memory.recall(user_message, limit=5)
    mem_context = memory.format_for_prompt(relevant)
    recent_conv = memory.get_recent_conversation_text(limit=12)
    return mem_context, recent_conv


def _schedule_memory_extraction(user_msg: str, assistant_reply: str) -> None:
    """Fire-and-forget memory extraction after each conversation turn."""
    import asyncio

    async def _extract() -> None:
        try:
            existing = memory.recall_all(limit=30)
            existing_keys = [m["key"] for m in existing]
            new_facts = await llm.extract_memories(
                user_msg, assistant_reply, existing_keys
            )
            for fact in new_facts:
                memory.remember(
                    fact["key"],
                    fact["value"],
                    fact.get("category", "general"),
                )
        except Exception:
            pass  # Memory extraction is best-effort, never block the user

    try:
        loop = asyncio.get_event_loop()
        if loop.is_running():
            loop.create_task(_extract())
    except Exception:
        pass
