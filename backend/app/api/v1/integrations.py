"""Integration, API Key Auth & Webhook Simulator API (/api/v1/integrations)."""

from datetime import date, datetime, timezone
import hashlib
import hmac
import json
from typing import Optional

from fastapi import APIRouter, Depends, Query
from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncSession
from sqlalchemy.orm import selectinload

from app.api.deps import require_roles, verify_api_key
from app.core.config import get_settings
from app.core.database import get_db
from app.core.exceptions import AppException
from app.core.security import generate_api_key
from app.models import ApiKey, Provider, ProviderStatus, User, UserRole
from app.schemas.booking import AppointmentOut, BookingCreateRequest
from app.schemas.common import MessageResponse
from app.schemas.integration import (
    ApiKeyCreatedOut,
    ApiKeyCreateRequest,
    ApiKeyOut,
    WebhookTestOut,
    WebhookTestRequest,
)
from app.schemas.public import SlotsResponseOut
from app.services.availability import AvailabilityEngine
from app.services.booking_service import BookingService, _appointment_to_schema


settings = get_settings()
router = APIRouter(prefix="/integrations", tags=["Partner API & Webhooks"])


# --- API Key Management (Super Admin / Provider Owner) ---
@router.get("/api-keys", response_model=list[ApiKeyOut], summary="List API keys")
async def list_api_keys(
    user: User = Depends(require_roles(UserRole.SUPER_ADMIN.value, UserRole.PROVIDER_OWNER.value)),
    session: AsyncSession = Depends(get_db),
) -> list[ApiKeyOut]:
    stmt = select(ApiKey).order_by(ApiKey.id.desc())
    if user.role != UserRole.SUPER_ADMIN.value:
        stmt = stmt.where(ApiKey.owner_user_id == user.id)
    keys = (await session.execute(stmt)).scalars().all()
    return [
        ApiKeyOut(
            id=k.id,
            name=k.name,
            key_prefix=k.key_prefix,
            provider_id=k.provider_id,
            scopes_json=k.scopes_json,
            is_active=k.is_active,
            last_used_at=k.last_used_at,
            created_at=k.created_at,
        )
        for k in keys
    ]


@router.post("/api-keys", response_model=ApiKeyCreatedOut, status_code=201, summary="Generate new X-API-Key")
async def create_api_key(
    payload: ApiKeyCreateRequest,
    user: User = Depends(require_roles(UserRole.SUPER_ADMIN.value, UserRole.PROVIDER_OWNER.value)),
    session: AsyncSession = Depends(get_db),
) -> ApiKeyCreatedOut:
    raw, prefix, key_hash = generate_api_key()
    key = ApiKey(
        name=payload.name.strip(),
        key_prefix=prefix,
        key_hash=key_hash,
        owner_user_id=user.id,
        provider_id=payload.provider_id,
        scopes_json=payload.scopes,
        is_active=True,
    )
    session.add(key)
    await session.commit()
    await session.refresh(key)
    return ApiKeyCreatedOut(
        id=key.id,
        name=key.name,
        key_prefix=key.key_prefix,
        provider_id=key.provider_id,
        scopes_json=key.scopes_json,
        is_active=key.is_active,
        last_used_at=key.last_used_at,
        created_at=key.created_at,
        raw_key=raw,
    )


@router.delete("/api-keys/{key_id}", response_model=MessageResponse, summary="Revoke API key")
async def revoke_api_key(
    key_id: int,
    user: User = Depends(require_roles(UserRole.SUPER_ADMIN.value, UserRole.PROVIDER_OWNER.value)),
    session: AsyncSession = Depends(get_db),
) -> MessageResponse:
    key = (await session.execute(select(ApiKey).where(ApiKey.id == key_id))).scalar_one_or_none()
    if not key:
        raise AppException(404, "API_KEY_NOT_FOUND", "المفتاح غير موجود", "API key not found")
    if user.role != UserRole.SUPER_ADMIN.value and key.owner_user_id != user.id:
        raise AppException(403, "FORBIDDEN", "لا تملك صلاحية إلغاء هذا المفتاح", "Forbidden")
    key.is_active = False
    await session.commit()
    return MessageResponse(message_ar="تم تعطيل مفتاح الربط البرمجي", message_en="API key revoked", id=key.id)


