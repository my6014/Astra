from __future__ import annotations

import asyncio
import json as json_mod
import httpx
from typing import Any, AsyncIterable, List

from app.agent.planner import (
    TaskPlan,
    SubTask,
    SubTaskResult,
    decompose_task,
    execute_plan,
    plan_created_event,
    subtask_start_event,
    subtask_done_event,
    plan_complete_event,
    _topo_sort,
    _build_subtask_messages,
)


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
    # Memory extraction: ask LLM to extract structured facts from a chat turn
    # Returns list of {"key": str, "value": str, "category": str}
    # ------------------------------------------------------------------
    async def extract_memories(
        self, user_msg: str, assistant_reply: str, existing_keys: list[str]
    ) -> list[dict[str, str]]:
        """Extract persistent facts about the user from a conversation turn."""
        if not self.api_key:
            return []

        existing_str = "\n".join(f"- {k}" for k in existing_keys) if existing_keys else "(none)"
        prompt = f"""Extract any new facts or preferences about the USER from this conversation turn.
Return ONLY a JSON array. Each fact is {{"key":"...","value":"...","category":"..."}}.
Categories: personal (name, job, location), preference (likes, settings), knowledge (things user knows), plan (upcoming events/tasks).

Do NOT repeat existing facts. Existing facts:
{existing_str}

User message: {user_msg}
Assistant reply: {assistant_reply}

If no new facts discovered, return [].

JSON:"""

        messages: list[dict[str, str]] = [
            {"role": "system", "content": "You are a memory extraction engine. Output ONLY valid JSON arrays. No explanation."},
            {"role": "user", "content": prompt},
        ]

        try:
            raw = await self._quick_chat(messages)
            # Try to extract JSON array from response
            raw = raw.strip()
            if raw.startswith("```"):
                raw = raw.split("\n", 1)[-1].rsplit("```", 1)[0]
            import json as _json
            facts = _json.loads(raw)
            if isinstance(facts, list):
                return [f for f in facts if isinstance(f, dict) and "key" in f and "value" in f]
        except Exception:
            pass
        return []

    async def _quick_chat(self, messages: list[dict[str, str]]) -> str:
        """Lightweight chat call with low tokens – used for memory extraction."""
        payload = {
            "model": self.model,
            "messages": messages,
            "temperature": 0.1,
            "max_tokens": 512,
            "stream": False,
        }
        resp = await self._client.post(
            f"{self.base_url}/chat/completions", json=payload, headers=self._headers()
        )
        resp.raise_for_status()
        return resp.json()["choices"][0]["message"]["content"]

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

    # ------------------------------------------------------------------
    # Planned Chat: decompose + multi-step execution
    # Returns (final_answer, steps, plan, subtask_results)
    # ------------------------------------------------------------------
    async def planned_chat(
        self,
        messages: list[dict[str, Any]],
        tool_schemas: list[dict[str, Any]],
        tool_executor: callable,
        system_prompt: str,
        max_turns_per_subtask: int = 5,
    ) -> tuple[str, list[dict[str, Any]], TaskPlan | None, list[SubTaskResult]]:
        """Try to decompose and execute via Planner. Falls back to agentic_loop if not decomposable."""

        # Extract user message (last one in messages)
        user_message = ""
        for m in reversed(messages):
            if m.get("role") == "user":
                user_message = m.get("content", "")
                break

        if not user_message:
            # No user message? Fall through
            final, steps = await self.agentic_loop(messages, tool_schemas, tool_executor)
            return final, steps, None, []

        # Try to decompose
        plan = await decompose_task(
            user_message,
            tool_schemas,
            self._quick_chat,
            history_text="",
            max_subtasks=5,
        )

        if plan is None:
            # Not decomposable – use standard agentic loop
            final, steps = await self.agentic_loop(messages, tool_schemas, tool_executor)
            return final, steps, None, []

        # Execute the plan
        # Build history (messages minus system prompt)
        history = [m for m in messages if m.get("role") != "system"]
        final_answer, subtask_results = await execute_plan(
            plan,
            self.agentic_loop,
            system_prompt,
            tool_schemas,
            tool_executor,
            history,
            max_turns_per_subtask,
        )

        # Collect all steps
        all_steps: list[dict[str, Any]] = []
        for r in subtask_results:
            all_steps.extend(r.steps)

        return final_answer, all_steps, plan, subtask_results

    # ------------------------------------------------------------------
    # Planned Chat (streaming SSE events)
    # Yields SSE event strings for the client to render step-by-step.
    # ------------------------------------------------------------------
    async def planned_chat_stream(
        self,
        messages: list[dict[str, Any]],
        tool_schemas: list[dict[str, Any]],
        tool_executor: callable,
        system_prompt: str,
        max_turns_per_subtask: int = 5,
    ) -> AsyncIterable[str]:
        """Streaming variant. Yields plan_created/subtask_start/subtask_done + text chunks."""

        # Extract user message
        user_message = ""
        for m in reversed(messages):
            if m.get("role") == "user":
                user_message = m.get("content", "")
                break

        if not user_message:
            final, steps = await self.agentic_loop(messages, tool_schemas, tool_executor)
            for word in final.split():
                yield f"data: {word} \n\n"
            yield "data: [DONE]\n\n"
            return

        # Try to decompose
        plan = await decompose_task(
            user_message,
            tool_schemas,
            self._quick_chat,
            history_text="",
            max_subtasks=5,
        )

        if plan is None:
            # Fallback: standard agentic loop, stream as text
            final, steps = await self.agentic_loop(messages, tool_schemas, tool_executor)
            for step in steps:
                yield f"data: {json_mod.dumps({'type':'step_start','turn':step['turn']}, ensure_ascii=False)}\n\n"
                if step.get("thought"):
                    yield f"data: {json_mod.dumps({'type':'step_thought','text':step['thought']}, ensure_ascii=False)}\n\n"
                for action in step["actions"]:
                    yield f"data: {json_mod.dumps({'type':'step_action','tool':action['tool'],'args':action['args']}, ensure_ascii=False)}\n\n"
                for obs in step["observations"]:
                    yield f"data: {json_mod.dumps({'type':'step_observation','result':obs}, ensure_ascii=False)}\n\n"
            for word in final.split():
                yield f"data: {word} \n\n"
            yield "data: [DONE]\n\n"
            return

        # Emit plan_created event
        yield plan_created_event(plan)

        # Build history
        history = [m for m in messages if m.get("role") != "system"]

        # Topo sort subtasks
        ordered = _topo_sort(plan.subtasks)
        results: dict[str, SubTaskResult] = {}

        for subtask in ordered:
            yield subtask_start_event(subtask)

            # Build messages with dependency context
            sub_messages = _build_subtask_messages(system_prompt, subtask, results, history)

            try:
                answer, steps = await self.agentic_loop(
                    sub_messages, tool_schemas, tool_executor, max_turns_per_subtask
                )
                # Yield ReAct steps for this subtask
                for step in steps:
                    yield f"data: {json_mod.dumps({'type':'step_start','turn':step['turn']}, ensure_ascii=False)}\n\n"
                    if step.get("thought"):
                        yield f"data: {json_mod.dumps({'type':'step_thought','text':step['thought']}, ensure_ascii=False)}\n\n"
                    for action in step["actions"]:
                        yield f"data: {json_mod.dumps({'type':'step_action','tool':action['tool'],'args':action['args']}, ensure_ascii=False)}\n\n"
                    for obs in step["observations"]:
                        yield f"data: {json_mod.dumps({'type':'step_observation','result':obs}, ensure_ascii=False)}\n\n"

                result = SubTaskResult(
                    subtask_id=subtask.id,
                    description=subtask.description,
                    answer=answer,
                    steps=steps,
                )
            except Exception as e:
                result = SubTaskResult(
                    subtask_id=subtask.id,
                    description=subtask.description,
                    answer=f"执行失败: {e}",
                    steps=[],
                    ok=False,
                    error=str(e),
                )

            results[subtask.id] = result
            yield subtask_done_event(result)

        # Build final summary
        all_results = [results[s.id] for s in ordered]
        if len(all_results) == 1:
            final_answer = all_results[0].answer
        else:
            parts = [f"## {plan.overview}\n"]
            for r in all_results:
                status = "✓" if r.ok else "✗"
                parts.append(f"{status} **{r.description}**: {r.answer}")
            final_answer = "\n\n".join(parts)

        yield plan_complete_event(plan.overview, all_results)

        # Stream final answer
        for word in final_answer.split():
            yield f"data: {word} \n\n"
        yield "data: [DONE]\n\n"
