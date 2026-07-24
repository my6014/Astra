from __future__ import annotations

import asyncio
import json as json_mod
import httpx
from typing import Any, AsyncIterable, List


class LLMClient:
    def __init__(self, config: dict[str, Any]) -> None:
        self.base_url = config.get("base_url", "https://api.deepseek.com/v1")
        self.api_key = config.get("api_key", "")
        self.model = config.get("model", "deepseek-chat")
        self.temperature = config.get("temperature", 0.7)
        self.max_tokens = config.get("max_tokens", 2048)
        self._client = httpx.AsyncClient(timeout=60.0)

    def _headers(self) -> dict[str, str]:
        return {
            "Authorization": f"Bearer {self.api_key}",
            "Content-Type": "application/json",
        }

    def _no_key_msg(self) -> str:
        return "[LLM 未配置 API Key，请在 setting.json 中填入 llm.api_key]"

    # ------------------------------------------------------------------
    # Simple chat (non-streaming, no tools)
    # ------------------------------------------------------------------
    async def chat(self, messages: List[dict[str, str]]) -> str:
        if not self.api_key:
            return self._no_key_msg()

        payload = {
            "model": self.model,
            "messages": messages,
            "temperature": self.temperature,
            "max_tokens": self.max_tokens,
            "stream": False,
        }
        resp = await self._client.post(
            f"{self.base_url}/chat/completions", json=payload, headers=self._headers()
        )
        resp.raise_for_status()
        data = resp.json()
        return data["choices"][0]["message"]["content"]

    # ------------------------------------------------------------------
    # Streaming chat (no tools)
    # ------------------------------------------------------------------
    async def chat_stream(
        self, messages: List[dict[str, str]]
    ) -> AsyncIterable[str]:
        if not self.api_key:
            yield self._no_key_msg()
            return

        payload = {
            "model": self.model,
            "messages": messages,
            "temperature": self.temperature,
            "max_tokens": self.max_tokens,
            "stream": True,
        }
        headers = self._headers()
        headers["Accept"] = "text/event-stream"
        async with self._client.stream(
            "POST", f"{self.base_url}/chat/completions",
            json=payload, headers=headers,
        ) as resp:
            resp.raise_for_status()
            async for line in resp.aiter_lines():
                if not line or line == "data: [DONE]":
                    continue
                if line.startswith("data: "):
                    line = line[6:]
                if line == "[DONE]":
                    break
                try:
                    chunk = json_mod.loads(line)
                    delta = chunk["choices"][0].get("delta", {}).get("content", "")
                    if delta:
                        yield delta
                except Exception:
                    continue

    # ------------------------------------------------------------------
    # Chat with tools (non-streaming) – used in the agentic loop
    # Returns {"finish_reason": "stop"|"tool_calls", "content": str, "tool_calls": [...]}
    # ------------------------------------------------------------------
    async def chat_with_tools(
        self, messages: List[dict[str, Any]], tools: List[dict[str, Any]]
    ) -> dict[str, Any]:
        if not self.api_key:
            return {"finish_reason": "stop", "content": self._no_key_msg(), "tool_calls": []}

        payload: dict[str, Any] = {
            "model": self.model,
            "messages": messages,
            "temperature": self.temperature,
            "max_tokens": self.max_tokens,
            "stream": False,
            "tools": tools,
            "tool_choice": "auto",
        }
        resp = await self._client.post(
            f"{self.base_url}/chat/completions", json=payload, headers=self._headers()
        )
        resp.raise_for_status()
        data = resp.json()
        choice = data["choices"][0]
        finish = choice.get("finish_reason", "stop")
        msg = choice.get("message", {})

        result: dict[str, Any] = {
            "finish_reason": finish,
            "content": msg.get("content", "") or "",
            "tool_calls": [],
        }

        if finish == "tool_calls" and "tool_calls" in msg:
            result["tool_calls"] = msg["tool_calls"]

        return result

    # ------------------------------------------------------------------
    # ReAct Agentic Loop: Thought → Action → Observation → Reflection → ...
    #
    # Each turn produces a "step" dict:
    #   {"turn": int, "thought": str, "actions": [...], "observations": [...],
    #    "reflection": str|null}
    #
    # Returns (final_text: str, steps: list[dict])
    # ------------------------------------------------------------------
    async def agentic_loop(
        self,
        messages: List[dict[str, Any]],
        tools: List[dict[str, Any]],
        tool_executor: callable,
        max_turns: int = 5,
    ) -> tuple[str, list[dict[str, Any]]]:
        working = [dict(m) for m in messages]  # shallow copy
        steps: list[dict[str, Any]] = []

        for turn in range(1, max_turns + 1):
            resp = await self.chat_with_tools(working, tools)

            if resp["finish_reason"] == "stop":
                return resp["content"], steps

            if resp["finish_reason"] == "tool_calls" and resp["tool_calls"]:
                # Capture the LLM's "thought" (content before tool_calls)
                thought = (resp.get("content") or "").strip()

                tool_calls = resp["tool_calls"]
                step: dict[str, Any] = {
                    "turn": turn,
                    "thought": thought,
                    "actions": [],
                    "observations": [],
                    "reflection": None,
                }

                # Append assistant message with tool_calls
                assistant_msg: dict[str, Any] = {"role": "assistant", "content": thought or None}
                assistant_msg["tool_calls"] = tool_calls
                working.append(assistant_msg)

                # Execute tools (parallel if multiple)
                async def _execute_one(tc: dict) -> dict[str, Any]:
                    func_name = tc["function"]["name"]
                    try:
                        func_args = json_mod.loads(tc["function"]["arguments"])
                    except Exception:
                        func_args = {}

                    # Run in thread since tool_executor may be sync
                    loop = asyncio.get_event_loop()
                    exec_result = await loop.run_in_executor(
                        None, tool_executor, func_name, func_args
                    )
                    return {
                        "tool_call_id": tc["id"],
                        "tool": func_name,
                        "args": func_args,
                        "result": exec_result,
                    }

                results = await asyncio.gather(*[_execute_one(tc) for tc in tool_calls])

                for r in results:
                    step["actions"].append({"tool": r["tool"], "args": r["args"]})
                    step["observations"].append(r["result"])
                    working.append({
                        "role": "tool",
                        "tool_call_id": r["tool_call_id"],
                        "content": json_mod.dumps(r["result"], ensure_ascii=False),
                    })

                # Check if all tools succeeded — if any failed badly, add guidance
                failures = [r for r in results if not r["result"].get("ok", True)]
                if failures:
                    failed_names = [r["tool"] for r in failures]
                    working.append({
                        "role": "user",
                        "content": (
                            f"工具 {', '.join(failed_names)} 执行失败。"
                            f"请尝试其他方式完成用户请求，或告知用户失败原因。"
                        ),
                    })

                steps.append(step)
            else:
                # Unexpected finish_reason – return whatever content we have
                return resp["content"], steps

        # Max turns reached – force a final answer
        working.append({"role": "user", "content": "请基于以上工具执行结果，用简洁的中文给出最终回答。"})
        final = await self.chat(working)
        return final, steps