@router.post("/webhooks/test", response_model=WebhookTestOut, summary="Simulate signed outbound webhook payload")
async def test_webhook_dispatch(
    payload: WebhookTestRequest,
    _user: User = Depends(require_roles(UserRole.SUPER_ADMIN.value, UserRole.PROVIDER_OWNER.value)),
) -> WebhookTestOut:
    now = datetime.now(timezone.utc)
    body = {
        "event": payload.event_type,
        "platform": "Mawaidi JO",
        "timestamp": now.isoformat(),
        "data": payload.payload
        or {
            "booking_reference": "MWD-2026-99999",
            "status": "confirmed",
            "provider": "عيادات الشفاء التخصصية - خلدا",
        },
    }
    raw_bytes = json.dumps(body, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    sig = hmac.new(settings.JWT_SECRET_KEY.encode("utf-8"), raw_bytes, hashlib.sha256).hexdigest()

    return WebhookTestOut(
        status="simulated_200_ok",
        simulated_delivery=True,
        timestamp=now,
        headers={
            "Content-Type": "application/json",
            "X-Mawaidi-Event": payload.event_type,
            "X-Mawaidi-Signature": f"sha256={sig}",
        },
        body=body,
    )


# --- External Partner Endpoints authenticated via X-API-Key ---
@router.get("/ping", summary="Verify partner X-API-Key authentication")
async def partner_ping(api_key: ApiKey = Depends(verify_api_key)) -> dict:
    return {
        "status": "ok",
        "key_name": api_key.name,
        "key_prefix": api_key.key_prefix,
        "scopes": api_key.scopes_json,
    }


@router.get("/providers", summary="Partner feed of approved providers")
async def partner_providers(
    api_key: ApiKey = Depends(verify_api_key),
    session: AsyncSession = Depends(get_db),
) -> list[dict]:
    stmt = (
        select(Provider)
        .options(selectinload(Provider.category), selectinload(Provider.area), selectinload(Provider.governorate))
        .where(Provider.status == ProviderStatus.APPROVED.value)
        .order_by(Provider.id.asc())
    )
    if api_key.provider_id is not None:
        stmt = stmt.where(Provider.id == api_key.provider_id)
    rows = (await session.execute(stmt)).scalars().all()
    return [
        {
            "id": p.id,
            "slug": p.slug,
            "name_ar": p.name_ar,
            "name_en": p.name_en,
            "category": p.category.slug,
            "governorate": p.governorate.name_en,
            "area": p.area.name_en,
            "booking_mode": p.booking_mode,
        }
        for p in rows
    ]


@router.get("/providers/{provider_id}/slots", response_model=SlotsResponseOut, summary="Partner real-time slot lookup via X-API-Key")
async def partner_slots(
    provider_id: int,
    target_date: date = Query(..., alias="date"),
    service_id: int = Query(...),
    resource_id: Optional[int] = Query(default=None),
    _api_key: ApiKey = Depends(verify_api_key),
    session: AsyncSession = Depends(get_db),
) -> SlotsResponseOut:
    return await AvailabilityEngine.get_slots(
        session=session,
        provider_id=provider_id,
        service_id=service_id,
        target_date=target_date,
        resource_id=resource_id,
    )


@router.post("/bookings", response_model=AppointmentOut, status_code=201, summary="Create appointment from external partner/WhatsApp bot via X-API-Key")
async def partner_create_booking(
    payload: BookingCreateRequest,
    api_key: ApiKey = Depends(verify_api_key),
    session: AsyncSession = Depends(get_db),
) -> AppointmentOut:
    if api_key.provider_id is not None and api_key.provider_id != payload.provider_id:
        raise AppException(
            403,
            "API_KEY_PROVIDER_MISMATCH",
            "مفتاح التكامل مخصص لمزود خدمة آخر",
            "This API key is scoped to a different provider",
        )
    forced_mobile = payload.model_copy(update={"source": "mobile_api"})
    return await BookingService.create_booking(
        session=session,
        data=forced_mobile,
        customer_user_id=None,
        actor_role="partner_api",
    )


@router.get("/bookings/{reference}", response_model=AppointmentOut, summary="Lookup appointment via X-API-Key")
async def partner_get_booking(
    reference: str,
    _api_key: ApiKey = Depends(verify_api_key),
    session: AsyncSession = Depends(get_db),
) -> AppointmentOut:
    appt = await BookingService.load_appointment_full(session, booking_reference=reference)
    if not appt:
        raise AppException(404, "APPOINTMENT_NOT_FOUND", "الحجز غير موجود", "Appointment not found")
    return _appointment_to_schema(appt)
