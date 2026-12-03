"""Provider Operations Portal API (/api/v1/provider)."""

from datetime import date, time
from typing import Optional

from fastapi import APIRouter, Depends, Query
from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncSession
from sqlalchemy.orm import selectinload

from app.api.deps import get_active_provider_for_user, require_roles
from app.core.cache import app_cache
from app.core.database import get_db
from app.core.exceptions import AppException
from app.core.security import normalize_jordan_phone
from app.models import (
    ACTIVE_BOOKING_STATUSES,
    NON_BLOCKING_STATUSES,
    Appointment,
    AppointmentSource,
    AppointmentStatus,
    AppointmentStatusLog,
    BlockedPeriod,
    Provider,
    Resource,
    ResourceService,
    ScheduleBreak,
    Service,
    User,
    UserRole,
    WeeklySchedule,
)
from app.schemas.booking import AppointmentOut, BookingCreateRequest
from app.schemas.common import MessageResponse
from app.schemas.provider import (
    AppointmentStatusUpdateRequest,
    BlockedPeriodCreateRequest,
    BlockedPeriodOut,
    ProviderDashboardStatsOut,
    ProviderSettingsUpdateRequest,
    ResourceIn,
    ResourceUtilizationOut,
    SchedulesBulkUpdateRequest,
    ServiceIn,
    WalkInCreateRequest,
)
from app.schemas.public import (
    ResourceOut,
    ScheduleBreakOut,
    ServiceOut,
    WeeklyScheduleOut,
)
from app.services.availability import get_amman_now, time_to_minutes, to_jordan_day_of_week
from app.services.booking_service import BookingService, _appointment_to_schema
from app.services.notification_service import NotificationService


router = APIRouter(prefix="/provider", tags=["Provider Operations Portal"])

PROVIDER_ROLES = (
    UserRole.PROVIDER_OWNER.value,
    UserRole.PROVIDER_STAFF.value,
    UserRole.SUPER_ADMIN.value,
)


