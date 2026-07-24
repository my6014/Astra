"""
Multi-step Planner for complex task decomposition.

Flow:
  User request → LLM decompose → TaskPlan (subtasks + dependencies)
  → Execute subtasks in dependency order (each via ReAct agentic loop)
  → Return aggregated results + progress events for SSE streaming.
"""

from __future__ import annotations

import asyncio
import json
from dataclasses import dataclass, field
from typing import Any, Callable, Coroutine

# ------------------------------------------------------------------
# Data model
# ------------------------------------------------------------------


@dataclass
class SubTask:
    id: str
    description: str
    depends_on: list[str] = field(default_factory=list)
    tools_needed: list[str] = field(default_factory=list)


@dataclass
class TaskPlan:
    overview: str
    subtasks: list[SubTask]


@dataclass
class SubTaskResult:
    subtask_id: str
    description: str
    answer: str
    steps: list[dict[str, Any]]
    ok: bool = True
    error: str = ""


# ------------------------------------------------------------------
# Planner (LLM-driven decomposition)
# ------------------------------------------------------------------

_EXAMPLE_PLAN = """## When to decompose
Only decompose when the user's request involves **multiple distinct phases** where:
- Different tools are needed at each phase
- A later phase needs results from an earlier phase
- The request is clearly "A then B then C" or "Do X and also Y"

## When NOT to decompose (return empty plan)
- Simple Q&A, single tool calls, parallel-only tool calls
- Requests answerable in a single ReAct turn
- Greetings or casual conversation

## Output format (JSON)
{
  "needs_plan": true/false,
  "overview": "One sentence summary of the overall goal",
  "subtasks": [
    {
      "id": "1",
      "description": "What this subtask accomplishes (specific, actionable)",
      "depends_on": [],
      "tools_needed": ["tool_name"]
    }
  ]
}

Example:
User: "帮我整理桌面文件、清理临时文件、然后生成系统报告"
{
  "needs_plan": true,
  "overview": "整理桌面、清理临时文件、生成系统报告",
  "subtasks": [
    {"id":"1","description":"搜索并整理桌面文件","depends_on":[],"tools_needed":["search_files"]},
    {"id":"2","description":"搜索并清理临时文件","depends_on":[],"tools_needed":["search_files"]},
    {"id":"3","description":"生成系统状态报告","depends_on":["1","2"],"tools_needed":["get_system_info"]}
  ]
}

Example:
User: "你好"
{"needs_plan": false, "overview": "", "subtasks": []}

Example:
User: "几点了"
{"needs_plan": false, "overview": "", "subtasks": []}"""


async def decompose_task(
    user_message: str,
    tool_schemas: list[dict[str, Any]],
    quick_chat: Callable[[list[dict[str, str]]], Coroutine[Any, Any, str]],
    history_text: str = "",
    max_subtasks: int = 5,
) -> TaskPlan | None:
    """Ask the LLM to decompose a user request into subtasks.  Returns None if not decomposable."""

    tool_names = []
    for t in tool_schemas:
        try:
            tool_names.append(t["function"]["name"])
        except (KeyError, TypeError):
            pass
    tools_str = "\n".join(f"- {n}" for n in tool_names)

    context = ""
    if history_text:
        context = f"## Recent conversation context\n{history_text}\n"

    prompt = f"""{_EXAMPLE_PLAN}

## Available tools
{tools_str}

## Maximum subtasks: {max_subtasks}

{context}
## User request
"{user_message}"

Return ONLY the JSON object. No explanation.
JSON:"""

    messages: list[dict[str, str]] = [
        {
            "role": "system",
            "content": "You are a task planner. Analyze user requests and decompose complex tasks. Output ONLY valid JSON. No explanation.",
        },
        {"role": "user", "content": prompt},
    ]

    try:
        raw = await quick_chat(messages)
        raw = raw.strip()
        if raw.startswith("```"):
            raw = raw.split("\n", 1)[-1].rsplit("```", 1)[0].strip()
        plan_data = json.loads(raw)

        if not plan_data.get("needs_plan", False):
            return None

        subtasks = []
        for st in plan_data.get("subtasks", []):
            subtasks.append(
                SubTask(
                    id=str(st["id"]),
                    description=st.get("description", ""),
                    depends_on=[str(d) for d in st.get("depends_on", [])],
                    tools_needed=[str(t) for t in st.get("tools_needed", [])],
                )
            )

        if not subtasks or len(subtasks) > max_subtasks:
            return None

        return TaskPlan(
            overview=plan_data.get("overview", "Complex task"),
            subtasks=subtasks,
        )
    except Exception:
        return None


# ------------------------------------------------------------------
# Plan executor: runs subtasks in dependency order
# ------------------------------------------------------------------

AGENTIC_LOOP_TYPE = Callable[
    [list[dict[str, Any]], list[dict[str, Any]], Callable[..., Any], int],
    Coroutine[Any, Any, tuple[str, list[dict[str, Any]]]],
]


