"""Core application configuration loaded from environment variables."""

from functools import lru_cache
from pathlib import Path
from typing import List

from pydantic_settings import BaseSettings, SettingsConfigDict


BACKEND_DIR = Path(__file__).resolve().parents[2]
PROJECT_ROOT = BACKEND_DIR.parent


class Settings(BaseSettings):
    APP_NAME: str = "Mawaidi JO"
    APP_NAME_AR: str = "مواعيدي الأردن"
    APP_ENV: str = "development"
    DEBUG: bool = True
    TIMEZONE: str = "Asia/Amman"

    # Zero-config SQLite by default; swap to postgresql+asyncpg://... with zero code changes
    DATABASE_URL: str = f"sqlite+aiosqlite:///{(BACKEND_DIR / 'mawaidi.db').as_posix()}"

    JWT_SECRET_KEY: str = "mawaidi-jo-dev-secret-key-2026-change-in-production"
    JWT_ALGORITHM: str = "HS256"
    ACCESS_TOKEN_EXPIRE_MINUTES: int = 720
    REFRESH_TOKEN_EXPIRE_DAYS: int = 7

    RATE_LIMIT_PUBLIC_BOOKING_PER_MIN: int = 30
    RATE_LIMIT_GENERAL_PER_MIN: int = 180
    CACHE_TTL_SECONDS: int = 30

    CORS_ORIGINS: str = (
        "http://localhost:5173,http://127.0.0.1:5173,"
        "http://localhost:8000,http://127.0.0.1:8000"
    )
    ENABLE_DEMO_AUTH: bool = True

    model_config = SettingsConfigDict(
        env_file=str(PROJECT_ROOT / ".env"),
        env_file_encoding="utf-8",
        extra="ignore",
    )

    @property
    def cors_origins_list(self) -> List[str]:
        return [o.strip() for o in self.CORS_ORIGINS.split(",") if o.strip()]

    @property
    def is_sqlite(self) -> bool:
        return self.DATABASE_URL.startswith("sqlite")


@lru_cache
def get_settings() -> Settings:
    return Settings()
