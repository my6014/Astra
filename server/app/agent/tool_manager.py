from __future__ import annotations

from datetime import datetime
from typing import Any

_TOOLS: dict[str, callable] = {}

# OpenAI-compatible function schemas for LLM function calling
TOOL_SCHEMAS: list[dict[str, Any]] = [
    {
        "type": "function",
        "function": {
            "name": "get_time",
            "description": "获取当前的日期和时间（含星期几），用于回答关于现在几点、今天几号等问题。",
            "parameters": {"type": "object", "properties": {}, "required": []},
        },
    },
    {
        "type": "function",
        "function": {
            "name": "calculate",
            "description": "执行数学计算。支持加减乘除、幂运算、括号等。",
            "parameters": {
                "type": "object",
                "properties": {
                    "expression": {
                        "type": "string",
                        "description": "数学表达式，如 '123 + 456', '2**10', '(3+5)*2'",
                    }
                },
                "required": ["expression"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "open_application",
            "description": "打开用户电脑上的应用程序。仅当 LLM 在服务端运行时此工具返回提示；客户端需要自行执行。",
            "parameters": {
                "type": "object",
                "properties": {
                    "app": {
                        "type": "string",
                        "description": "应用名称，支持 chrome/firefox/vscode/notepad/calculator/explorer",
                    }
                },
                "required": ["app"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "search_files",
            "description": "在用户电脑上搜索文件。按名称模式匹配（支持通配符 *）。",
            "parameters": {
                "type": "object",
                "properties": {
                    "pattern": {
                        "type": "string",
                        "description": "文件名匹配模式，如 '*.pdf', 'report*', 'meeting*2026'",
                    },
                    "directory": {
                        "type": "string",
                        "description": "搜索起始目录，默认为用户主目录",
                    },
                },
                "required": ["pattern"],
            },
        },
    },
    {
        "type": "function",
        "function": {
            "name": "get_system_info",
            "description": "获取用户电脑的系统状态概要（CPU、内存、磁盘使用率）。",
            "parameters": {"type": "object", "properties": {}, "required": []},
        },
    },
]


def register_tool(name: str, func: callable) -> None:
    _TOOLS[name] = func


def get_tool_schemas() -> list[dict[str, Any]]:
    """返回所有注册工具的 OpenAI function calling schema 列表。"""
    return TOOL_SCHEMAS


class ToolManager:
    def __init__(self) -> None:
        register_tool("get_time", self._get_time)
        register_tool("calculate", self._calculate)
        register_tool("open_application", self._open_application)
        register_tool("search_files", self._search_files)
        register_tool("get_system_info", self._get_system_info)
        register_tool("echo", self._echo)

    def execute(self, tool_name: str, args: dict[str, Any]) -> dict[str, Any]:
        func = _TOOLS.get(tool_name)
        if func is None:
            return {"ok": False, "error": f"unknown tool: {tool_name}"}
        try:
            result = func(**args)
            return {"ok": True, "result": result}
        except Exception as e:
            return {"ok": False, "error": str(e)}

    # ---- server-side tools ----

    @staticmethod
    def _echo(message: str = "") -> str:
        return message

    @staticmethod
    def _get_time() -> str:
        now = datetime.now()
        weekdays = ["星期一", "星期二", "星期三", "星期四", "星期五", "星期六", "星期日"]
        wd = weekdays[now.weekday()]
        return f"{now.strftime('%Y年%m月%d日 %H:%M:%S')} {wd}"

    @staticmethod
    def _calculate(expression: str) -> str:
        # 安全计算：只允许数字、运算符、空格、括号、小数点
        allowed = set("0123456789+-*/().^% ")
        cleaned = "".join(c for c in expression if c in allowed)
        if not cleaned:
            return "错误：表达式为空或包含无效字符"
        # 将 ^ 替换为 **
        cleaned = cleaned.replace("^", "**")
        try:
            result = eval(cleaned, {"__builtins__": {}}, {})
            return f"{expression} = {result}"
        except Exception as e:
            return f"计算错误: {e}"

    @staticmethod
    def _open_application(app: str) -> str:
        # 服务端无法真正打开应用，返回提示供客户端处理
        return f"[CLIENT_ACTION] 请在客户端打开: {app}"

    @staticmethod
    def _search_files(pattern: str, directory: str = "") -> str:
        import os
        import glob as glob_mod
        search_dir = directory or os.path.expanduser("~")
        try:
            full_pattern = os.path.join(search_dir, pattern)
            matches = glob_mod.glob(full_pattern, recursive=False)[:20]
            if not matches:
                return f"在 {search_dir} 中未找到匹配 '{pattern}' 的文件"
            return f"找到 {len(matches)} 个文件:\n" + "\n".join(matches[:10])
        except Exception as e:
            return f"搜索文件失败: {e}"

    @staticmethod
    def _get_system_info() -> str:
        import platform
        import os
        try:
            import shutil
            disk = shutil.disk_usage(os.path.expanduser("~"))
            gb_total = disk.total / (1024**3)
            gb_free = disk.free / (1024**3)
            return (
                f"OS: {platform.system()} {platform.release()}\n"
                f"Python: {platform.python_version()}\n"
                f"Home Disk: {gb_total:.1f}GB total, {gb_free:.1f}GB free"
            )
        except Exception as e:
            return f"获取系统信息失败: {e}"