@router.get("/dashboard/stats", response_model=ProviderDashboardStatsOut, summary="Provider daily operational KPIs & utilization")
async def get_dashboard_stats(
    target_date: Optional[date] = Query(default=None, alias="date"),
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(*PROVIDER_ROLES)),
    session: AsyncSession = Depends(get_db),
) -> ProviderDashboardStatsOut:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    now_amman = get_amman_now()
    the_date = target_date or now_amman.date()

    appts = (
        await session.execute(
            select(Appointment)
            .options(
                selectinload(Appointment.provider).selectinload(Provider.area),
                selectinload(Appointment.provider).selectinload(Provider.governorate),
                selectinload(Appointment.resource),
                selectinload(Appointment.service),
                selectinload(Appointment.review),
                selectinload(Appointment.status_logs),
            )
            .where(
                Appointment.provider_id == provider.id,
                Appointment.appointment_date == the_date,
            )
            .order_by(Appointment.start_time.asc())
        )
    ).scalars().all()

    resources = (
        await session.execute(
            select(Resource).where(Resource.provider_id == provider.id, Resource.is_active.is_(True))
        )
    ).scalars().all()

    dow = to_jordan_day_of_week(the_date)
    sched_rows = (
        await session.execute(
            select(WeeklySchedule)
            .options(selectinload(WeeklySchedule.breaks))
            .where(WeeklySchedule.provider_id == provider.id, WeeklySchedule.day_of_week == dow)
        )
    ).scalars().all()
    default_sched = next((s for s in sched_rows if s.resource_id is None), None)
    res_sched_map = {s.resource_id: s for s in sched_rows if s.resource_id is not None}

    total_available_minutes = 0
    for r in resources:
        sched = res_sched_map.get(r.id, default_sched)
        if sched and sched.is_working_day:
            work_min = max(0, time_to_minutes(sched.end_time) - time_to_minutes(sched.start_time))
            brk_min = sum(
                max(0, time_to_minutes(b.break_end) - time_to_minutes(b.break_start))
                for b in sched.breaks
            )
            total_available_minutes += max(0, work_min - brk_min) * max(1, r.capacity_per_slot)

    counts = {s.value: 0 for s in AppointmentStatus}
    booked_minutes = 0
    est_revenue = 0.0
    res_booked_map: dict[int, tuple[int, int]] = {r.id: (0, 0) for r in resources}

    for a in appts:
        counts[a.status] = counts.get(a.status, 0) + 1
        if a.status not in NON_BLOCKING_STATUSES:
            booked_minutes += a.total_duration_minutes
            est_revenue += float(a.price_jod or 0.0)
            c_cnt, c_min = res_booked_map.get(a.resource_id, (0, 0))
            res_booked_map[a.resource_id] = (c_cnt + 1, c_min + a.total_duration_minutes)

    util_pct = (
        min(100.0, round((booked_minutes / total_available_minutes) * 100.0, 1))
        if total_available_minutes > 0
        else 0.0
    )

    upcoming = [
        _appointment_to_schema(a, now_override=now_amman)
        for a in appts
        if a.status in ACTIVE_BOOKING_STATUSES
    ]

    return ProviderDashboardStatsOut(
        provider_id=provider.id,
        provider_name_ar=provider.name_ar,
        provider_name_en=provider.name_en,
        date=the_date,
        today_total=len(appts),
        today_confirmed=counts[AppointmentStatus.CONFIRMED.value],
        today_pending=counts[AppointmentStatus.PENDING.value],
        today_checked_in=counts[AppointmentStatus.CHECKED_IN.value],
        today_in_progress=counts[AppointmentStatus.IN_PROGRESS.value],
        today_completed=counts[AppointmentStatus.COMPLETED.value],
        today_cancelled=(
            counts[AppointmentStatus.CANCELLED_BY_CUSTOMER.value]
            + counts[AppointmentStatus.CANCELLED_BY_PROVIDER.value]
        ),
        today_no_show=counts[AppointmentStatus.NO_SHOW.value],
        utilization_percent=util_pct,
        estimated_revenue_jod=round(est_revenue, 2),
        upcoming_appointments=upcoming,
        resource_utilization=[
            ResourceUtilizationOut(
                resource_id=r.id,
                name_ar=r.name_ar,
                name_en=r.name_en,
                bookings_count=res_booked_map.get(r.id, (0, 0))[0],
                booked_minutes=res_booked_map.get(r.id, (0, 0))[1],
            )
            for r in resources
        ],
    )


@router.get("/appointments", response_model=list[AppointmentOut], summary="List provider appointments with filters")
async def list_provider_appointments(
    target_date: Optional[date] = Query(default=None, alias="date"),
    date_from: Optional[date] = Query(default=None),
    date_to: Optional[date] = Query(default=None),
    resource_id: Optional[int] = Query(default=None),
    status: Optional[str] = Query(default=None),
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(*PROVIDER_ROLES)),
    session: AsyncSession = Depends(get_db),
) -> list[AppointmentOut]:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    stmt = (
        select(Appointment)
        .options(
            selectinload(Appointment.provider).selectinload(Provider.area),
            selectinload(Appointment.provider).selectinload(Provider.governorate),
            selectinload(Appointment.resource),
            selectinload(Appointment.service),
            selectinload(Appointment.review),
            selectinload(Appointment.status_logs),
        )
        .where(Appointment.provider_id == provider.id)
    )
    if target_date is not None:
        stmt = stmt.where(Appointment.appointment_date == target_date)
    if date_from is not None:
        stmt = stmt.where(Appointment.appointment_date >= date_from)
    if date_to is not None:
        stmt = stmt.where(Appointment.appointment_date <= date_to)
    if resource_id is not None:
        stmt = stmt.where(Appointment.resource_id == resource_id)
    if status:
        stmt = stmt.where(Appointment.status == status)

    stmt = stmt.order_by(Appointment.appointment_date.asc(), Appointment.start_time.asc())
    rows = (await session.execute(stmt)).scalars().all()
    return [_appointment_to_schema(a) for a in rows]


