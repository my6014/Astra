from __future__ import annotations

from typing import Any, List

from app.db.database import get_conn


class MemoryManager:
    def add_preference(self, key: str, value: str) -> None:
        conn = get_conn()
        cur = conn.cursor()
        cur.execute(
            "INSERT OR REPLACE INTO preference (key, value, updated_at) "
            "VALUES (?, ?, datetime('now'))",
            (key, value),
        )
        conn.commit()

    def get_preference(self, key: str) -> str | None:
        cur = get_conn().cursor()
        cur.execute("SELECT value FROM preference WHERE key = ?", (key,))
        row = cur.fetchone()
        return row[0] if row else None

    def add_event(self, event_type: str, content: str) -> None:
        conn = get_conn()
        cur = conn.cursor()
        cur.execute(
            "INSERT INTO event (type, content, created_at) "
            "VALUES (?, ?, datetime('now'))",
            (event_type, content),
        )
        conn.commit()

    def search(self, keyword: str, limit: int = 20) -> List[dict[str, Any]]:
        cur = get_conn().cursor()
        like = f"%{keyword}%"
        cur.execute(
            "SELECT id, type, content, created_at FROM event "
            "WHERE content LIKE ? ORDER BY created_at DESC LIMIT ?",
            (like, limit),
        )
        rows = cur.fetchall()
        return [
            {"id": r[0], "type": r[1], "content": r[2], "created_at": r[3]}
            for r in rows
        ]
