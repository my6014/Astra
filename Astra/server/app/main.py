from fastapi import FastAPI, HTTPException, Header, Request
from fastapi.responses import StreamingResponse
from pydantic import BaseModel
from typing import Optional, List, Dict, Any, AsyncIterable

from app.config import load_settings, load_personality
from app.db.database import init_db
from app.llm.client import LLMClient
from app.agent.tool_manager import ToolManager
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

    reply = await llm.chat(messages)
    return ChatResponse(reply=reply)


@app.post("/chat/stream")
async def chat_stream(req: ChatRequest, x_auth_token: str | None = Header(None)) -> StreamingResponse:
    _verify_token(x_auth_token)

    history = [{"role": m.role, "content": m.content} for m in req.history]
    history.append({"role": "user", "content": req.message})

    system_prompt = _build_system_prompt()
    messages = [{"role": "system", "content": system_prompt}] + history

    async def gen() -> AsyncIterable[str]:
        async for chunk in llm.chat_stream(messages):
            yield f"data: {chunk}\n\n"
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


def _build_system_prompt() -> str:
    name = personality.get("name", "Astra")
    style = personality.get("style", "professional")
    humor = personality.get("humor", 0.5)
    professional = personality.get("professional", 0.8)
    curiosity = personality.get("curiosity", 0.7)
    return (
        f"You are {name}, a personal AI desktop assistant.\n"
        f"Personality: style={style}, professionalism={professional}, "
        f"humor={humor}, curiosity={curiosity}.\n"
        f"Respond in a concise, slightly futuristic tone. "
        f"Use Chinese when the user speaks Chinese."
    )
