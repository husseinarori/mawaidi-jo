"""Atomic BookingService: double-booking prevention, anti-spam, rescheduling, cancellation, reviews, and .ics."""

import asyncio
from datetime import date, datetime, time, timedelta
import secrets
from typing import Optional
from zoneinfo import ZoneInfo

from sqlalchemy import func, select, text
from sqlalchemy.ext.asyncio import AsyncSession
from sqlalchemy.orm import selectinload

from app.core.cache import app_cache
from app.core.exceptions import AppException
from app.core.security import format_local_jordan_phone, normalize_jordan_phone
from app.models import (
    ACTIVE_BOOKING_STATUSES,
    NON_BLOCKING_STATUSES,
    Appointment,
    AppointmentSource,
    AppointmentStatus,
    AppointmentStatusLog,
    AuditLog,
    BlockedPeriod,
    BookingMode,
    Provider,
    ProviderStatus,
    Resource,
    ResourceService,
    Review,
    Service,
    WeeklySchedule,
)
from app.schemas.booking import (
    AppointmentOut,
    AppointmentReviewOut,
    BookingCreateRequest,
    StatusLogOut,
)
from app.services.availability import (
    AMMAN_TZ,
    AvailabilityEngine,
    get_amman_now,
    minutes_to_time,
    time_to_minutes,
    to_jordan_day_of_week,
)
from app.services.notification_service import NotificationService


UTC_TZ = ZoneInfo("UTC")

# Process-local per-provider async mutex to serialize concurrent slot reservations cleanly
_provider_locks: dict[int, asyncio.Lock] = {}


def _get_provider_lock(provider_id: int) -> asyncio.Lock:
    lock = _provider_locks.get(provider_id)
    if lock is None:
        lock = asyncio.Lock()
        _provider_locks[provider_id] = lock
    return lock


def _generate_booking_reference(target_date: date) -> str:
    code = 10000 + secrets.randbelow(90000)
    return f"MWD-{target_date.year}-{code}"


async def _acquire_db_write_lock(session: AsyncSession, resource_id: int) -> None:
    """Acquire dialect-appropriate write lock before reading conflicts to prevent race conditions."""
    bind = session.get_bind()
    dialect = bind.dialect.name if bind is not None else "sqlite"
    if dialect == "sqlite":
        # Close any implicit read transaction before starting an immediate write transaction
        if session.in_transaction():
            await session.commit()
        await session.execute(text("BEGIN IMMEDIATE"))
    else:
        # PostgreSQL row-level lock on the target resource
        await session.execute(
            select(Resource.id).where(Resource.id == resource_id).with_for_update()
        )


def _appointment_to_schema(
    appt: Appointment,
    now_override: Optional[datetime] = None,
) -> AppointmentOut:
    now_amman = get_amman_now(now_override)
    appt_dt = datetime.combine(appt.appointment_date, appt.start_time).replace(tzinfo=AMMAN_TZ)
    hours_until = (appt_dt - now_amman).total_seconds() / 3600.0
    is_active = appt.status in ACTIVE_BOOKING_STATUSES
    can_modify = is_active and hours_until >= appt.provider.cancellation_window_hours

    return AppointmentOut(
        id=appt.id,
        booking_reference=appt.booking_reference,
        provider_id=appt.provider_id,
        provider_name_ar=appt.provider.name_ar,
        provider_name_en=appt.provider.name_en,
        provider_slug=appt.provider.slug,
        provider_address_ar=appt.provider.address_text_ar,
        provider_area_ar=appt.provider.area.name_ar if appt.provider.area else "",
        provider_governorate_ar=appt.provider.governorate.name_ar if appt.provider.governorate else "",
        provider_phone=appt.provider.phone_primary,
        provider_whatsapp=appt.provider.phone_whatsapp,
        resource_id=appt.resource_id,
        resource_name_ar=appt.resource.name_ar,
        resource_name_en=appt.resource.name_en,
        resource_title_ar=appt.resource.title_ar,
        service_id=appt.service_id,
        service_name_ar=appt.service.name_ar,
        service_name_en=appt.service.name_en,
        prep_instructions_ar=appt.service.prep_instructions_ar,
        customer_name=appt.customer_name,
        customer_phone=appt.customer_phone,
        customer_phone_local=format_local_jordan_phone(appt.customer_phone),
        customer_notes=appt.customer_notes,
        appointment_date=appt.appointment_date,
        start_time=appt.start_time,
        end_time=appt.end_time,
        total_duration_minutes=appt.total_duration_minutes,
        price_jod=appt.price_jod,
        status=appt.status,
        cancellation_reason=appt.cancellation_reason,
        source=appt.source,
        reminder_sent=appt.reminder_sent,
        cancellation_window_hours=appt.provider.cancellation_window_hours,
        can_cancel=can_modify,
        can_reschedule=can_modify,
        can_review=(appt.status == AppointmentStatus.COMPLETED.value and appt.review is None),
        review=(
            AppointmentReviewOut(
                id=appt.review.id,
                rating=appt.review.rating,
                comment=appt.review.comment,
                created_at=appt.review.created_at,
            )
            if appt.review
            else None
        ),
        status_logs=[
            StatusLogOut(
                id=log.id,
                old_status=log.old_status,
                new_status=log.new_status,
                changed_by_role=log.changed_by_role,
                note=log.note,
                created_at=log.created_at,
            )
            for log in sorted(appt.status_logs, key=lambda x: x.id)
        ],
        created_at=appt.created_at,
    )


