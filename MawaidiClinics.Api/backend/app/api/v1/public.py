"""Public Discovery & Search API (/api/v1/public)."""

from datetime import date, datetime
import math
import re
from typing import Optional

from fastapi import APIRouter, Depends, Query
from sqlalchemy import func, select
from sqlalchemy.ext.asyncio import AsyncSession
from sqlalchemy.orm import selectinload

from app.core.cache import app_cache
from app.core.database import get_db
from app.core.exceptions import AppException
from app.models import (
    Area,
    Category,
    Governorate,
    Provider,
    ProviderStatus,
    Resource,
    ResourceService,
    Review,
    Service,
    WeeklySchedule,
)
from app.schemas.public import (
    AreaOut,
    CategoryFieldOut,
    CategoryOut,
    GovernorateOut,
    NextAvailableOut,
    ProviderCardOut,
    ProviderDetailOut,
    ProviderListOut,
    ResourceOut,
    ReviewOut,
    ScheduleBreakOut,
    ServiceOut,
    SlotsResponseOut,
    WeeklyScheduleOut,
)
from app.services.availability import AvailabilityEngine, get_amman_now


router = APIRouter(prefix="/public", tags=["Public Discovery & Search"])


@router.get("/locations", response_model=list[GovernorateOut], summary="List Jordan governorates with areas & provider counts")
async def get_locations(session: AsyncSession = Depends(get_db)) -> list[GovernorateOut]:
    cached = app_cache.get("public:locations")
    if cached is not None:
        return cached

    govs = (
        await session.execute(
            select(Governorate)
            .options(selectinload(Governorate.areas))
            .where(Governorate.is_active.is_(True))
            .order_by(Governorate.sort_order.asc(), Governorate.id.asc())
        )
    ).scalars().all()

    area_counts_rows = (
        await session.execute(
            select(Provider.area_id, func.count(Provider.id))
            .where(Provider.status == ProviderStatus.APPROVED.value)
            .group_by(Provider.area_id)
        )
    ).all()
    area_counts = {aid: cnt for aid, cnt in area_counts_rows}

    gov_counts_rows = (
        await session.execute(
            select(Provider.governorate_id, func.count(Provider.id))
            .where(Provider.status == ProviderStatus.APPROVED.value)
            .group_by(Provider.governorate_id)
        )
    ).all()
    gov_counts = {gid: cnt for gid, cnt in gov_counts_rows}

    res: list[GovernorateOut] = []
    for g in govs:
        active_areas = [
            AreaOut(
                id=a.id,
                governorate_id=a.governorate_id,
                name_ar=a.name_ar,
                name_en=a.name_en,
                slug=a.slug,
                provider_count=area_counts.get(a.id, 0),
            )
            for a in sorted(g.areas, key=lambda x: x.name_ar)
            if a.is_active
        ]
        res.append(
            GovernorateOut(
                id=g.id,
                name_ar=g.name_ar,
                name_en=g.name_en,
                slug=g.slug,
                sort_order=g.sort_order,
                provider_count=gov_counts.get(g.id, 0),
                areas=active_areas,
            )
        )

    app_cache.set("public:locations", res, ttl=30)
    return res