@router.post("/appointments/walk-in", response_model=AppointmentOut, status_code=201, summary="Create walk-in appointment from reception panel")
async def create_walk_in_appointment(
    payload: WalkInCreateRequest,
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(*PROVIDER_ROLES)),
    session: AsyncSession = Depends(get_db),
) -> AppointmentOut:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    req = BookingCreateRequest(
        provider_id=provider.id,
        service_id=payload.service_id,
        resource_id=payload.resource_id,
        appointment_date=payload.appointment_date,
        start_time=payload.start_time,
        customer_name=payload.customer_name,
        customer_phone=payload.customer_phone,
        customer_notes=payload.customer_notes,
        source=AppointmentSource.WALK_IN_PANEL.value,
    )
    return await BookingService.create_booking(
        session=session,
        data=req,
        customer_user_id=None,
        actor_role=user.role,
    )


ACTION_TO_STATUS = {
    "confirm": AppointmentStatus.CONFIRMED.value,
    "check_in": AppointmentStatus.CHECKED_IN.value,
    "start": AppointmentStatus.IN_PROGRESS.value,
    "complete": AppointmentStatus.COMPLETED.value,
    "no_show": AppointmentStatus.NO_SHOW.value,
    "cancel": AppointmentStatus.CANCELLED_BY_PROVIDER.value,
}


@router.patch("/appointments/{appointment_id}/status", response_model=AppointmentOut, summary="Advance appointment status")
async def update_appointment_status(
    appointment_id: int,
    payload: AppointmentStatusUpdateRequest,
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(*PROVIDER_ROLES)),
    session: AsyncSession = Depends(get_db),
) -> AppointmentOut:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    appt = await BookingService.load_appointment_full(session, appointment_id=appointment_id)
    if not appt or appt.provider_id != provider.id:
        raise AppException(
            status_code=404,
            code="APPOINTMENT_NOT_FOUND",
            message_ar="الموعد غير موجود لدى هذا المزود",
            message_en="Appointment not found for this provider",
        )

    new_status = ACTION_TO_STATUS[payload.action]
    old_status = appt.status
    if old_status in (
        AppointmentStatus.COMPLETED.value,
        AppointmentStatus.CANCELLED_BY_CUSTOMER.value,
        AppointmentStatus.CANCELLED_BY_PROVIDER.value,
    ):
        raise AppException(
            status_code=400,
            code="INVALID_STATUS_TRANSITION",
            message_ar="لا يمكن تغيير حالة موعد منتهٍ أو ملغى",
            message_en="Cannot change status of an already finalized appointment",
        )

    appt.status = new_status
    if new_status == AppointmentStatus.CANCELLED_BY_PROVIDER.value and payload.note:
        appt.cancellation_reason = payload.note

    session.add(
        AppointmentStatusLog(
            appointment_id=appt.id,
            old_status=old_status,
            new_status=new_status,
            changed_by_role=user.role,
            note=payload.note or f"تحديث الحالة إلى {new_status}",
        )
    )

    if new_status == AppointmentStatus.CONFIRMED.value:
        await NotificationService.dispatch_booking_event(
            session, "booking_confirmed", appt, provider, channel="whatsapp"
        )
    elif new_status == AppointmentStatus.CANCELLED_BY_PROVIDER.value:
        await NotificationService.dispatch_booking_event(
            session, "booking_cancelled", appt, provider, channel="whatsapp"
        )
    elif new_status == AppointmentStatus.COMPLETED.value:
        await NotificationService.dispatch_booking_event(
            session, "booking_completed", appt, provider, channel="whatsapp"
        )

    await session.commit()
    app_cache.invalidate_prefix(f"slots:{provider.id}")
    app_cache.invalidate_prefix("providers:")
    refreshed = await BookingService.load_appointment_full(session, appointment_id=appt.id)
    assert refreshed is not None
    return _appointment_to_schema(refreshed)


# --- Provider Services CRUD ---
@router.get("/services", response_model=list[ServiceOut], summary="List provider services")
async def list_services(
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(*PROVIDER_ROLES)),
    session: AsyncSession = Depends(get_db),
) -> list[ServiceOut]:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    rows = (
        await session.execute(
            select(Service).where(Service.provider_id == provider.id).order_by(Service.id.asc())
        )
    ).scalars().all()
    return [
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
        for s in rows
    ]


