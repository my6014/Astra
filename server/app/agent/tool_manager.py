from __future__ import annotations

from typing import Any

_TOOLS: dict[str, callable] = {}


def register_tool(name: str, func: callable) -> None:
    _TOOLS[name] = func


class ToolManager:
    def __init__(self) -> None:
        register_tool("echo", self._echo)
        register_tool("get_time", self._get_time)

    def execute(self, tool_name: str, args: dict[str, Any]) -> dict[str, Any]:
        func = _TOOLS.get(tool_name)
        if func is None:
            return {"ok": False, "error": f"unknown tool: {tool_name}"}
        try:
            result = func(**args)
            return {"ok": True, "result": result}
        except Exception as e:
            return {"ok": False, "error": str(e)}

    @staticmethod
    def _echo(message: str = "") -> str:
        return message

    @staticmethod
    def _get_time() -> str:
        from datetime import datetime
        return datetime.now().isoformat()
