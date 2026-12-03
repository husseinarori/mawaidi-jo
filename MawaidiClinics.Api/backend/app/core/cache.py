"""Pluggable in-memory TTL cache and sliding-window rate limiter."""

from collections import defaultdict, deque
import time
from typing import Any, Optional


class InMemoryTTLCache:
    """Lightweight TTL key-value cache with prefix invalidation (Redis-swappable interface)."""

    def __init__(self, default_ttl: int = 30) -> None:
        self.default_ttl = default_ttl
        self._store: dict[str, tuple[float, Any]] = {}

    def get(self, key: str) -> Optional[Any]:
        entry = self._store.get(key)
        if not entry:
            return None
        expires_at, value = entry
        if time.monotonic() >= expires_at:
            self._store.pop(key, None)
            return None
        return value

    def set(self, key: str, value: Any, ttl: Optional[int] = None) -> None:
        ttl_sec = self.default_ttl if ttl is None else ttl
        self._store[key] = (time.monotonic() + ttl_sec, value)

    def invalidate_prefix(self, prefix: str) -> None:
        keys = [k for k in self._store if k.startswith(prefix)]
        for k in keys:
            self._store.pop(k, None)

    def clear(self) -> None:
        self._store.clear()


class InMemoryRateLimiter:
    """Sliding-window rate limiter per client key and bucket."""

    def __init__(self) -> None:
        self._buckets: dict[str, deque[float]] = defaultdict(deque)

    def check(self, key: str, limit: int, window_seconds: int = 60) -> tuple[bool, int, int]:
        now = time.monotonic()
        q = self._buckets[key]
        cutoff = now - window_seconds
        while q and q[0] <= cutoff:
            q.popleft()

        if len(q) >= limit:
            retry_after = max(1, int(q[0] + window_seconds - now) + 1)
            return False, 0, retry_after

        q.append(now)
        remaining = max(0, limit - len(q))
        return True, remaining, 0

    def reset(self) -> None:
        self._buckets.clear()


app_cache = InMemoryTTLCache(default_ttl=30)
rate_limiter = InMemoryRateLimiter()