@router.post("/services", response_model=ServiceOut, status_code=201, summary="Create service and link to active resources")
async def create_service(
    payload: ServiceIn,
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(UserRole.PROVIDER_OWNER.value, UserRole.SUPER_ADMIN.value)),
    session: AsyncSession = Depends(get_db),
) -> ServiceOut:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    svc = Service(
        provider_id=provider.id,
        name_ar=payload.name_ar.strip(),
        name_en=payload.name_en.strip(),
        description_ar=payload.description_ar.strip(),
        duration_minutes=payload.duration_minutes,
        price_jod=payload.price_jod,
        prep_instructions_ar=payload.prep_instructions_ar,
        is_active=payload.is_active,
    )
    session.add(svc)
    await session.flush()

    resources = (
        await session.execute(select(Resource).where(Resource.provider_id == provider.id))
    ).scalars().all()
    for r in resources:
        session.add(ResourceService(resource_id=r.id, service_id=svc.id))

    await session.commit()
    app_cache.invalidate_prefix("providers:")
    return ServiceOut(
        id=svc.id,
        provider_id=svc.provider_id,
        name_ar=svc.name_ar,
        name_en=svc.name_en,
        description_ar=svc.description_ar,
        duration_minutes=svc.duration_minutes,
        price_jod=svc.price_jod,
        prep_instructions_ar=svc.prep_instructions_ar,
        is_active=svc.is_active,
    )


@router.put("/services/{service_id}", response_model=ServiceOut, summary="Update service")
async def update_service(
    service_id: int,
    payload: ServiceIn,
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(UserRole.PROVIDER_OWNER.value, UserRole.SUPER_ADMIN.value)),
    session: AsyncSession = Depends(get_db),
) -> ServiceOut:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    svc = (
        await session.execute(
            select(Service).where(Service.id == service_id, Service.provider_id == provider.id)
        )
    ).scalar_one_or_none()
    if not svc:
        raise AppException(404, "SERVICE_NOT_FOUND", "الخدمة غير موجودة", "Service not found")

    svc.name_ar = payload.name_ar.strip()
    svc.name_en = payload.name_en.strip()
    svc.description_ar = payload.description_ar.strip()
    svc.duration_minutes = payload.duration_minutes
    svc.price_jod = payload.price_jod
    svc.prep_instructions_ar = payload.prep_instructions_ar
    svc.is_active = payload.is_active
    await session.commit()
    app_cache.invalidate_prefix("providers:")
    return ServiceOut(
        id=svc.id,
        provider_id=svc.provider_id,
        name_ar=svc.name_ar,
        name_en=svc.name_en,
        description_ar=svc.description_ar,
        duration_minutes=svc.duration_minutes,
        price_jod=svc.price_jod,
        prep_instructions_ar=svc.prep_instructions_ar,
        is_active=svc.is_active,
    )


@router.delete("/services/{service_id}", response_model=MessageResponse, summary="Deactivate service")
async def delete_service(
    service_id: int,
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(UserRole.PROVIDER_OWNER.value, UserRole.SUPER_ADMIN.value)),
    session: AsyncSession = Depends(get_db),
) -> MessageResponse:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    svc = (
        await session.execute(
            select(Service).where(Service.id == service_id, Service.provider_id == provider.id)
        )
    ).scalar_one_or_none()
    if not svc:
        raise AppException(404, "SERVICE_NOT_FOUND", "الخدمة غير موجودة", "Service not found")
    svc.is_active = False
    await session.commit()
    app_cache.invalidate_prefix("providers:")
    return MessageResponse(message_ar="تم إيقاف الخدمة بنجاح", message_en="Service deactivated", id=svc.id)


# --- Provider Resources CRUD ---
@router.get("/resources", response_model=list[ResourceOut], summary="List provider specialists/rooms/bays")
async def list_resources(
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(*PROVIDER_ROLES)),
    session: AsyncSession = Depends(get_db),
) -> list[ResourceOut]:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    rows = (
        await session.execute(
            select(Resource)
            .options(selectinload(Resource.resource_services))
            .where(Resource.provider_id == provider.id)
            .order_by(Resource.id.asc())
        )
    ).scalars().all()
    return [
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
        for r in rows
    ]


