"""FastAPI application entrypoint for Mawaidi JO (مواعيدي الأردن)."""

from contextlib import asynccontextmanager
from pathlib import Path

from fastapi import FastAPI
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import FileResponse, JSONResponse
from fastapi.staticfiles import StaticFiles

from app.api.v1.router import api_router
from app.core.config import PROJECT_ROOT, get_settings
from app.core.database import AsyncSessionLocal, engine
from app.core.exceptions import AppException, app_exception_handler
from app.models import Base
from app.services.seed import seed_database


settings = get_settings()
FRONTEND_DIST = PROJECT_ROOT / "frontend" / "dist"


@asynccontextmanager
async def lifespan(_app: FastAPI):
    # Ensure tables exist (safe alongside Alembic migrations) and seed rich Jordanian data idempotently
    async with engine.begin() as conn:
        await conn.run_sync(Base.metadata.create_all)
    async with AsyncSessionLocal() as session:
        await seed_database(session)
    yield
    await engine.dispose()


app = FastAPI(
    title="Mawaidi JO (مواعيدي الأردن) — Unified Scheduling API",
    description=(
        "Enterprise Multi-Sector Appointment & Resource Scheduling Platform for the "
        "Hashemite Kingdom of Jordan (Medical Clinics, Labs, Salons, Auto Care & Services)."
    ),
    version="1.0.0",
    docs_url="/docs",
    redoc_url="/redoc",
    lifespan=lifespan,
)

app.add_middleware(
    CORSMiddleware,
    allow_origins=settings.cors_origins_list,
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)

app.add_exception_handler(AppException, app_exception_handler)
app.include_router(api_router)


@app.get("/health", tags=["System Health"], summary="Healthcheck endpoint")
async def healthcheck() -> dict:
    return {
        "status": "healthy",
        "service": "Mawaidi JO",
        "service_ar": "مواعيدي الأردن",
        "timezone": settings.TIMEZONE,
        "version": "1.0.0",
    }


# Serve compiled React + Vite SPA if frontend/dist exists
if FRONTEND_DIST.exists() and (FRONTEND_DIST / "index.html").exists():
    assets_dir = FRONTEND_DIST / "assets"
    if assets_dir.exists():
        app.mount("/assets", StaticFiles(directory=str(assets_dir)), name="frontend-assets")

    @app.get("/{full_path:path}", include_in_schema=False)
    async def serve_spa(full_path: str):
        if full_path.startswith("api/") or full_path in ("docs", "redoc", "openapi.json"):
            return JSONResponse({"detail": "Not found"}, status_code=404)
        candidate = FRONTEND_DIST / full_path
        if full_path and candidate.is_file():
            return FileResponse(str(candidate))
        return FileResponse(str(FRONTEND_DIST / "index.html"))
