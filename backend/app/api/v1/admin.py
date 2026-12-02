"""Super Admin Command Center API (/api/v1/admin)."""

from typing import Optional

from fastapi import APIRouter, Depends, Query
from sqlalchemy import func, select
from sqlalchemy.ext.asyncio import AsyncSession
from sqlalchemy.orm import selectinload

from app.api.deps import require_roles
from app.core.cache import app_cache
from app.core.database import get_db
from app.core.exceptions import AppException
from app.models import (
    ACTIVE_BOOKING_STATUSES,
    Appointment,
    AppointmentStatus,
    AuditLog,
    Category,
    CategoryField,
    Governorate,
    NotificationOutbox,
    Provider,
    ProviderStatus,
    User,
    UserRole,
)
from app.schemas.admin import (
    AdminCategoryCreateUpdate,
    AdminCategoryFieldCreate,
    AdminOverviewOut,
    AdminProviderStatusUpdate,
    AdminProviderSummaryOut,
    AuditLogOut,
    CategoryStatOut,
    GovernorateStatOut,
    NotificationOutboxOut,
)
from app.schemas.public import CategoryFieldOut, CategoryOut


router = APIRouter(
    prefix="/admin",
    tags=["Super Admin Command Center"],
    dependencies=[Depends(require_roles(UserRole.SUPER_ADMIN.value))],
)


@router.get("/overview", response_model=AdminOverviewOut, summary="Platform-wide KPIs across Jordan governorates & sectors")
async def get_admin_overview(session: AsyncSession = Depends(get_db)) -> AdminOverviewOut:
    total_prov = (await session.execute(select(func.count(Provider.id)))).scalar_one()
    approved_prov = (
        await session.execute(select(func.count(Provider.id)).where(Provider.status == ProviderStatus.APPROVED.value))
    ).scalar_one()
    pending_prov = (
        await session.execute(select(func.count(Provider.id)).where(Provider.status == ProviderStatus.PENDING_REVIEW.value))
    ).scalar_one()
    suspended_prov = (
        await session.execute(select(func.count(Provider.id)).where(Provider.status == ProviderStatus.SUSPENDED.value))
    ).scalar_one()

    total_appts = (await session.execute(select(func.count(Appointment.id)))).scalar_one()
    active_appts = (
        await session.execute(
            select(func.count(Appointment.id)).where(Appointment.status.in_(ACTIVE_BOOKING_STATUSES))
        )
    ).scalar_one()
    completed_appts = (
        await session.execute(
            select(func.count(Appointment.id)).where(Appointment.status == AppointmentStatus.COMPLETED.value)
        )
    ).scalar_one()
    cancelled_appts = (
        await session.execute(
            select(func.count(Appointment.id)).where(
                Appointment.status.in_(
                    [AppointmentStatus.CANCELLED_BY_CUSTOMER.value, AppointmentStatus.CANCELLED_BY_PROVIDER.value]
                )
            )
        )
    ).scalar_one()
    no_show_appts = (
        await session.execute(
            select(func.count(Appointment.id)).where(Appointment.status == AppointmentStatus.NO_SHOW.value)
        )
    ).scalar_one()

    no_show_rate = round((no_show_appts / total_appts) * 100.0, 2) if total_appts > 0 else 0.0
    total_customers = (
        await session.execute(select(func.count(User.id)).where(User.role == UserRole.CUSTOMER.value))
    ).scalar_one()
    total_notifs = (await session.execute(select(func.count(NotificationOutbox.id)))).scalar_one()

    govs = (await session.execute(select(Governorate).order_by(Governorate.sort_order.asc()))).scalars().all()
    gov_prov_counts = dict(
        (await session.execute(select(Provider.governorate_id, func.count(Provider.id)).group_by(Provider.governorate_id))).all()
    )
    gov_appt_counts = dict(
        (
            await session.execute(
                select(Provider.governorate_id, func.count(Appointment.id))
                .join(Appointment, Appointment.provider_id == Provider.id)
                .group_by(Provider.governorate_id)
            )
        ).all()
    )

    cats = (await session.execute(select(Category).order_by(Category.sort_order.asc()))).scalars().all()
    cat_prov_counts = dict(
        (await session.execute(select(Provider.category_id, func.count(Provider.id)).group_by(Provider.category_id))).all()
    )
    cat_appt_counts = dict(
        (
            await session.execute(
                select(Provider.category_id, func.count(Appointment.id))
                .join(Appointment, Appointment.provider_id == Provider.id)
                .group_by(Provider.category_id)
            )
        ).all()
    )

    return AdminOverviewOut(
        total_providers=total_prov,
        approved_providers=approved_prov,
        pending_providers=pending_prov,
        suspended_providers=suspended_prov,
        total_appointments=total_appts,
        active_appointments=active_appts,
        completed_appointments=completed_appts,
        cancelled_appointments=cancelled_appts,
        no_show_appointments=no_show_appts,
        no_show_rate_percent=no_show_rate,
        total_customers=total_customers,
        total_notifications_sent=total_notifs,
        by_governorate=[
            GovernorateStatOut(
                governorate_id=g.id,
                name_ar=g.name_ar,
                name_en=g.name_en,
                providers_count=gov_prov_counts.get(g.id, 0),
                bookings_count=gov_appt_counts.get(g.id, 0),
            )
            for g in govs
        ],
        by_category=[
            CategoryStatOut(
                category_id=c.id,
                name_ar=c.name_ar,
                name_en=c.name_en,
                slug=c.slug,
                providers_count=cat_prov_counts.get(c.id, 0),
                bookings_count=cat_appt_counts.get(c.id, 0),
            )
            for c in cats
        ],
    )