@router.get("/categories", response_model=list[CategoryOut], summary="List service sectors and dynamic metadata schemas")
async def get_categories(session: AsyncSession = Depends(get_db)) -> list[CategoryOut]:
    cached = app_cache.get("public:categories")
    if cached is not None:
        return cached

    cats = (
        await session.execute(
            select(Category)
            .options(selectinload(Category.fields))
            .where(Category.is_active.is_(True))
            .order_by(Category.sort_order.asc(), Category.id.asc())
        )
    ).scalars().all()

    counts_rows = (
        await session.execute(
            select(Provider.category_id, func.count(Provider.id))
            .where(Provider.status == ProviderStatus.APPROVED.value)
            .group_by(Provider.category_id)
        )
    ).all()
    counts_map = {cid: cnt for cid, cnt in counts_rows}

    res = [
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
            active_provider_count=counts_map.get(c.id, 0),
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
    app_cache.set("public:categories", res, ttl=30)
    return res


def _build_provider_card(
    p: Provider,
    next_avail: Optional[NextAvailableOut],
) -> ProviderCardOut:
    active_services = [s for s in p.services if s.is_active]
    prices = [s.price_jod for s in active_services if s.price_jod is not None]
    active_resources = [r for r in p.resources if r.is_active]

    return ProviderCardOut(
        id=p.id,
        name_ar=p.name_ar,
        name_en=p.name_en,
        slug=p.slug,
        bio_ar=p.bio_ar,
        address_text_ar=p.address_text_ar,
        landmark_ar=p.landmark_ar,
        category_id=p.category_id,
        category_name_ar=p.category.name_ar,
        category_name_en=p.category.name_en,
        category_slug=p.category.slug,
        category_color=p.category.color_hex,
        governorate_id=p.governorate_id,
        governorate_name_ar=p.governorate.name_ar,
        governorate_name_en=p.governorate.name_en,
        area_id=p.area_id,
        area_name_ar=p.area.name_ar,
        area_name_en=p.area.name_en,
        phone_primary=p.phone_primary,
        phone_whatsapp=p.phone_whatsapp,
        rating_avg=p.rating_avg,
        rating_count=p.rating_count,
        booking_mode=p.booking_mode,
        is_featured=p.is_featured,
        price_min_jod=min(prices) if prices else None,
        price_max_jod=max(prices) if prices else None,
        services_count=len(active_services),
        resources_count=len(active_resources),
        metadata_json=p.metadata_json or {},
        next_available=next_avail,
    )


def _normalize_search_text(text: str) -> str:
    """Normalize Arabic alef/taa/tashkeel variants and ASCII case for forgiving Jordan search."""
    if not text:
        return ""
    s = re.sub(r"[\u064B-\u065F\u0670]", "", text.lower().strip())
    return (
        s.replace("أ", "ا")
        .replace("إ", "ا")
        .replace("آ", "ا")
        .replace("ى", "ي")
        .replace("ة", "ه")
    )


def _matches_query(p: Provider, query: str) -> bool:
    tokens = _normalize_search_text(query).split()
    if not tokens:
        return True
    parts = [
        p.name_ar,
        p.name_en,
        p.bio_ar,
        p.address_text_ar,
        p.area.name_ar if p.area else "",
        p.area.name_en if p.area else "",
        p.governorate.name_ar if p.governorate else "",
        p.governorate.name_en if p.governorate else "",
    ]
    for s in p.services:
        if s.is_active:
            parts.append(s.name_ar)
            parts.append(s.name_en)
    haystack = _normalize_search_text(" ".join(parts))

    for tok in tokens:
        if tok in haystack:
            continue
        if tok.startswith("ال") and len(tok) > 3 and tok[2:] in haystack:
            continue
        return False
    return True


@router.get("/providers", response_model=ProviderListOut, summary="Search and filter providers across Jordan")
async def search_providers(
    governorate_id: Optional[int] = Query(default=None),
    area_id: Optional[int] = Query(default=None),
    category_slug: Optional[str] = Query(default=None),
    q: Optional[str] = Query(default=None),
    min_rating: Optional[float] = Query(default=None, ge=0, le=5),
    available_today: bool = Query(default=False),
    sort: str = Query(default="featured", pattern="^(featured|rating|nearest_availability)$"),
    page: int = Query(default=1, ge=1),
    page_size: int = Query(default=12, ge=1, le=50),
    session: AsyncSession = Depends(get_db),
) -> ProviderListOut:
    stmt = (
        select(Provider)
        .options(
            selectinload(Provider.category),
            selectinload(Provider.governorate),
            selectinload(Provider.area),
            selectinload(Provider.services),
            selectinload(Provider.resources),
        )
        .where(Provider.status == ProviderStatus.APPROVED.value)
    )

    if governorate_id is not None:
        stmt = stmt.where(Provider.governorate_id == governorate_id)
    if area_id is not None:
        stmt = stmt.where(Provider.area_id == area_id)
    if category_slug:
        stmt = stmt.join(Provider.category).where(Category.slug == category_slug.strip())
    if min_rating is not None:
        stmt = stmt.where(Provider.rating_avg >= min_rating)

    providers = (await session.execute(stmt)).scalars().all()
    if q and q.strip():
        providers = [p for p in providers if _matches_query(p, q)]
    now_amman = get_amman_now()
    today_amman = now_amman.date()

    cards: list[ProviderCardOut] = []
    for p in providers:
        nxt = await AvailabilityEngine.find_next_available(
            session, p.id, days_ahead=14, now_override=now_amman
        )
        if available_today and (nxt is None or nxt.date != today_amman):
            continue
        cards.append(_build_provider_card(p, nxt))

    if sort == "rating":
        cards.sort(key=lambda c: (-c.rating_avg, -c.rating_count, c.id))
    elif sort == "nearest_availability":
        cards.sort(
            key=lambda c: (
                0 if c.next_available else 1,
                c.next_available.date if c.next_available else date.max,
                c.next_available.start_time if c.next_available else datetime.max.time(),
                -c.rating_avg,
            )
        )
    else:
        cards.sort(key=lambda c: (0 if c.is_featured else 1, -c.rating_avg, c.id))

    total = len(cards)
    total_pages = max(1, math.ceil(total / page_size))
    start_idx = (page - 1) * page_size
    paginated = cards[start_idx : start_idx + page_size]

    return ProviderListOut(
        items=paginated,
        total=total,
        page=page,
        page_size=page_size,
        total_pages=total_pages,
    )


@router.get("/providers/{slug_or_id}", response_model=ProviderDetailOut, summary="Get complete provider profile")
async def get_provider_detail(
    slug_or_id: str,
    session: AsyncSession = Depends(get_db),
) -> ProviderDetailOut:
    stmt = select(Provider).options(
        selectinload(Provider.category),
        selectinload(Provider.governorate),
        selectinload(Provider.area),
        selectinload(Provider.services),
        selectinload(Provider.resources).selectinload(Resource.resource_services),
        selectinload(Provider.weekly_schedules).selectinload(WeeklySchedule.breaks),
        selectinload(Provider.reviews),
    )
    if slug_or_id.isdigit():
        stmt = stmt.where(Provider.id == int(slug_or_id))
    else:
        stmt = stmt.where(Provider.slug == slug_or_id)

    p = (await session.execute(stmt)).scalar_one_or_none()
    if not p or p.status != ProviderStatus.APPROVED.value:
        raise AppException(
            status_code=404,
            code="PROVIDER_NOT_FOUND",
            message_ar="مزود الخدمة غير موجود",
            message_en="Provider not found",
        )

    nxt = await AvailabilityEngine.find_next_available(session, p.id, days_ahead=14)
    card = _build_provider_card(p, nxt)

    services_out = [
        ServiceOut(
            id=s.id,
            provider_id=s.provider_id,
            name_ar=s.name_ar,
            name_en=s.name_en,
            description_ar=s.description_ar,
            duration_minutes=s.duration_minutes,
            price_jod=s.price_jod,
            prep_instructions_ar=s.prep_instructions_ar,
            is_active=s.is_active,
        )
        for s in sorted(p.services, key=lambda x: x.id)
        if s.is_active
    ]
    resources_out = [
        ResourceOut(
            id=r.id,
            provider_id=r.provider_id,
            name_ar=r.name_ar,
            name_en=r.name_en,
            title_ar=r.title_ar,
            specialty_ar=r.specialty_ar,
            avatar_url=r.avatar_url,
            capacity_per_slot=r.capacity_per_slot,
            is_active=r.is_active,
            service_ids=[rs.service_id for rs in r.resource_services],
        )
        for r in sorted(p.resources, key=lambda x: x.id)
        if r.is_active
    ]
    sched_out = [
        WeeklyScheduleOut(
            id=ws.id,
            resource_id=ws.resource_id,
            day_of_week=ws.day_of_week,
            start_time=ws.start_time,
            end_time=ws.end_time,
            is_working_day=ws.is_working_day,
            breaks=[
                ScheduleBreakOut(
                    id=b.id,
                    break_start=b.break_start,
                    break_end=b.break_end,
                    label_ar=b.label_ar,
                )
                for b in ws.breaks
            ],
        )
        for ws in sorted(p.weekly_schedules, key=lambda x: (x.resource_id or 0, x.day_of_week))
    ]
    reviews_out = [
        ReviewOut(
            id=rv.id,
            customer_name=rv.customer_name,
            rating=rv.rating,
            comment=rv.comment,
            created_at=rv.created_at,
        )
        for rv in sorted(p.reviews, key=lambda x: x.created_at, reverse=True)
    ]

    return ProviderDetailOut(
        **card.model_dump(),
        latitude=p.latitude,
        longitude=p.longitude,
        cancellation_window_hours=p.cancellation_window_hours,
        max_advance_booking_days=p.max_advance_booking_days,
        buffer_minutes_between_slots=p.buffer_minutes_between_slots,
        status=p.status,
        services=services_out,
        resources=resources_out,
        weekly_schedules=sched_out,
        reviews=reviews_out,
    )


@router.get("/providers/{provider_id}/slots", response_model=SlotsResponseOut, summary="Get real-time bookable time slots")
async def get_provider_slots(
    provider_id: int,
    target_date: date = Query(..., alias="date"),
    service_id: int = Query(...),
    resource_id: Optional[int] = Query(default=None),
    session: AsyncSession = Depends(get_db),
) -> SlotsResponseOut:
    return await AvailabilityEngine.get_slots(
        session=session,
        provider_id=provider_id,
        service_id=service_id,
        target_date=target_date,
        resource_id=resource_id,
    )


@router.get("/providers/{provider_id}/next-available", response_model=Optional[NextAvailableOut], summary="Find earliest available slot in next 14 days")
async def get_next_available_slot(
    provider_id: int,
    service_id: Optional[int] = Query(default=None),
    resource_id: Optional[int] = Query(default=None),
    session: AsyncSession = Depends(get_db),
) -> Optional[NextAvailableOut]:
    return await AvailabilityEngine.find_next_available(
        session=session,
        provider_id=provider_id,
        service_id=service_id,
        resource_id=resource_id,
        days_ahead=14,
    )
