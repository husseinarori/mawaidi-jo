"""FastAPI dependencies for authentication, RBAC, provider ownership, API keys, and rate limiting."""

from datetime import datetime, timezone
from typing import Callable, Optional

from fastapi import Depends, Header, Request
from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncSession

from app.core.cache import rate_limiter
from app.core.database import get_db
from app.core.exceptions import AppException
from app.core.security import decode_token, hash_api_key
from app.models import ApiKey, Provider, Resource, User, UserRole


def _extract_bearer_token(authorization: Optional[str]) -> Optional[str]:
    if not authorization:
        return None
    parts = authorization.strip().split(" ", 1)
    if len(parts) == 2 and parts[0].lower() == "bearer":
        return parts[1].strip()
    return None


async def get_current_user_optional(
    authorization: Optional[str] = Header(default=None),
    session: AsyncSession = Depends(get_db),
) -> Optional[User]:
    token = _extract_bearer_token(authorization)
    if not token:
        return None
    payload = decode_token(token)
    if payload.get("type") != "access":
        raise AppException(
            status_code=401,
            code="INVALID_TOKEN_TYPE",
            message_ar="نوع رمز الدخول غير صالح",
            message_en="Invalid access token type",
        )
    user_id = int(payload["sub"])
    user = (await session.execute(select(User).where(User.id == user_id))).scalar_one_or_none()
    if not user or not user.is_active:
        raise AppException(
            status_code=401,
            code="USER_INACTIVE",
            message_ar="الحساب غير نشط أو غير موجود",
            message_en="User account is inactive or missing",
        )
    return user


async def get_current_user(
    user: Optional[User] = Depends(get_current_user_optional),
) -> User:
    if user is None:
        raise AppException(
            status_code=401,
            code="AUTHENTICATION_REQUIRED",
            message_ar="يرجى تسجيل الدخول للوصول إلى هذه الخدمة",
            message_en="Authentication is required",
        )
    return user


def require_roles(*allowed_roles: str) -> Callable:
    async def _checker(user: User = Depends(get_current_user)) -> User:
        if user.role not in allowed_roles:
            raise AppException(
                status_code=403,
                code="FORBIDDEN_ROLE",
                message_ar="ليس لديك صلاحية للوصول إلى هذه الصفحة أو الإجراء",
                message_en="Insufficient permissions for this operation",
            )
        return user

    return _checker


async def get_active_provider_for_user(
    user: User,
    session: AsyncSession,
    provider_id: Optional[int] = None,
) -> Provider:
    """Resolve the Provider managed by the current provider_owner/staff or super_admin."""
    if user.role == UserRole.SUPER_ADMIN.value:
        stmt = select(Provider).order_by(Provider.id.asc())
        if provider_id is not None:
            stmt = stmt.where(Provider.id == provider_id)
        prov = (await session.execute(stmt.limit(1))).scalar_one_or_none()
        if not prov:
            raise AppException(
                status_code=404,
                code="PROVIDER_NOT_FOUND",
                message_ar="لم يتم العثور على مزود الخدمة",
                message_en="Provider not found",
            )
        return prov

    if user.role == UserRole.PROVIDER_OWNER.value:
        stmt = select(Provider).where(Provider.owner_user_id == user.id).order_by(Provider.id.asc())
        if provider_id is not None:
            stmt = stmt.where(Provider.id == provider_id)
        prov = (await session.execute(stmt.limit(1))).scalar_one_or_none()
        if not prov:
            raise AppException(
                status_code=403,
                code="PROVIDER_NOT_OWNED",
                message_ar="لا تملك صلاحية إدارة مزود الخدمة المحدد",
                message_en="You do not own or manage this provider",
            )
        return prov

    if user.role == UserRole.PROVIDER_STAFF.value:
        res = (
            await session.execute(
                select(Resource).where(Resource.staff_user_id == user.id).limit(1)
            )
        ).scalar_one_or_none()
        if res:
            prov = (
                await session.execute(select(Provider).where(Provider.id == res.provider_id))
            ).scalar_one_or_none()
            if prov and (provider_id is None or prov.id == provider_id):
                return prov

    raise AppException(
        status_code=403,
        code="PROVIDER_ACCESS_REQUIRED",
        message_ar="هذا الحساب غير مرتبط بأي مزود خدمة",
        message_en="This account is not linked to a provider",
    )


async def verify_api_key(
    x_api_key: Optional[str] = Header(default=None, alias="X-API-Key"),
    session: AsyncSession = Depends(get_db),
) -> ApiKey:
    if not x_api_key:
        raise AppException(
            status_code=401,
            code="API_KEY_REQUIRED",
            message_ar="مفتاح التكامل البرمجي (X-API-Key) مطلوب",
            message_en="X-API-Key header is required",
        )
    key_hash = hash_api_key(x_api_key.strip())
    api_key = (
        await session.execute(
            select(ApiKey).where(ApiKey.key_hash == key_hash, ApiKey.is_active.is_(True))
        )
    ).scalar_one_or_none()
    if not api_key:
        raise AppException(
            status_code=401,
            code="INVALID_API_KEY",
            message_ar="مفتاح الـ API غير صالح أو معطّل",
            message_en="Invalid or revoked API key",
        )
    api_key.last_used_at = datetime.now(timezone.utc)
    await session.commit()
    return api_key


def rate_limit_dependency(bucket: str, limit_per_minute: int) -> Callable:
    async def _limiter(request: Request) -> None:
        forwarded = request.headers.get("X-Forwarded-For")
        client_ip = (
            forwarded.split(",")[0].strip()
            if forwarded
            else (request.client.host if request.client else "unknown")
        )
        allowed, _remaining, retry_after = rate_limiter.check(
            key=f"{bucket}:{client_ip}",
            limit=limit_per_minute,
            window_seconds=60,
        )
        if not allowed:
            raise AppException(
                status_code=429,
                code="RATE_LIMIT_EXCEEDED",
                message_ar=f"تم تجاوز الحد المسموح من الطلبات، يرجى المحاولة بعد {retry_after} ثانية",
                message_en=f"Rate limit exceeded. Try again in {retry_after} seconds",
                details={"retry_after_seconds": retry_after},
            )

    return _limiter