@router.get("/providers", response_model=list[AdminProviderSummaryOut], summary="List all providers across statuses")
async def list_admin_providers(
    status: Optional[str] = Query(default=None),
    session: AsyncSession = Depends(get_db),
) -> list[AdminProviderSummaryOut]:
    stmt = (
        select(Provider)
        .options(
            selectinload(Provider.category),
            selectinload(Provider.governorate),
            selectinload(Provider.area),
            selectinload(Provider.owner),
        )
        .order_by(Provider.id.asc())
    )
    if status:
        stmt = stmt.where(Provider.status == status)
    providers = (await session.execute(stmt)).scalars().all()

    appt_counts = dict(
        (
            await session.execute(
                select(Appointment.provider_id, func.count(Appointment.id)).group_by(Appointment.provider_id)
            )
        ).all()
    )

    return [
        AdminProviderSummaryOut(
            id=p.id,
            name_ar=p.name_ar,
            name_en=p.name_en,
            slug=p.slug,
            category_name_ar=p.category.name_ar,
            governorate_name_ar=p.governorate.name_ar,
            area_name_ar=p.area.name_ar,
            owner_name=p.owner.full_name,
            owner_phone=p.owner.phone,
            status=p.status,
            is_featured=p.is_featured,
            rating_avg=p.rating_avg,
            rating_count=p.rating_count,
            booking_mode=p.booking_mode,
            appointments_count=appt_counts.get(p.id, 0),
            created_at=p.created_at,
        )
        for p in providers
    ]