def _topo_sort(subtasks: list[SubTask]) -> list[SubTask]:
    """Topological sort subtasks by dependency. Raises if cycle detected."""
    by_id = {s.id: s for s in subtasks}
    in_degree = {s.id: 0 for s in subtasks}
    children: dict[str, list[str]] = {s.id: [] for s in subtasks}

    for s in subtasks:
        for dep in s.depends_on:
            if dep not in by_id:
                continue  # skip invalid refs
            children[dep].append(s.id)
            in_degree[s.id] += 1

    queue = [sid for sid, deg in in_degree.items() if deg == 0]
    result: list[SubTask] = []

    while queue:
        sid = queue.pop(0)
        result.append(by_id[sid])
        for child_id in children[sid]:
            in_degree[child_id] -= 1
            if in_degree[child_id] == 0:
                queue.append(child_id)

    if len(result) != len(subtasks):
        # Fallback: return original order if cycle detected
        return subtasks

    return result


def _build_subtask_messages(
    system_prompt: str,
    subtask: SubTask,
    preceding_results: dict[str, SubTaskResult],
    history: list[dict[str, Any]],
) -> list[dict[str, Any]]:
    """Build messages for executing a single subtask, including context from preceding results."""
    messages: list[dict[str, Any]] = [{"role": "system", "content": system_prompt}]
    messages.extend(history)

    # Inject results from dependencies
    dep_context: list[str] = []
    for dep_id in subtask.depends_on:
        if dep_id in preceding_results:
            r = preceding_results[dep_id]
            dep_context.append(f"### 前置步骤「{r.description}」的结果\n{r.answer}")

    if dep_context:
        dep_context_text = "\n\n".join(dep_context)
        messages.append({
            "role": "user",
            "content": (
                f"以下是你之前完成的前置步骤的结果。现在请继续下一个步骤。\n\n"
                f"{dep_context_text}\n\n"
                f"## 当前步骤\n{subtask.description}\n\n"
                f"请用 ReAct 模式完成此步骤，用中文给出简洁回答。"
            ),
        })
    else:
        messages.append({
            "role": "user",
            "content": f"## 当前步骤\n{subtask.description}\n\n请用 ReAct 模式完成此步骤，用中文给出简洁回答。",
        })

    return messages


async def execute_plan(
    plan: TaskPlan,
    agentic_loop: AGENTIC_LOOP_TYPE,
    system_prompt: str,
    tool_schemas: list[dict[str, Any]],
    tool_executor: Callable[..., Any],
    history: list[dict[str, Any]],
    max_turns_per_subtask: int = 5,
) -> tuple[str, list[SubTaskResult], list[dict[str, Any]]]:
    """
    Execute all subtasks in dependency order.
    Returns (final_summary, subtask_results, all_steps_interleaved).
    """

    ordered = _topo_sort(plan.subtasks)
    results: dict[str, SubTaskResult] = {}
    all_subtask_results: list[SubTaskResult] = []

    for subtask in ordered:
        messages = _build_subtask_messages(
            system_prompt, subtask, results, list(history)
        )

        try:
            answer, steps = await agentic_loop(
                messages, tool_schemas, tool_executor, max_turns_per_subtask
            )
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
        all_subtask_results.append(result)

    # Build final summary
    if len(all_subtask_results) == 1:
        final_answer = all_subtask_results[0].answer
    else:
        parts = [f"## {plan.overview}\n"]
        for r in all_subtask_results:
            status = "✓" if r.ok else "✗"
            parts.append(f"{status} **{r.description}**: {r.answer}")
        final_answer = "\n\n".join(parts)

    return final_answer, all_subtask_results


# ------------------------------------------------------------------
# SSE event helpers
# ------------------------------------------------------------------

def plan_created_event(plan: TaskPlan) -> str:
    """Generate an SSE 'plan_created' event."""
    subtasks_payload = [
        {"id": s.id, "description": s.description, "depends_on": s.depends_on}
        for s in plan.subtasks
    ]
    return f"data: {json.dumps({'type': 'plan_created', 'overview': plan.overview, 'subtasks': subtasks_payload}, ensure_ascii=False)}\n\n"


def subtask_start_event(subtask: SubTask) -> str:
    return f"data: {json.dumps({'type': 'subtask_start', 'subtask_id': subtask.id, 'description': subtask.description}, ensure_ascii=False)}\n\n"


def subtask_done_event(result: SubTaskResult) -> str:
    return f"data: {json.dumps({'type': 'subtask_done', 'subtask_id': result.subtask_id, 'answer': result.answer, 'ok': result.ok}, ensure_ascii=False)}\n\n"


def plan_complete_event(overview: str, results: list[SubTaskResult]) -> str:
    summary = [
        {"subtask_id": r.subtask_id, "description": r.description, "ok": r.ok}
        for r in results
    ]
    return f"data: {json.dumps({'type': 'plan_complete', 'overview': overview, 'summary': summary}, ensure_ascii=False)}\n\n"