@router.post("/resources", response_model=ResourceOut, status_code=201, summary="Add specialist, room, chair, or service bay")
async def create_resource(
    payload: ResourceIn,
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(UserRole.PROVIDER_OWNER.value, UserRole.SUPER_ADMIN.value)),
    session: AsyncSession = Depends(get_db),
) -> ResourceOut:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    res = Resource(
        provider_id=provider.id,
        name_ar=payload.name_ar.strip(),
        name_en=payload.name_en.strip(),
        title_ar=payload.title_ar.strip(),
        specialty_ar=payload.specialty_ar.strip(),
        capacity_per_slot=payload.capacity_per_slot,
        is_active=payload.is_active,
    )
    session.add(res)
    await session.flush()

    svc_ids = payload.service_ids
    if not svc_ids:
        svc_ids = (
            await session.execute(select(Service.id).where(Service.provider_id == provider.id))
        ).scalars().all()
    for sid in svc_ids:
        session.add(ResourceService(resource_id=res.id, service_id=sid))

    await session.commit()
    app_cache.invalidate_prefix("providers:")
    return ResourceOut(
        id=res.id,
        provider_id=res.provider_id,
        name_ar=res.name_ar,
        name_en=res.name_en,
        title_ar=res.title_ar,
        specialty_ar=res.specialty_ar,
        avatar_url=res.avatar_url,
        capacity_per_slot=res.capacity_per_slot,
        is_active=res.is_active,
        service_ids=list(svc_ids),
    )


@router.put("/resources/{resource_id}", response_model=ResourceOut, summary="Update specialist/resource")
async def update_resource(
    resource_id: int,
    payload: ResourceIn,
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(UserRole.PROVIDER_OWNER.value, UserRole.SUPER_ADMIN.value)),
    session: AsyncSession = Depends(get_db),
) -> ResourceOut:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    res = (
        await session.execute(
            select(Resource)
            .options(selectinload(Resource.resource_services))
            .where(Resource.id == resource_id, Resource.provider_id == provider.id)
        )
    ).scalar_one_or_none()
    if not res:
        raise AppException(404, "RESOURCE_NOT_FOUND", "المختص غير موجود", "Resource not found")

    res.name_ar = payload.name_ar.strip()
    res.name_en = payload.name_en.strip()
    res.title_ar = payload.title_ar.strip()
    res.specialty_ar = payload.specialty_ar.strip()
    res.capacity_per_slot = payload.capacity_per_slot
    res.is_active = payload.is_active

    if payload.service_ids:
        for existing_rs in list(res.resource_services):
            await session.delete(existing_rs)
        await session.flush()
        for sid in payload.service_ids:
            session.add(ResourceService(resource_id=res.id, service_id=sid))

    await session.commit()
    app_cache.invalidate_prefix("providers:")
    return ResourceOut(
        id=res.id,
        provider_id=res.provider_id,
        name_ar=res.name_ar,
        name_en=res.name_en,
        title_ar=res.title_ar,
        specialty_ar=res.specialty_ar,
        avatar_url=res.avatar_url,
        capacity_per_slot=res.capacity_per_slot,
        is_active=res.is_active,
        service_ids=payload.service_ids or [rs.service_id for rs in res.resource_services],
    )


@router.delete("/resources/{resource_id}", response_model=MessageResponse, summary="Deactivate resource")
async def delete_resource(
    resource_id: int,
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(UserRole.PROVIDER_OWNER.value, UserRole.SUPER_ADMIN.value)),
    session: AsyncSession = Depends(get_db),
) -> MessageResponse:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    res = (
        await session.execute(
            select(Resource).where(Resource.id == resource_id, Resource.provider_id == provider.id)
        )
    ).scalar_one_or_none()
    if not res:
        raise AppException(404, "RESOURCE_NOT_FOUND", "المختص غير موجود", "Resource not found")
    res.is_active = False
    await session.commit()
    app_cache.invalidate_prefix("providers:")
    return MessageResponse(message_ar="تم إيقاف المختص بنجاح", message_en="Resource deactivated", id=res.id)