@router.patch("/providers/{provider_id}/status", response_model=AdminProviderSummaryOut, summary="Approve, suspend, or feature a provider")
async def update_provider_status(
    provider_id: int,
    payload: AdminProviderStatusUpdate,
    admin: User = Depends(require_roles(UserRole.SUPER_ADMIN.value)),
    session: AsyncSession = Depends(get_db),
) -> AdminProviderSummaryOut:
    p = (
        await session.execute(
            select(Provider)
            .options(
                selectinload(Provider.category),
                selectinload(Provider.governorate),
                selectinload(Provider.area),
                selectinload(Provider.owner),
            )
            .where(Provider.id == provider_id)
        )
    ).scalar_one_or_none()
    if not p:
        raise AppException(404, "PROVIDER_NOT_FOUND", "مزود الخدمة غير موجود", "Provider not found")

    old_status = p.status
    p.status = payload.status
    if payload.is_featured is not None:
        p.is_featured = payload.is_featured

    session.add(
        AuditLog(
            actor_user_id=admin.id,
            actor_role=admin.role,
            action="provider.status_updated",
            entity_type="provider",
            entity_id=str(p.id),
            summary_ar=f"تحديث حالة {p.name_ar} من {old_status} إلى {payload.status}",
            summary_en=f"Updated provider {p.name_en} status from {old_status} to {payload.status}",
            payload_json={"note": payload.note, "is_featured": p.is_featured},
        )
    )
    await session.commit()
    app_cache.invalidate_prefix("public:")
    app_cache.invalidate_prefix("providers:")

    cnt = (
        await session.execute(select(func.count(Appointment.id)).where(Appointment.provider_id == p.id))
    ).scalar_one()

    return AdminProviderSummaryOut(
        id=p.id,
        name_ar=p.name_ar,
        name_en=p.name_en,
        slug=p.slug,
        category_name_ar=p.category.name_ar,
        governorate_name_ar=p.governorate.name_ar,
        area_name_ar=p.area.name_ar,
        owner_name=p.owner.full_name,
        owner_phone=p.owner.phone,
        status=p.status,
        is_featured=p.is_featured,
        rating_avg=p.rating_avg,
        rating_count=p.rating_count,
        booking_mode=p.booking_mode,
        appointments_count=cnt,
        created_at=p.created_at,
    )


@router.get("/categories", response_model=list[CategoryOut], summary="List all categories (including inactive)")
async def admin_list_categories(session: AsyncSession = Depends(get_db)) -> list[CategoryOut]:
    cats = (
        await session.execute(
            select(Category).options(selectinload(Category.fields)).order_by(Category.sort_order.asc())
        )
    ).scalars().all()
    counts = dict(
        (
            await session.execute(
                select(Provider.category_id, func.count(Provider.id)).group_by(Provider.category_id)
            )
        ).all()
    )
    return [
        CategoryOut(
            id=c.id,
            name_ar=c.name_ar,
            name_en=c.name_en,
            slug=c.slug,
            icon=c.icon,
            color_hex=c.color_hex,
            description_ar=c.description_ar,
            requires_prep_instructions=c.requires_prep_instructions,
            default_slot_duration_min=c.default_slot_duration_min,
            sort_order=c.sort_order,
            active_provider_count=counts.get(c.id, 0),
            fields=[
                CategoryFieldOut(
                    id=f.id,
                    field_key=f.field_key,
                    label_ar=f.label_ar,
                    label_en=f.label_en,
                    field_type=f.field_type,
                    options_json=f.options_json,
                    is_required=f.is_required,
                )
                for f in c.fields
            ],
        )
        for c in cats
    ]


@router.post("/categories", response_model=CategoryOut, status_code=201, summary="Create new sector category")
async def create_category(
    payload: AdminCategoryCreateUpdate,
    admin: User = Depends(require_roles(UserRole.SUPER_ADMIN.value)),
    session: AsyncSession = Depends(get_db),
) -> CategoryOut:
    exists = (await session.execute(select(Category).where(Category.slug == payload.slug))).scalar_one_or_none()
    if exists:
        raise AppException(409, "SLUG_EXISTS", "معرّف القسم مستخدم مسبقاً", "Category slug already exists")

    cat = Category(**payload.model_dump())
    session.add(cat)
    await session.flush()
    session.add(
        AuditLog(
            actor_user_id=admin.id,
            actor_role=admin.role,
            action="category.created",
            entity_type="category",
            entity_id=str(cat.id),
            summary_ar=f"إضافة قسم جديد: {cat.name_ar}",
            summary_en=f"Created sector category: {cat.name_en}",
        )
    )
    await session.commit()
    app_cache.invalidate_prefix("public:")
    return CategoryOut(
        id=cat.id,
        name_ar=cat.name_ar,
        name_en=cat.name_en,
        slug=cat.slug,
        icon=cat.icon,
        color_hex=cat.color_hex,
        description_ar=cat.description_ar,
        requires_prep_instructions=cat.requires_prep_instructions,
        default_slot_duration_min=cat.default_slot_duration_min,
        sort_order=cat.sort_order,
        active_provider_count=0,
        fields=[],
    )


