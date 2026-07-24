from __future__ import annotations

import re
from typing import Any, List, Optional

from app.db.database import get_conn


class MemoryManager:
    # ------------------------------------------------------------------
    # Conversation persistence
    # ------------------------------------------------------------------
    def save_message(
        self, role: str, content: str, session_id: str = "default"
    ) -> None:
        conn = get_conn()
        conn.execute(
            "INSERT INTO conversation (role, content, session_id, created_at) "
            "VALUES (?, ?, ?, datetime('now'))",
            (role, content, session_id),
        )
        conn.commit()

    def load_recent_messages(
        self, limit: int = 30, session_id: str = "default"
    ) -> list[dict[str, str]]:
        cur = get_conn().cursor()
        cur.execute(
            "SELECT role, content FROM conversation "
            "WHERE session_id = ? ORDER BY id DESC LIMIT ?",
            (session_id, limit),
        )
        rows = cur.fetchall()
        # Reverse to chronological order
        return [{"role": r["role"], "content": r["content"]} for r in reversed(rows)]

    def get_recent_conversation_text(
        self, limit: int = 10, session_id: str = "default"
    ) -> str:
        """Return recent conversation as a formatted text block for RAG."""
        msgs = self.load_recent_messages(limit, session_id)
        if not msgs:
            return ""
        lines = []
        for m in msgs:
            label = "用户" if m["role"] == "user" else "Astra"
            lines.append(f"{label}: {m['content']}")
        return "\n".join(lines)

    # ------------------------------------------------------------------
    # Semantic memory (key-value facts from conversations)
    # ------------------------------------------------------------------
    def remember(self, key: str, value: str, category: str = "general") -> None:
        """Store or update a fact about the user."""
        conn = get_conn()
        conn.execute(
            "INSERT INTO memory (key, value, category, updated_at) "
            "VALUES (?, ?, ?, datetime('now')) "
            "ON CONFLICT(key) DO UPDATE SET value=excluded.value, "
            "category=excluded.category, updated_at=datetime('now')",
            (key, value, category),
        )
        conn.commit()

    def forget(self, key: str) -> None:
        conn = get_conn()
        conn.execute("DELETE FROM memory WHERE key = ?", (key,))
        conn.commit()

    def recall(self, query: str, limit: int = 5) -> list[dict[str, Any]]:
        """
        Hybrid search for relevant memories.
        Uses keyword overlap scoring — no embedding model needed.
        """
        cur = get_conn().cursor()
        cur.execute(
            "SELECT key, value, category, updated_at FROM memory ORDER BY updated_at DESC"
        )
        rows = cur.fetchall()

        if not rows:
            return []

        # Tokenize query
        query_tokens = set(_tokenize(query))

        scored: list[tuple[int, dict[str, Any]]] = []
        for r in rows:
            memory_text = f"{r['key']} {r['value']} {r['category']}"
            memory_tokens = _tokenize(memory_text)
            overlap = len(query_tokens & memory_tokens) if query_tokens else 0
            # Bonus for exact substring match
            bonus = 2 if query.lower() in memory_text.lower() else 0
            score = overlap + bonus
            if score > 0:
                scored.append((score, {
                    "key": r["key"],
                    "value": r["value"],
                    "category": r["category"],
                    "updated_at": r["updated_at"],
                    "score": score,
                }))

        scored.sort(key=lambda x: x[0], reverse=True)
        return [item[1] for item in scored[:limit]]

    def recall_all(self, limit: int = 20) -> list[dict[str, Any]]:
        """Get all recent memories (for full context injection)."""
        cur = get_conn().cursor()
        cur.execute(
            "SELECT key, value, category, updated_at FROM memory "
            "ORDER BY updated_at DESC LIMIT ?",
            (limit,),
        )
        return [
            {"key": r["key"], "value": r["value"], "category": r["category"],
             "updated_at": r["updated_at"]}
            for r in cur.fetchall()
        ]

    def format_for_prompt(self, memories: list[dict[str, Any]]) -> str:
        """Format memories as a system prompt snippet."""
        if not memories:
            return ""
        lines = ["## User Memories (from past conversations)"]
        for m in memories:
            key = m.get("key", "")
            val = m.get("value", "")
            lines.append(f"- {key}: {val}")
        return "\n".join(lines)

    # ------------------------------------------------------------------
    # Preferences (explicit user settings)
    # ------------------------------------------------------------------
    def add_preference(self, key: str, value: str) -> None:
        conn = get_conn()
        conn.execute(
            "INSERT OR REPLACE INTO preference (key, value, updated_at) "
            "VALUES (?, ?, datetime('now'))",
            (key, value),
        )
        conn.commit()

    def get_preference(self, key: str) -> str | None:
        cur = get_conn().cursor()
        cur.execute("SELECT value FROM preference WHERE key = ?", (key,))
        row = cur.fetchone()
        return row["value"] if row else None

    # ------------------------------------------------------------------
    # Events (timeline)
    # ------------------------------------------------------------------
    def add_event(self, event_type: str, content: str) -> None:
        conn = get_conn()
        conn.execute(
            "INSERT INTO event (type, content, created_at) "
            "VALUES (?, ?, datetime('now'))",
            (event_type, content),
        )
        conn.commit()

    def search_events(self, keyword: str, limit: int = 20) -> list[dict[str, Any]]:
        cur = get_conn().cursor()
        like = f"%{keyword}%"
        cur.execute(
            "SELECT id, type, content, created_at FROM event "
            "WHERE content LIKE ? ORDER BY created_at DESC LIMIT ?",
            (like, limit),
        )
        return [
            {"id": r["id"], "type": r["type"], "content": r["content"],
             "created_at": r["created_at"]}
            for r in cur.fetchall()
        ]


# ------------------------------------------------------------------
# Helpers
# ------------------------------------------------------------------

def _tokenize(text: str) -> set[str]:
    """Simple Chinese + English tokenizer (no external deps)."""
    # Split on non-alphanumeric, keep CJK chars as individual tokens
    tokens: set[str] = set()
    # English words
    for word in re.findall(r"[a-zA-Z0-9]+", text.lower()):
        tokens.add(word)
    # Chinese characters (bigrams for better matching)
    cjk = re.findall(r"[\u4e00-\u9fff]+", text)
    for segment in cjk:
        for ch in segment:
            tokens.add(ch)
        # Also add bigrams
        for i in range(len(segment) - 1):
            tokens.add(segment[i:i + 2])
    return tokens
