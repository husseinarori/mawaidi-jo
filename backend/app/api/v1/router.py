"""Versioned /api/v1 router combining all 6 functional modules."""

from fastapi import APIRouter

from app.api.v1 import admin, auth, bookings, integrations, provider, public


api_router = APIRouter(prefix="/api/v1")
api_router.include_router(public.router)
api_router.include_router(bookings.router)
api_router.include_router(auth.router)
api_router.include_router(provider.router)
api_router.include_router(admin.router)
api_router.include_router(integrations.router)
