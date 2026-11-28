"""Authentication, RBAC & Demo Role Switcher API (/api/v1/auth)."""

from typing import Optional

from fastapi import APIRouter, Depends
from sqlalchemy import or_, select
from sqlalchemy.ext.asyncio import AsyncSession

from app.api.deps import get_current_user
from app.core.config import get_settings
from app.core.database import get_db
from app.core.exceptions import AppException
from app.core.security import (
    create_token,
    format_local_jordan_phone,
    hash_password,
    normalize_jordan_phone,
    verify_password,
)
from app.models import Provider, Resource, User, UserRole
from app.schemas.auth import (
    DemoAccountOut,
    DemoSwitchRequest,
    LoginRequest,
    RegisterRequest,
    TokenResponse,
    UserOut,
)
from app.services.seed import DEMO_ACCOUNTS


settings = get_settings()
router = APIRouter(prefix="/auth", tags=["Authentication & RBAC"])


async def _resolve_user_provider(session: AsyncSession, user: User) -> Optional[Provider]:
    if user.role == UserRole.PROVIDER_OWNER.value:
        return (
            await session.execute(
                select(Provider).where(Provider.owner_user_id == user.id).order_by(Provider.id.asc()).limit(1)
            )
        ).scalar_one_or_none()
    if user.role == UserRole.PROVIDER_STAFF.value:
        res = (
            await session.execute(select(Resource).where(Resource.staff_user_id == user.id).limit(1))
        ).scalar_one_or_none()
        if res:
            return (
                await session.execute(select(Provider).where(Provider.id == res.provider_id))
            ).scalar_one_or_none()
    return None


async def _build_user_out(session: AsyncSession, user: User) -> UserOut:
    prov = await _resolve_user_provider(session, user)
    return UserOut(
        id=user.id,
        full_name=user.full_name,
        phone=user.phone,
        phone_local=format_local_jordan_phone(user.phone),
        email=user.email,
        role=user.role,
        is_active=user.is_active,
        is_verified=user.is_verified,
        provider_id=prov.id if prov else None,
        provider_name_ar=prov.name_ar if prov else None,
        provider_name_en=prov.name_en if prov else None,
    )


async def _issue_tokens(session: AsyncSession, user: User) -> TokenResponse:
    user_out = await _build_user_out(session, user)
    return TokenResponse(
        access_token=create_token(user.id, user.role, token_type="access"),
        refresh_token=create_token(user.id, user.role, token_type="refresh"),
        user=user_out,
    )


@router.post("/register", response_model=TokenResponse, status_code=201, summary="Register customer or provider account")
async def register(
    payload: RegisterRequest,
    session: AsyncSession = Depends(get_db),
) -> TokenResponse:
    norm_phone = normalize_jordan_phone(payload.phone)
    existing = (
        await session.execute(
            select(User).where(
                or_(
                    User.phone == norm_phone,
                    User.email == payload.email if payload.email else False,
                )
            )
        )
    ).scalar_one_or_none()
    if existing:
        raise AppException(
            status_code=409,
            code="USER_ALREADY_EXISTS",
            message_ar="رقم الهاتف أو البريد الإلكتروني مسجل مسبقاً",
            message_en="Phone number or email is already registered",
        )

    user = User(
        full_name=payload.full_name.strip(),
        phone=norm_phone,
        email=payload.email,
        password_hash=hash_password(payload.password),
        role=payload.role,
        is_active=True,
        is_verified=True,
    )
    session.add(user)
    await session.commit()
    await session.refresh(user)
    return await _issue_tokens(session, user)


@router.post("/login", response_model=TokenResponse, summary="Sign in with phone or email + password")
async def login(
    payload: LoginRequest,
    session: AsyncSession = Depends(get_db),
) -> TokenResponse:
    ident = payload.identifier.strip()
    user: Optional[User] = None
    if "@" in ident:
        user = (await session.execute(select(User).where(User.email == ident))).scalar_one_or_none()
    else:
        norm_phone = normalize_jordan_phone(ident)
        user = (await session.execute(select(User).where(User.phone == norm_phone))).scalar_one_or_none()

    if not user or not verify_password(payload.password, user.password_hash):
        raise AppException(
            status_code=401,
            code="INVALID_CREDENTIALS",
            message_ar="بيانات الدخول غير صحيحة",
            message_en="Invalid credentials",
        )
    if not user.is_active:
        raise AppException(
            status_code=403,
            code="ACCOUNT_DISABLED",
            message_ar="تم إيقاف هذا الحساب",
            message_en="This account is disabled",
        )
    return await _issue_tokens(session, user)


@router.get("/me", response_model=UserOut, summary="Get current authenticated user profile")
async def get_me(
    current_user: User = Depends(get_current_user),
    session: AsyncSession = Depends(get_db),
) -> UserOut:
    return await _build_user_out(session, current_user)


@router.get("/demo-accounts", response_model=list[DemoAccountOut], summary="List built-in Jordanian demo accounts")
async def list_demo_accounts(session: AsyncSession = Depends(get_db)) -> list[DemoAccountOut]:
    if not settings.ENABLE_DEMO_AUTH:
        return []
    out: list[DemoAccountOut] = []
    for acc in DEMO_ACCOUNTS:
        prov_name = None
        u = (
            await session.execute(select(User).where(User.email == acc["email"]))
        ).scalar_one_or_none()
        if u:
            prov = await _resolve_user_provider(session, u)
            prov_name = prov.name_ar if prov else None
        out.append(
            DemoAccountOut(
                role_key=acc["role_key"],
                label_ar=acc["label_ar"],
                label_en=acc["label_en"],
                phone=acc["phone"],
                email=acc["email"],
                password=acc["password"],
                role=acc["role"],
                provider_name_ar=prov_name,
            )
        )
    return out


@router.post("/demo-switch", response_model=TokenResponse, summary="One-click Demo Role Switcher for testing portals")
async def demo_switch(
    payload: DemoSwitchRequest,
    session: AsyncSession = Depends(get_db),
) -> TokenResponse:
    if not settings.ENABLE_DEMO_AUTH:
        raise AppException(
            status_code=403,
            code="DEMO_AUTH_DISABLED",
            message_ar="ميزة التبديل التجريبي معطلة في بيئة الإنتاج",
            message_en="Demo role switcher is disabled",
        )
    spec = next((a for a in DEMO_ACCOUNTS if a["role_key"] == payload.role_key), None)
    if not spec:
        raise AppException(
            status_code=404,
            code="DEMO_ROLE_NOT_FOUND",
            message_ar="الحساب التجريبي غير موجود",
            message_en="Demo role not found",
        )
    user = (await session.execute(select(User).where(User.email == spec["email"]))).scalar_one_or_none()
    if not user:
        raise AppException(
            status_code=404,
            code="DEMO_USER_NOT_SEEDED",
            message_ar="الحساب التجريبي غير مهيأ بعد",
            message_en="Demo user not seeded",
        )
    return await _issue_tokens(session, user)