class BookingService:
    """Encapsulates transactional appointment creation, updates, and self-service actions."""

    @staticmethod
    async def load_appointment_full(
        session: AsyncSession,
        *,
        booking_reference: Optional[str] = None,
        appointment_id: Optional[int] = None,
    ) -> Optional[Appointment]:
        stmt = (
            select(Appointment)
            .execution_options(populate_existing=True)
            .options(
                selectinload(Appointment.provider).selectinload(Provider.area),
                selectinload(Appointment.provider).selectinload(Provider.governorate),
                selectinload(Appointment.resource),
                selectinload(Appointment.service),
                selectinload(Appointment.review),
                selectinload(Appointment.status_logs),
            )
        )
        if booking_reference is not None:
            stmt = stmt.where(Appointment.booking_reference == booking_reference.strip().upper())
        elif appointment_id is not None:
            stmt = stmt.where(Appointment.id == appointment_id)
        else:
            return None
        return (await session.execute(stmt)).scalar_one_or_none()

    @staticmethod
    async def _validate_slot_inside_tx(
        session: AsyncSession,
        provider: Provider,
        resource: Resource,
        duration_minutes: int,
        target_date: date,
        start_time: time,
        now_amman: datetime,
        exclude_appointment_id: Optional[int] = None,
        is_walk_in: bool = False,
    ) -> tuple[time, int]:
        """Validate schedule, breaks, blocked periods, past-time, and slot capacity atomically."""
        today_amman = now_amman.date()
        if target_date < today_amman:
            raise AppException(
                status_code=400,
                code="PAST_DATE",
                message_ar="لا يمكن الحجز في تاريخ ماضٍ",
                message_en="Cannot book an appointment in the past",
            )
        if (target_date - today_amman).days > provider.max_advance_booking_days:
            raise AppException(
                status_code=400,
                code="ADVANCE_LIMIT_EXCEEDED",
                message_ar=f"الحد الأقصى للحجز المسبق هو {provider.max_advance_booking_days} يوماً",
                message_en=f"Advance booking cannot exceed {provider.max_advance_booking_days} days",
            )

        start_min = time_to_minutes(start_time)
        end_min = start_min + duration_minutes
        if end_min > 24 * 60:
            raise AppException(
                status_code=400,
                code="INVALID_SLOT_RANGE",
                message_ar="الوقت يتجاوز ساعات اليوم",
                message_en="Appointment end time exceeds midnight",
            )

        if target_date == today_amman:
            now_min = time_to_minutes(now_amman.time())
            allowed_past = 15 if is_walk_in else 0
            if start_min <= (now_min - allowed_past):
                raise AppException(
                    status_code=400,
                    code="PAST_TIME_SLOT",
                    message_ar="عذراً، هذا الوقت قد انتهى بالفعل حسب توقيت عمّان",
                    message_en="This time slot has already passed (Asia/Amman)",
                )

        # Verify weekly schedule (resource override -> provider default)
        dow = to_jordan_day_of_week(target_date)
        sched_rows = (
            await session.execute(
                select(WeeklySchedule)
                .options(selectinload(WeeklySchedule.breaks))
                .where(
                    WeeklySchedule.provider_id == provider.id,
                    WeeklySchedule.day_of_week == dow,
                )
            )
        ).scalars().all()
        sched = next(
            (s for s in sched_rows if s.resource_id == resource.id),
            next((s for s in sched_rows if s.resource_id is None), None),
        )
        if not sched or not sched.is_working_day:
            raise AppException(
                status_code=400,
                code="NON_WORKING_DAY",
                message_ar="هذا اليوم عطلة رسمية لدى مزود الخدمة",
                message_en="Selected date is not a working day",
            )

        sched_s = time_to_minutes(sched.start_time)
        sched_e = time_to_minutes(sched.end_time)
        if start_min < sched_s or end_min > sched_e:
            raise AppException(
                status_code=400,
                code="OUTSIDE_WORKING_HOURS",
                message_ar="الوقت المطلوب خارج ساعات الدوام الرسمية",
                message_en="Requested time is outside working hours",
            )

        for brk in sched.breaks:
            bs = time_to_minutes(brk.break_start)
            be = time_to_minutes(brk.break_end)
            if start_min < be and end_min > bs:
                raise AppException(
                    status_code=400,
                    code="CONFLICTS_WITH_BREAK",
                    message_ar=f"الوقت يتعارض مع فترة الاستراحة ({brk.label_ar})",
                    message_en="Requested time overlaps a scheduled break",
                )

        # Verify blocked periods
        day_start_dt = datetime.combine(target_date, time.min)
        day_end_dt = datetime.combine(target_date, time.max)
        blocked_rows = (
            await session.execute(
                select(BlockedPeriod).where(
                    BlockedPeriod.provider_id == provider.id,
                    BlockedPeriod.start_datetime <= day_end_dt,
                    BlockedPeriod.end_datetime >= day_start_dt,
                )
            )
        ).scalars().all()
        for bp in blocked_rows:
            if bp.resource_id is not None and bp.resource_id != resource.id:
                continue
            cs = max(bp.start_datetime, day_start_dt)
            ce = min(bp.end_datetime, day_end_dt)
            bs = time_to_minutes(cs.time())
            be = 1440 if ce.time() >= time(23, 59) else time_to_minutes(ce.time())
            if start_min < be and end_min > bs:
                raise AppException(
                    status_code=409,
                    code="BLOCKED_PERIOD",
                    message_ar=f"الوقت مغلق مؤقتاً: {bp.reason_ar}",
                    message_en=f"Requested time falls in a blocked period: {bp.reason_ar}",
                )

        # Count active conflicting bookings including buffer
        buffer_min = max(0, provider.buffer_minutes_between_slots)
        appt_stmt = select(Appointment).where(
            Appointment.resource_id == resource.id,
            Appointment.appointment_date == target_date,
            Appointment.status.not_in(NON_BLOCKING_STATUSES),
        )
        if exclude_appointment_id is not None:
            appt_stmt = appt_stmt.where(Appointment.id != exclude_appointment_id)

        existing_appts = (await session.execute(appt_stmt)).scalars().all()
        conflicts = [
            a
            for a in existing_appts
            if start_min < (time_to_minutes(a.end_time) + buffer_min)
            and (end_min + buffer_min) > time_to_minutes(a.start_time)
        ]

        return minutes_to_time(end_min), len(conflicts)

    @staticmethod
    async def create_booking(
        session: AsyncSession,
        data: BookingCreateRequest,
        customer_user_id: Optional[int] = None,
        actor_role: str = "customer",
        now_override: Optional[datetime] = None,
    ) -> AppointmentOut:
        normalized_phone = normalize_jordan_phone(data.customer_phone)
        now_amman = get_amman_now(now_override)
        is_walk_in = data.source == AppointmentSource.WALK_IN_PANEL.value

        async with _get_provider_lock(data.provider_id):
            provider = (
                await session.execute(select(Provider).where(Provider.id == data.provider_id))
            ).scalar_one_or_none()
            if not provider or provider.status != ProviderStatus.APPROVED.value:
                raise AppException(
                    status_code=404,
                    code="PROVIDER_NOT_FOUND",
                    message_ar="مزود الخدمة غير موجود أو غير معتمد حالياً",
                    message_en="Provider not found or not approved",
                )

            service = (
                await session.execute(
                    select(Service).where(
                        Service.id == data.service_id,
                        Service.provider_id == provider.id,
                        Service.is_active.is_(True),
                    )
                )
            ).scalar_one_or_none()
            if not service:
                raise AppException(
                    status_code=404,
                    code="SERVICE_NOT_FOUND",
                    message_ar="الخدمة غير موجودة أو متوقفة",
                    message_en="Service not found or inactive",
                )

            eligible = await AvailabilityEngine.get_eligible_resources(
                session, provider.id, service, resource_id=data.resource_id
            )
            if not eligible:
                raise AppException(
                    status_code=404,
                    code="RESOURCE_NOT_FOUND",
                    message_ar="المختص أو الغرفة المختارة غير متاحة لهذه الخدمة",
                    message_en="Requested resource is unavailable for this service",
                )

            # Determine target resource before acquiring DB write lock
            chosen_ctx = eligible[0]
            if data.resource_id is None and len(eligible) > 1:
                # Pick first eligible resource actually free at requested slot
                slots_resp = await AvailabilityEngine.get_slots(
                    session=session,
                    provider_id=provider.id,
                    service_id=service.id,
                    target_date=data.appointment_date,
                    now_override=now_amman,
                    allow_past_buffer_minutes=15 if is_walk_in else 0,
                )
                req_start_min = time_to_minutes(data.start_time)
                matching_slot = next(
                    (s for s in slots_resp.slots if time_to_minutes(s.start_time) == req_start_min),
                    None,
                )
                if matching_slot and matching_slot.available_resources:
                    avail_id = matching_slot.available_resources[0].id
                    chosen_ctx = next((c for c in eligible if c.resource.id == avail_id), eligible[0])

            # Acquire atomic DB write lock
            await _acquire_db_write_lock(session, chosen_ctx.resource.id)

            # Anti-spam check: max 2 active bookings for same phone at same provider on same date
            if not is_walk_in:
                active_same_day = (
                    await session.execute(
                        select(func.count(Appointment.id)).where(
                            Appointment.provider_id == provider.id,
                            Appointment.customer_phone == normalized_phone,
                            Appointment.appointment_date == data.appointment_date,
                            Appointment.status.in_(ACTIVE_BOOKING_STATUSES),
                        )
                    )
                ).scalar_one()
                if active_same_day >= 2:
                    await session.rollback()
                    raise AppException(
                        status_code=429,
                        code="MAX_DAILY_BOOKINGS_EXCEEDED",
                        message_ar="لضمان عدالة الحجز، لا يمكن الاحتفاظ بأكثر من موعدين نشطين في نفس اليوم لدى نفس المزوّد",
                        message_en="Maximum 2 active appointments per phone per provider on the same day exceeded",
                    )

            # Re-verify slot inside atomic transaction
            try:
                end_time, conflict_count = await BookingService._validate_slot_inside_tx(
                    session=session,
                    provider=provider,
                    resource=chosen_ctx.resource,
                    duration_minutes=chosen_ctx.duration_minutes,
                    target_date=data.appointment_date,
                    start_time=data.start_time,
                    now_amman=now_amman,
                    is_walk_in=is_walk_in,
                )
            except AppException:
                await session.rollback()
                raise

            capacity = max(1, chosen_ctx.resource.capacity_per_slot)
            if conflict_count >= capacity:
                # If caller requested "any resource", try fallback to another eligible resource inside lock
                fallback_found = None
                if data.resource_id is None and len(eligible) > 1:
                    for alt_ctx in eligible:
                        if alt_ctx.resource.id == chosen_ctx.resource.id:
                            continue
                        try:
                            alt_end, alt_conflicts = await BookingService._validate_slot_inside_tx(
                                session=session,
                                provider=provider,
                                resource=alt_ctx.resource,
                                duration_minutes=alt_ctx.duration_minutes,
                                target_date=data.appointment_date,
                                start_time=data.start_time,
                                now_amman=now_amman,
                                is_walk_in=is_walk_in,
                            )
                            if alt_conflicts < max(1, alt_ctx.resource.capacity_per_slot):
                                fallback_found = (alt_ctx, alt_end)
                                break
                        except AppException:
                            continue

                if fallback_found is not None:
                    chosen_ctx, end_time = fallback_found
                else:
                    prov_id = provider.id
                    svc_id = service.id
                    await session.rollback()
                    # Suggest nearest alternative slots
                    same_day_slots = await AvailabilityEngine.get_slots(
                        session=session,
                        provider_id=prov_id,
                        service_id=svc_id,
                        target_date=data.appointment_date,
                        resource_id=data.resource_id,
                        now_override=now_amman,
                    )
                    req_min = time_to_minutes(data.start_time)
                    suggestions = [
                        {
                            "date": data.appointment_date.isoformat(),
                            "start_time": s.start_time.strftime("%H:%M"),
                            "end_time": s.end_time.strftime("%H:%M"),
                        }
                        for s in same_day_slots.slots
                        if time_to_minutes(s.start_time) > req_min
                    ][:3]
                    if not suggestions:
                        nxt = await AvailabilityEngine.find_next_available(
                            session, prov_id, svc_id, data.resource_id, now_override=now_amman
                        )
                        if nxt:
                            suggestions.append(
                                {
                                    "date": nxt.date.isoformat(),
                                    "start_time": nxt.start_time.strftime("%H:%M"),
                                    "end_time": nxt.end_time.strftime("%H:%M"),
                                }
                            )
                    raise AppException(
                        status_code=409,
                        code="SLOT_CONFLICT",
                        message_ar="عذراً، تم حجز هذا الموعد للتو. اخترنا لك أقرب الأوقات البديلة المتاحة",
                        message_en="Sorry, this slot was just booked. Please pick one of the nearest available slots",
                        details={"suggested_slots": suggestions},
                    )

            # Generate unique booking reference
            ref = _generate_booking_reference(data.appointment_date)
            for _ in range(10):
                exists = (
                    await session.execute(
                        select(Appointment.id).where(Appointment.booking_reference == ref)
                    )
                ).scalar_one_or_none()
                if exists is None:
                    break
                ref = _generate_booking_reference(data.appointment_date)

            initial_status = (
                AppointmentStatus.CONFIRMED.value
                if is_walk_in or provider.booking_mode == BookingMode.INSTANT_CONFIRM.value
                else AppointmentStatus.PENDING.value
            )

            appt = Appointment(
                booking_reference=ref,
                provider_id=provider.id,
                resource_id=chosen_ctx.resource.id,
                service_id=service.id,
                customer_user_id=customer_user_id,
                customer_name=data.customer_name.strip(),
                customer_phone=normalized_phone,
                customer_notes=data.customer_notes.strip() if data.customer_notes else None,
                appointment_date=data.appointment_date,
                start_time=data.start_time,
                end_time=end_time,
                total_duration_minutes=chosen_ctx.duration_minutes,
                price_jod=chosen_ctx.price_jod,
                status=initial_status,
                source=data.source,
                reminder_sent=False,
            )
            session.add(appt)
            await session.flush()

            session.add(
                AppointmentStatusLog(
                    appointment_id=appt.id,
                    old_status=None,
                    new_status=initial_status,
                    changed_by_role=actor_role,
                    note="حجز جديد" if not is_walk_in else "حجز حضوري من لوحة الاستقبال",
                )
            )
            await NotificationService.dispatch_booking_event(
                session=session,
                event_type="booking_created",
                appointment=appt,
                provider=provider,
                channel="whatsapp",
            )
            session.add(
                AuditLog(
                    actor_user_id=customer_user_id,
                    actor_role=actor_role,
                    action="appointment.created",
                    entity_type="appointment",
                    entity_id=appt.booking_reference,
                    summary_ar=f"إنشاء موعد {appt.booking_reference} لدى {provider.name_ar}",
                    summary_en=f"Created appointment {appt.booking_reference} at {provider.name_en}",
                    payload_json={"provider_id": provider.id, "source": data.source},
                )
            )
            await session.commit()

        app_cache.invalidate_prefix(f"slots:{data.provider_id}")
        app_cache.invalidate_prefix("providers:")
        full = await BookingService.load_appointment_full(session, appointment_id=appt.id)
        assert full is not None
        return _appointment_to_schema(full, now_override=now_amman)

    @staticmethod
    def _verify_customer_access(
        appt: Appointment,
        phone: Optional[str],
        actor_user_id: Optional[int],
        actor_role: Optional[str],
    ) -> None:
        if actor_role in ("super_admin", "provider_owner", "provider_staff"):
            return
        if actor_user_id is not None and appt.customer_user_id == actor_user_id:
            return
        if phone:
            normalized = normalize_jordan_phone(phone)
            if normalized == appt.customer_phone:
                return
        raise AppException(
            status_code=403,
            code="BOOKING_ACCESS_DENIED",
            message_ar="يرجى إدخال رقم الهاتف المطابق للحجز للمتابعة",
            message_en="Matching Jordanian phone number or account authorization is required",
        )

    @staticmethod
    async def reschedule_booking(
        session: AsyncSession,
        booking_reference: str,
        new_date: date,
        new_start_time: time,
        new_resource_id: Optional[int] = None,
        phone: Optional[str] = None,
        actor_user_id: Optional[int] = None,
        actor_role: str = "customer",
        now_override: Optional[datetime] = None,
    ) -> AppointmentOut:
        now_amman = get_amman_now(now_override)
        appt = await BookingService.load_appointment_full(session, booking_reference=booking_reference)
        if not appt:
            raise AppException(
                status_code=404,
                code="APPOINTMENT_NOT_FOUND",
                message_ar="رقم الحجز غير موجود",
                message_en="Appointment not found",
            )

        BookingService._verify_customer_access(appt, phone, actor_user_id, actor_role)

        if appt.status not in ACTIVE_BOOKING_STATUSES:
            raise AppException(
                status_code=400,
                code="CANNOT_RESCHEDULE_STATUS",
                message_ar="لا يمكن تعديل موعد منتهٍ أو ملغى",
                message_en="Cannot reschedule a completed, cancelled, or no-show appointment",
            )

        is_staff = actor_role in ("super_admin", "provider_owner", "provider_staff")
        if not is_staff:
            current_dt = datetime.combine(appt.appointment_date, appt.start_time).replace(tzinfo=AMMAN_TZ)
            hours_left = (current_dt - now_amman).total_seconds() / 3600.0
            if hours_left < appt.provider.cancellation_window_hours:
                raise AppException(
                    status_code=400,
                    code="CANCELLATION_WINDOW_PASSED",
                    message_ar=f"لا يمكن تعديل الموعد قبل أقل من {appt.provider.cancellation_window_hours} ساعات من موعده",
                    message_en=f"Rescheduling requires at least {appt.provider.cancellation_window_hours} hours notice",
                )

        appt_id = appt.id
        prov_id = appt.provider_id
        async with _get_provider_lock(prov_id):
            target_res_id = new_resource_id or appt.resource_id
            eligible = await AvailabilityEngine.get_eligible_resources(
                session, prov_id, appt.service, resource_id=target_res_id
            )
            if not eligible:
                raise AppException(
                    status_code=404,
                    code="RESOURCE_NOT_ELIGIBLE",
                    message_ar="المختص المختار لا يقدم هذه الخدمة",
                    message_en="Selected resource does not offer this service",
                )
            chosen_ctx = eligible[0]

            await _acquire_db_write_lock(session, chosen_ctx.resource.id)
            # Re-fetch appt after potential commit inside lock
            appt_row = (
                await session.execute(select(Appointment).where(Appointment.id == appt_id))
            ).scalar_one()
            provider = (
                await session.execute(select(Provider).where(Provider.id == appt_row.provider_id))
            ).scalar_one()

            try:
                end_time, conflicts = await BookingService._validate_slot_inside_tx(
                    session=session,
                    provider=provider,
                    resource=chosen_ctx.resource,
                    duration_minutes=chosen_ctx.duration_minutes,
                    target_date=new_date,
                    start_time=new_start_time,
                    now_amman=now_amman,
                    exclude_appointment_id=appt_row.id,
                )
            except AppException:
                await session.rollback()
                raise

            if conflicts >= max(1, chosen_ctx.resource.capacity_per_slot):
                await session.rollback()
                raise AppException(
                    status_code=409,
                    code="SLOT_CONFLICT",
                    message_ar="الوقت الجديد محجوز بالفعل، يرجى اختيار وقت آخر",
                    message_en="The requested new slot is already booked",
                )

            old_desc = f"{appt_row.appointment_date} {appt_row.start_time.strftime('%H:%M')}"
            old_status = appt_row.status
            appt_row.resource_id = chosen_ctx.resource.id
            appt_row.appointment_date = new_date
            appt_row.start_time = new_start_time
            appt_row.end_time = end_time
            appt_row.total_duration_minutes = chosen_ctx.duration_minutes
            appt_row.price_jod = chosen_ctx.price_jod
            if provider.booking_mode == BookingMode.INSTANT_CONFIRM.value:
                appt_row.status = AppointmentStatus.CONFIRMED.value

            session.add(
                AppointmentStatusLog(
                    appointment_id=appt_row.id,
                    old_status=old_status,
                    new_status=appt_row.status,
                    changed_by_role=actor_role,
                    note=f"تم التعديل من {old_desc} إلى {new_date} {new_start_time.strftime('%H:%M')}",
                )
            )
            await NotificationService.dispatch_booking_event(
                session=session,
                event_type="booking_rescheduled",
                appointment=appt_row,
                provider=provider,
                channel="whatsapp",
            )
            await session.commit()

        app_cache.invalidate_prefix(f"slots:{prov_id}")
        app_cache.invalidate_prefix("providers:")
        full = await BookingService.load_appointment_full(session, appointment_id=appt_id)
        assert full is not None
        return _appointment_to_schema(full, now_override=now_amman)

    @staticmethod
    async def cancel_booking(
        session: AsyncSession,
        booking_reference: str,
        phone: Optional[str] = None,
        reason: Optional[str] = None,
        actor_user_id: Optional[int] = None,
        actor_role: str = "customer",
        now_override: Optional[datetime] = None,
    ) -> AppointmentOut:
        now_amman = get_amman_now(now_override)
        appt = await BookingService.load_appointment_full(session, booking_reference=booking_reference)
        if not appt:
            raise AppException(
                status_code=404,
                code="APPOINTMENT_NOT_FOUND",
                message_ar="رقم الحجز غير موجود",
                message_en="Appointment not found",
            )

        BookingService._verify_customer_access(appt, phone, actor_user_id, actor_role)

        if appt.status not in ACTIVE_BOOKING_STATUSES:
            raise AppException(
                status_code=400,
                code="ALREADY_FINALIZED",
                message_ar="هذا الموعد ملغى أو منتهٍ مسبقاً",
                message_en="Appointment is already finalized or cancelled",
            )

        is_staff = actor_role in ("super_admin", "provider_owner", "provider_staff")
        if not is_staff:
            current_dt = datetime.combine(appt.appointment_date, appt.start_time).replace(tzinfo=AMMAN_TZ)
            hours_left = (current_dt - now_amman).total_seconds() / 3600.0
            if hours_left < appt.provider.cancellation_window_hours:
                raise AppException(
                    status_code=400,
                    code="CANCELLATION_WINDOW_PASSED",
                    message_ar=(
                        f"عذراً، انتهت مهلة الإلغاء المجاني (قبل {appt.provider.cancellation_window_hours} "
                        "ساعات من الموعد). يرجى التواصل مباشرة مع مزود الخدمة"
                    ),
                    message_en=(
                        f"Cancellation window ({appt.provider.cancellation_window_hours}h before appointment) has passed"
                    ),
                )

        old_status = appt.status
        new_status = (
            AppointmentStatus.CANCELLED_BY_PROVIDER.value
            if is_staff
            else AppointmentStatus.CANCELLED_BY_CUSTOMER.value
        )
        appt.status = new_status
        appt.cancellation_reason = reason.strip() if reason else None
        session.add(
            AppointmentStatusLog(
                appointment_id=appt.id,
                old_status=old_status,
                new_status=new_status,
                changed_by_role=actor_role,
                note=appt.cancellation_reason or "إلغاء الموعد",
            )
        )
        await NotificationService.dispatch_booking_event(
            session=session,
            event_type="booking_cancelled",
            appointment=appt,
            provider=appt.provider,
            channel="whatsapp",
        )
        await session.commit()

        app_cache.invalidate_prefix(f"slots:{appt.provider_id}")
        app_cache.invalidate_prefix("providers:")
        full = await BookingService.load_appointment_full(session, appointment_id=appt.id)
        assert full is not None
        return _appointment_to_schema(full, now_override=now_amman)

    @staticmethod
    async def submit_review(
        session: AsyncSession,
        booking_reference: str,
        rating: int,
        comment: Optional[str] = None,
        phone: Optional[str] = None,
        actor_user_id: Optional[int] = None,
        actor_role: str = "customer",
    ) -> AppointmentOut:
        appt = await BookingService.load_appointment_full(session, booking_reference=booking_reference)
        if not appt:
            raise AppException(
                status_code=404,
                code="APPOINTMENT_NOT_FOUND",
                message_ar="رقم الحجز غير موجود",
                message_en="Appointment not found",
            )

        BookingService._verify_customer_access(appt, phone, actor_user_id, actor_role)

        if appt.status != AppointmentStatus.COMPLETED.value:
            raise AppException(
                status_code=400,
                code="REVIEW_REQUIRES_COMPLETED",
                message_ar="يمكن إضافة التقييم فقط بعد إتمام الموعد",
                message_en="Reviews can only be submitted for completed appointments",
            )
        if appt.review is not None:
            raise AppException(
                status_code=409,
                code="ALREADY_REVIEWED",
                message_ar="تم تقييم هذا الموعد مسبقاً",
                message_en="This appointment has already been reviewed",
            )

        review = Review(
            appointment_id=appt.id,
            provider_id=appt.provider_id,
            customer_name=appt.customer_name,
            rating=rating,
            comment=comment.strip() if comment else None,
        )
        session.add(review)
        await session.flush()

        avg_val, count_val = (
            await session.execute(
                select(func.avg(Review.rating), func.count(Review.id)).where(
                    Review.provider_id == appt.provider_id
                )
            )
        ).one()
        appt.provider.rating_avg = round(float(avg_val or 0.0), 2)
        appt.provider.rating_count = int(count_val or 0)
        await session.commit()

        app_cache.invalidate_prefix("providers:")
        full = await BookingService.load_appointment_full(session, appointment_id=appt.id)
        assert full is not None
        return _appointment_to_schema(full)

    @staticmethod
    def build_ics_calendar(appt: Appointment) -> str:
        """Generate an RFC 5545 .ics calendar invite with UTC timestamps converted from Asia/Amman."""
        start_local = datetime.combine(appt.appointment_date, appt.start_time).replace(tzinfo=AMMAN_TZ)
        end_local = datetime.combine(appt.appointment_date, appt.end_time).replace(tzinfo=AMMAN_TZ)
        start_utc = start_local.astimezone(UTC_TZ).strftime("%Y%m%dT%H%M%SZ")
        end_utc = end_local.astimezone(UTC_TZ).strftime("%Y%m%dT%H%M%SZ")
        stamp_utc = datetime.now(UTC_TZ).strftime("%Y%m%dT%H%M%SZ")

        prep = f"\\nتعليمات التحضير: {appt.service.prep_instructions_ar}" if appt.service.prep_instructions_ar else ""
        desc = (
            f"رقم الحجز: {appt.booking_reference}\\n"
            f"الخدمة: {appt.service.name_ar} ({appt.service.name_en})\\n"
            f"المختص: {appt.resource.name_ar}{prep}"
        )
        location = f"{appt.provider.name_ar} - {appt.provider.address_text_ar}"
        summary = f"موعد {appt.provider.name_ar} ({appt.booking_reference})"

        lines = [
            "BEGIN:VCALENDAR",
            "VERSION:2.0",
            "PRODID:-//Mawaidi JO//Appointment Scheduling Platform//AR",
            "CALSCALE:GREGORIAN",
            "METHOD:PUBLISH",
            "BEGIN:VEVENT",
            f"UID:{appt.booking_reference}@mawaidi.jo",
            f"DTSTAMP:{stamp_utc}",
            f"DTSTART:{start_utc}",
            f"DTEND:{end_utc}",
            f"SUMMARY:{summary}",
            f"LOCATION:{location}",
            f"DESCRIPTION:{desc}",
            "STATUS:CONFIRMED",
            "END:VEVENT",
            "END:VCALENDAR",
        ]
        return "\r\n".join(lines) + "\r\n"