# --- Schedules & Breaks ---
@router.get("/schedules", response_model=list[WeeklyScheduleOut], summary="Get provider weekly schedules & breaks")
async def get_schedules(
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(*PROVIDER_ROLES)),
    session: AsyncSession = Depends(get_db),
) -> list[WeeklyScheduleOut]:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    rows = (
        await session.execute(
            select(WeeklySchedule)
            .options(selectinload(WeeklySchedule.breaks))
            .where(WeeklySchedule.provider_id == provider.id)
            .order_by(WeeklySchedule.resource_id.asc(), WeeklySchedule.day_of_week.asc())
        )
    ).scalars().all()
    return [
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
        for ws in rows
    ]


@router.put("/schedules", response_model=list[WeeklyScheduleOut], summary="Update weekly schedules & breaks")
async def update_schedules(
    payload: SchedulesBulkUpdateRequest,
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(UserRole.PROVIDER_OWNER.value, UserRole.SUPER_ADMIN.value)),
    session: AsyncSession = Depends(get_db),
) -> list[WeeklyScheduleOut]:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)

    for item in payload.schedules:
        if item.is_working_day and item.start_time >= item.end_time:
            raise AppException(
                422,
                "INVALID_SCHEDULE_TIMES",
                "وقت الانتهاء يجب أن يكون بعد وقت البدء",
                "Schedule end_time must be after start_time",
            )

        stmt = (
            select(WeeklySchedule)
            .options(selectinload(WeeklySchedule.breaks))
            .where(
                WeeklySchedule.provider_id == provider.id,
                WeeklySchedule.day_of_week == item.day_of_week,
            )
        )
        if item.resource_id is None:
            stmt = stmt.where(WeeklySchedule.resource_id.is_(None))
        else:
            stmt = stmt.where(WeeklySchedule.resource_id == item.resource_id)

        existing = (await session.execute(stmt)).scalar_one_or_none()
        if existing:
            existing.start_time = item.start_time
            existing.end_time = item.end_time
            existing.is_working_day = item.is_working_day
            for old_b in list(existing.breaks):
                await session.delete(old_b)
            await session.flush()
            ws = existing
        else:
            ws = WeeklySchedule(
                provider_id=provider.id,
                resource_id=item.resource_id,
                day_of_week=item.day_of_week,
                start_time=item.start_time,
                end_time=item.end_time,
                is_working_day=item.is_working_day,
            )
            session.add(ws)
            await session.flush()

        for brk in item.breaks:
            if brk.break_start < brk.break_end:
                session.add(
                    ScheduleBreak(
                        weekly_schedule_id=ws.id,
                        break_start=brk.break_start,
                        break_end=brk.break_end,
                        label_ar=brk.label_ar,
                    )
                )

    await session.commit()
    app_cache.invalidate_prefix("providers:")
    return await get_schedules(provider_id=provider.id, user=user, session=session)


# --- Blocked Periods ---
@router.get("/blocked-periods", response_model=list[BlockedPeriodOut], summary="List blocked periods")
async def list_blocked_periods(
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(*PROVIDER_ROLES)),
    session: AsyncSession = Depends(get_db),
) -> list[BlockedPeriodOut]:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    rows = (
        await session.execute(
            select(BlockedPeriod)
            .options(selectinload(BlockedPeriod.resource))
            .where(BlockedPeriod.provider_id == provider.id)
            .order_by(BlockedPeriod.start_datetime.asc())
        )
    ).scalars().all()
    return [
        BlockedPeriodOut(
            id=bp.id,
            provider_id=bp.provider_id,
            resource_id=bp.resource_id,
            resource_name_ar=bp.resource.name_ar if bp.resource else None,
            start_datetime=bp.start_datetime,
            end_datetime=bp.end_datetime,
            reason_ar=bp.reason_ar,
        )
        for bp in rows
    ]


