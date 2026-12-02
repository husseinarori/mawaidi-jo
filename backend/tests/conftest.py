"""Pytest fixtures providing an isolated async SQLite database + HTTPX AsyncClient."""

from collections.abc import AsyncGenerator
from pathlib import Path
import sys

import httpx
import pytest
import pytest_asyncio
from sqlalchemy.ext.asyncio import AsyncSession, async_sessionmaker

BACKEND_DIR = Path(__file__).resolve().parents[1]
if str(BACKEND_DIR) not in sys.path:
    sys.path.insert(0, str(BACKEND_DIR))

from app.core.cache import app_cache, rate_limiter
from app.core.database import build_engine, get_db
from app.main import app
from app.models import Base
from app.services.seed import seed_database


@pytest_asyncio.fixture(scope="function")
async def db_session(tmp_path: Path) -> AsyncGenerator[AsyncSession, None]:
    db_file = tmp_path / "test_mawaidi.db"
    test_engine = build_engine(f"sqlite+aiosqlite:///{db_file.as_posix()}")
    test_session_maker = async_sessionmaker(
        bind=test_engine,
        class_=AsyncSession,
        expire_on_commit=False,
        autoflush=False,
    )

    async with test_engine.begin() as conn:
        await conn.run_sync(Base.metadata.create_all)

    async with test_session_maker() as seed_sess:
        await seed_database(seed_sess)

    async def override_get_db() -> AsyncGenerator[AsyncSession, None]:
        async with test_session_maker() as session:
            try:
                yield session
            except Exception:
                await session.rollback()
                raise

    app.dependency_overrides[get_db] = override_get_db
    app_cache.clear()
    rate_limiter.reset()

    async with test_session_maker() as session:
        yield session

    app.dependency_overrides.clear()
    await test_engine.dispose()


@pytest_asyncio.fixture(scope="function")
async def client(db_session: AsyncSession) -> AsyncGenerator[httpx.AsyncClient, None]:
    transport = httpx.ASGITransport(app=app)
    async with httpx.AsyncClient(transport=transport, base_url="http://testserver") as ac:
        yield ac