@router.put("/categories/{category_id}", response_model=CategoryOut, summary="Update sector category")
async def update_category(
    category_id: int,
    payload: AdminCategoryCreateUpdate,
    session: AsyncSession = Depends(get_db),
) -> CategoryOut:
    cat = (
        await session.execute(
            select(Category).options(selectinload(Category.fields)).where(Category.id == category_id)
        )
    ).scalar_one_or_none()
    if not cat:
        raise AppException(404, "CATEGORY_NOT_FOUND", "القسم غير موجود", "Category not found")

    for k, v in payload.model_dump().items():
        setattr(cat, k, v)
    await session.commit()
    app_cache.invalidate_prefix("public:")
    return CategoryOut(
        id=cat.id,
        name_ar=cat.name_ar,
        name_en=cat.name_en,
        slug=cat.slug,
        icon=cat.icon,
        color_hex=cat.color_hex,
        description_ar=cat.description_ar,
        requires_prep_instructions=cat.requires_prep_instructions,
        default_slot_duration_min=cat.default_slot_duration_min,
        sort_order=cat.sort_order,
        active_provider_count=0,
        fields=[
            CategoryFieldOut(
                id=f.id,
                field_key=f.field_key,
                label_ar=f.label_ar,
                label_en=f.label_en,
                field_type=f.field_type,
                options_json=f.options_json,
                is_required=f.is_required,
            )
            for f in cat.fields
        ],
    )


@router.post("/categories/{category_id}/fields", response_model=CategoryFieldOut, status_code=201, summary="Add dynamic metadata field to category")
async def add_category_field(
    category_id: int,
    payload: AdminCategoryFieldCreate,
    session: AsyncSession = Depends(get_db),
) -> CategoryFieldOut:
    cat = (await session.execute(select(Category).where(Category.id == category_id))).scalar_one_or_none()
    if not cat:
        raise AppException(404, "CATEGORY_NOT_FOUND", "القسم غير موجود", "Category not found")

    field = CategoryField(category_id=cat.id, **payload.model_dump())
    session.add(field)
    await session.commit()
    await session.refresh(field)
    app_cache.invalidate_prefix("public:")
    return CategoryFieldOut(
        id=field.id,
        field_key=field.field_key,
        label_ar=field.label_ar,
        label_en=field.label_en,
        field_type=field.field_type,
        options_json=field.options_json,
        is_required=field.is_required,
    )


@router.get("/notifications", response_model=list[NotificationOutboxOut], summary="Inspect WhatsApp/SMS/Email notification outbox")
async def list_notifications(
    channel: Optional[str] = Query(default=None),
    limit: int = Query(default=50, ge=1, le=200),
    session: AsyncSession = Depends(get_db),
) -> list[NotificationOutboxOut]:
    stmt = select(NotificationOutbox).order_by(NotificationOutbox.id.desc()).limit(limit)
    if channel:
        stmt = stmt.where(NotificationOutbox.channel == channel)
    rows = (await session.execute(stmt)).scalars().all()
    return [
        NotificationOutboxOut(
            id=n.id,
            appointment_id=n.appointment_id,
            provider_id=n.provider_id,
            recipient_phone=n.recipient_phone,
            recipient_email=n.recipient_email,
            channel=n.channel,
            event_type=n.event_type,
            message_ar=n.message_ar,
            message_en=n.message_en,
            delivery_status=n.delivery_status,
            created_at=n.created_at,
        )
        for n in rows
    ]


@router.get("/audit-logs", response_model=list[AuditLogOut], summary="Inspect system audit logs")
async def list_audit_logs(
    limit: int = Query(default=50, ge=1, le=200),
    session: AsyncSession = Depends(get_db),
) -> list[AuditLogOut]:
    rows = (
        await session.execute(select(AuditLog).order_by(AuditLog.id.desc()).limit(limit))
    ).scalars().all()
    return [
        AuditLogOut(
            id=a.id,
            actor_user_id=a.actor_user_id,
            actor_role=a.actor_role,
            action=a.action,
            entity_type=a.entity_type,
            entity_id=a.entity_id,
            summary_ar=a.summary_ar,
            summary_en=a.summary_en,
            payload_json=a.payload_json,
            created_at=a.created_at,
        )
        for a in rows
    ]