@router.post("/blocked-periods", response_model=BlockedPeriodOut, status_code=201, summary="Block emergency or holiday time window")
async def create_blocked_period(
    payload: BlockedPeriodCreateRequest,
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(UserRole.PROVIDER_OWNER.value, UserRole.SUPER_ADMIN.value)),
    session: AsyncSession = Depends(get_db),
) -> BlockedPeriodOut:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    if payload.start_datetime >= payload.end_datetime:
        raise AppException(
            422,
            "INVALID_BLOCK_RANGE",
            "نهاية الإغلاق يجب أن تكون بعد بدايته",
            "end_datetime must be after start_datetime",
        )
    bp = BlockedPeriod(
        provider_id=provider.id,
        resource_id=payload.resource_id,
        start_datetime=payload.start_datetime.replace(tzinfo=None),
        end_datetime=payload.end_datetime.replace(tzinfo=None),
        reason_ar=payload.reason_ar.strip(),
    )
    session.add(bp)
    await session.commit()
    await session.refresh(bp)
    app_cache.invalidate_prefix("providers:")
    res_name = None
    if bp.resource_id:
        res_obj = (await session.execute(select(Resource).where(Resource.id == bp.resource_id))).scalar_one_or_none()
        res_name = res_obj.name_ar if res_obj else None

    return BlockedPeriodOut(
        id=bp.id,
        provider_id=bp.provider_id,
        resource_id=bp.resource_id,
        resource_name_ar=res_name,
        start_datetime=bp.start_datetime,
        end_datetime=bp.end_datetime,
        reason_ar=bp.reason_ar,
    )


@router.delete("/blocked-periods/{block_id}", response_model=MessageResponse, summary="Remove blocked period")
async def delete_blocked_period(
    block_id: int,
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(UserRole.PROVIDER_OWNER.value, UserRole.SUPER_ADMIN.value)),
    session: AsyncSession = Depends(get_db),
) -> MessageResponse:
    provider = await get_active_provider_for_user(user, session, provider_id=provider_id)
    bp = (
        await session.execute(
            select(BlockedPeriod).where(
                BlockedPeriod.id == block_id, BlockedPeriod.provider_id == provider.id
            )
        )
    ).scalar_one_or_none()
    if not bp:
        raise AppException(404, "BLOCK_NOT_FOUND", "فترة الإغلاق غير موجودة", "Blocked period not found")
    await session.delete(bp)
    await session.commit()
    app_cache.invalidate_prefix("providers:")
    return MessageResponse(message_ar="تمت إزالة فترة الإغلاق", message_en="Blocked period removed", id=block_id)


# --- Provider Settings ---
@router.get("/settings", summary="Get editable provider profile settings")
async def get_provider_settings(
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(*PROVIDER_ROLES)),
    session: AsyncSession = Depends(get_db),
) -> dict:
    p = await get_active_provider_for_user(user, session, provider_id=provider_id)
    return {
        "id": p.id,
        "name_ar": p.name_ar,
        "name_en": p.name_en,
        "bio_ar": p.bio_ar,
        "address_text_ar": p.address_text_ar,
        "landmark_ar": p.landmark_ar,
        "phone_primary": p.phone_primary,
        "phone_whatsapp": p.phone_whatsapp,
        "booking_mode": p.booking_mode,
        "cancellation_window_hours": p.cancellation_window_hours,
        "max_advance_booking_days": p.max_advance_booking_days,
        "buffer_minutes_between_slots": p.buffer_minutes_between_slots,
        "metadata_json": p.metadata_json,
    }


@router.patch("/settings", summary="Update provider profile & scheduling rules")
async def update_provider_settings(
    payload: ProviderSettingsUpdateRequest,
    provider_id: Optional[int] = Query(default=None),
    user: User = Depends(require_roles(UserRole.PROVIDER_OWNER.value, UserRole.SUPER_ADMIN.value)),
    session: AsyncSession = Depends(get_db),
) -> dict:
    p = await get_active_provider_for_user(user, session, provider_id=provider_id)
    data = payload.model_dump(exclude_unset=True)
    if "phone_primary" in data and data["phone_primary"]:
        data["phone_primary"] = normalize_jordan_phone(data["phone_primary"])
    if "phone_whatsapp" in data and data["phone_whatsapp"]:
        data["phone_whatsapp"] = normalize_jordan_phone(data["phone_whatsapp"])

    for k, v in data.items():
        setattr(p, k, v)
    await session.commit()
    app_cache.invalidate_prefix("providers:")
    return await get_provider_settings(provider_id=p.id, user=user, session=session)
