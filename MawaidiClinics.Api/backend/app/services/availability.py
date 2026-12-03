"""Core real-time availability and slot calculation engine (Asia/Amman UTC+3)."""

from dataclasses import dataclass
from datetime import date, datetime, time, timedelta
from typing import Optional
from zoneinfo import ZoneInfo

from sqlalchemy import and_, or_, select
from sqlalchemy.ext.asyncio import AsyncSession
from sqlalchemy.orm import selectinload

from app.core.exceptions import AppException
from app.models import (
    NON_BLOCKING_STATUSES,
    Appointment,
    BlockedPeriod,
    Provider,
    ProviderStatus,
    Resource,
    ResourceService,
    Service,
    WeeklySchedule,
)
from app.schemas.public import (
    NextAvailableOut,
    SlotResourceOut,
    SlotsResponseOut,
    TimeSlotOut,
)


AMMAN_TZ = ZoneInfo("Asia/Amman")

ARABIC_DAYS = {
    0: "الأحد",
    1: "الإثنين",
    2: "الثلاثاء",
    3: "الأربعاء",
    4: "الخميس",
    5: "الجمعة",
    6: "السبت",
}

ENGLISH_DAYS = {
    0: "Sunday",
    1: "Monday",
    2: "Tuesday",
    3: "Wednesday",
    4: "Thursday",
    5: "Friday",
    6: "Saturday",
}


def to_jordan_day_of_week(d: date) -> int:
    """Convert Python date.weekday() (Mon=0..Sun=6) to Jordan schedule (0=Sunday..6=Saturday)."""
    return (d.weekday() + 1) % 7


def get_amman_now(override_now: Optional[datetime] = None) -> datetime:
    if override_now is not None:
        if override_now.tzinfo is None:
            return override_now.replace(tzinfo=AMMAN_TZ)
        return override_now.astimezone(AMMAN_TZ)
    return datetime.now(AMMAN_TZ)


def time_to_minutes(t: time) -> int:
    return t.hour * 60 + t.minute


def minutes_to_time(minutes: int) -> time:
    return time(hour=minutes // 60, minute=minutes % 60)


def classify_period(start_min: int) -> str:
    if start_min < 12 * 60:
        return "morning"
    if start_min < 17 * 60:
        return "afternoon"
    return "evening"


def is_peak_hour(start_min: int) -> bool:
    return (10 * 60 <= start_min < 13 * 60) or (16 * 60 <= start_min < 19 * 60)


def subtract_intervals(
    base_intervals: list[tuple[int, int]],
    subtractors: list[tuple[int, int]],
) -> list[tuple[int, int]]:
    """Subtract blocked [start, end) minute intervals from open [start, end) intervals."""
    result = list(base_intervals)
    for sub_s, sub_e in subtractors:
        if sub_s >= sub_e:
            continue
        next_res: list[tuple[int, int]] = []
        for iv_s, iv_e in result:
            if sub_e <= iv_s or sub_s >= iv_e:
                next_res.append((iv_s, iv_e))
            else:
                if iv_s < sub_s:
                    next_res.append((iv_s, sub_s))
                if sub_e < iv_e:
                    next_res.append((sub_e, iv_e))
        result = next_res
    return sorted(result)


@dataclass
class ResourceSlotContext:
    resource: Resource
    duration_minutes: int
    price_jod: Optional[float]


class AvailabilityEngine:
    """Computes real-time bookable slots across provider resources, schedules, breaks, blocks, and active bookings."""

    @staticmethod
    async def get_eligible_resources(
        session: AsyncSession,
        provider_id: int,
        service: Service,
        resource_id: Optional[int] = None,
    ) -> list[ResourceSlotContext]:
        stmt = (
            select(Resource, ResourceService)
            .join(ResourceService, ResourceService.resource_id == Resource.id)
            .where(
                Resource.provider_id == provider_id,
                Resource.is_active.is_(True),
                ResourceService.service_id == service.id,
            )
            .order_by(Resource.id.asc())
        )
        if resource_id is not None:
            stmt = stmt.where(Resource.id == resource_id)

        rows = (await session.execute(stmt)).all()
        if not rows and resource_id is None:
            # Fallback if a newly created service hasn't been explicitly linked yet
            res_rows = (
                await session.execute(
                    select(Resource)
                    .where(Resource.provider_id == provider_id, Resource.is_active.is_(True))
                    .order_by(Resource.id.asc())
                )
            ).scalars().all()
            return [
                ResourceSlotContext(
                    resource=r,
                    duration_minutes=service.duration_minutes,
                    price_jod=service.price_jod,
                )
                for r in res_rows
            ]

        return [
            ResourceSlotContext(
                resource=res,
                duration_minutes=rs.custom_duration_minutes or service.duration_minutes,
                price_jod=rs.custom_price_jod if rs.custom_price_jod is not None else service.price_jod,
            )
            for res, rs in rows
        ]

    @staticmethod
    async def get_slots(
        session: AsyncSession,
        provider_id: int,
        service_id: int,
        target_date: date,
        resource_id: Optional[int] = None,
        now_override: Optional[datetime] = None,
        exclude_appointment_id: Optional[int] = None,
        allow_past_buffer_minutes: int = 0,
    ) -> SlotsResponseOut:
        provider = (
            await session.execute(select(Provider).where(Provider.id == provider_id))
        ).scalar_one_or_none()
        if not provider or provider.status != ProviderStatus.APPROVED.value:
            raise AppException(
                status_code=404,
                code="PROVIDER_NOT_FOUND",
                message_ar="مزود الخدمة غير موجود أو غير متاح حالياً",
                message_en="Provider not found or currently inactive",
            )

        service = (
            await session.execute(
                select(Service).where(
                    Service.id == service_id,
                    Service.provider_id == provider_id,
                    Service.is_active.is_(True),
                )
            )
        ).scalar_one_or_none()
        if not service:
            raise AppException(
                status_code=404,
                code="SERVICE_NOT_FOUND",
                message_ar="الخدمة المطلوبة غير موجودة لدى هذا المزود",
                message_en="Service not found for this provider",
            )

        now_amman = get_amman_now(now_override)
        today_amman = now_amman.date()
        dow = to_jordan_day_of_week(target_date)

        if target_date < today_amman:
            return SlotsResponseOut(
                provider_id=provider_id,
                service_id=service_id,
                duration_minutes=service.duration_minutes,
                date=target_date,
                day_of_week=dow,
                is_working_day=False,
                slots=[],
                message_ar="لا يمكن عرض المواعيد لتاريخ ماضٍ",
                message_en="Cannot view slots for a past date",
            )

        if (target_date - today_amman).days > provider.max_advance_booking_days:
            return SlotsResponseOut(
                provider_id=provider_id,
                service_id=service_id,
                duration_minutes=service.duration_minutes,
                date=target_date,
                day_of_week=dow,
                is_working_day=False,
                slots=[],
                message_ar=f"يمكن الحجز مسبقاً حتى {provider.max_advance_booking_days} يوماً فقط",
                message_en=f"Advance booking is limited to {provider.max_advance_booking_days} days",
            )

        eligible = await AvailabilityEngine.get_eligible_resources(
            session, provider_id, service, resource_id=resource_id
        )
        if not eligible:
            if resource_id is not None:
                raise AppException(
                    status_code=404,
                    code="RESOURCE_NOT_ELIGIBLE",
                    message_ar="المختص أو الغرفة المختارة غير متاحة لهذه الخدمة",
                    message_en="Selected resource is not active or does not offer this service",
                )
            return SlotsResponseOut(
                provider_id=provider_id,
                service_id=service_id,
                duration_minutes=service.duration_minutes,
                date=target_date,
                day_of_week=dow,
                is_working_day=False,
                slots=[],
                message_ar="لا يوجد مختصون متاحون حالياً لهذه الخدمة",
                message_en="No active resources available for this service",
            )

        # Fetch all schedules for provider + day_of_week (with breaks)
        sched_rows = (
            await session.execute(
                select(WeeklySchedule)
                .options(selectinload(WeeklySchedule.breaks))
                .where(
                    WeeklySchedule.provider_id == provider_id,
                    WeeklySchedule.day_of_week == dow,
                )
            )
        ).scalars().all()
        provider_default_sched = next((s for s in sched_rows if s.resource_id is None), None)
        resource_sched_map = {s.resource_id: s for s in sched_rows if s.resource_id is not None}

        # Fetch blocked periods overlapping this date
        day_start_dt = datetime.combine(target_date, time.min)
        day_end_dt = datetime.combine(target_date, time.max)
        blocked_rows = (
            await session.execute(
                select(BlockedPeriod).where(
                    BlockedPeriod.provider_id == provider_id,
                    BlockedPeriod.start_datetime <= day_end_dt,
                    BlockedPeriod.end_datetime >= day_start_dt,
                )
            )
        ).scalars().all()

        # Fetch active appointments for this date across eligible resources
        eligible_ids = [ctx.resource.id for ctx in eligible]
        appt_stmt = select(Appointment).where(
            Appointment.provider_id == provider_id,
            Appointment.resource_id.in_(eligible_ids),
            Appointment.appointment_date == target_date,
            Appointment.status.not_in(NON_BLOCKING_STATUSES),
        )
        if exclude_appointment_id is not None:
            appt_stmt = appt_stmt.where(Appointment.id != exclude_appointment_id)

        appts = (await session.execute(appt_stmt)).scalars().all()
        appts_by_res: dict[int, list[tuple[int, int]]] = {rid: [] for rid in eligible_ids}
        for appt in appts:
            appts_by_res[appt.resource_id].append(
                (time_to_minutes(appt.start_time), time_to_minutes(appt.end_time))
            )

        buffer_min = max(0, provider.buffer_minutes_between_slots)
        cutoff_min = (
            max(0, time_to_minutes(now_amman.time()) - allow_past_buffer_minutes)
            if target_date == today_amman
            else -1
        )

        # Map (start_min, end_min) -> list[SlotResourceOut]
        slot_map: dict[tuple[int, int], list[SlotResourceOut]] = {}
        any_working_day = False

        for ctx in eligible:
            res = ctx.resource
            dur = ctx.duration_minutes
            sched = resource_sched_map.get(res.id, provider_default_sched)
            if not sched or not sched.is_working_day:
                continue

            start_m = time_to_minutes(sched.start_time)
            end_m = time_to_minutes(sched.end_time)
            if start_m >= end_m:
                continue

            any_working_day = True
            open_intervals = [(start_m, end_m)]

            # Subtract breaks
            break_intervals = [
                (time_to_minutes(b.break_start), time_to_minutes(b.break_end))
                for b in sched.breaks
            ]
            open_intervals = subtract_intervals(open_intervals, break_intervals)

            # Subtract blocked periods applying to provider or this specific resource
            res_blocks: list[tuple[int, int]] = []
            for bp in blocked_rows:
                if bp.resource_id is not None and bp.resource_id != res.id:
                    continue
                clipped_s = max(bp.start_datetime, day_start_dt)
                clipped_e = min(bp.end_datetime, day_end_dt)
                s_min = time_to_minutes(clipped_s.time())
                # If clipped_e hits 23:59:59, treat as 1440
                e_min = 1440 if clipped_e.time() >= time(23, 59) else time_to_minutes(clipped_e.time())
                if s_min < e_min:
                    res_blocks.append((s_min, e_min))
            open_intervals = subtract_intervals(open_intervals, res_blocks)

            res_appts = appts_by_res.get(res.id, [])
            capacity = max(1, res.capacity_per_slot)

            for seg_s, seg_e in open_intervals:
                cursor = seg_s
                while cursor + dur <= seg_e:
                    cand_s = cursor
                    cand_e = cursor + dur

                    # Filter past slots on today (Asia/Amman)
                    if target_date == today_amman and cand_s <= cutoff_min:
                        cursor += dur + buffer_min
                        continue

                    # Check overlapping active appointments including buffer on both sides
                    overlapping = [
                        (ex_s, ex_e)
                        for ex_s, ex_e in res_appts
                        if cand_s < (ex_e + buffer_min) and (cand_e + buffer_min) > ex_s
                    ]

                    if len(overlapping) < capacity:
                        key = (cand_s, cand_e)
                        slot_map.setdefault(key, []).append(
                            SlotResourceOut(
                                id=res.id,
                                name_ar=res.name_ar,
                                name_en=res.name_en,
                                title_ar=res.title_ar,
                                capacity_per_slot=capacity,
                                remaining_capacity=capacity - len(overlapping),
                            )
                        )
                        cursor += dur + buffer_min
                    else:
                        # Advance cleanly past the earliest blocking appointment end + buffer
                        earliest_free = min(ex_e + buffer_min for _, ex_e in overlapping)
                        cursor = max(cursor + 1, earliest_free)

        sorted_slots = [
            TimeSlotOut(
                start_time=minutes_to_time(s_min),
                end_time=minutes_to_time(e_min),
                period=classify_period(s_min),
                is_peak_hour=is_peak_hour(s_min),
                available_resources=resources_list,
            )
            for (s_min, e_min), resources_list in sorted(slot_map.items())
        ]

        if not any_working_day:
            msg_ar = f"يوم {ARABIC_DAYS[dow]} عطلة رسمية لدى مزود الخدمة"
            msg_en = f"{ENGLISH_DAYS[dow]} is a day off for this provider"
        elif not sorted_slots:
            msg_ar = "لا توجد أوقات متاحة في هذا اليوم، جرب اختيار يوم آخر"
            msg_en = "No available slots on this date; please select another day"
        else:
            msg_ar = f"يوجد {len(sorted_slots)} موعد متاح"
            msg_en = f"{len(sorted_slots)} available slot(s) found"

        return SlotsResponseOut(
            provider_id=provider_id,
            service_id=service_id,
            duration_minutes=service.duration_minutes,
            date=target_date,
            day_of_week=dow,
            is_working_day=any_working_day,
            slots=sorted_slots,
            message_ar=msg_ar,
            message_en=msg_en,
        )

    @staticmethod
    async def find_next_available(
        session: AsyncSession,
        provider_id: int,
        service_id: Optional[int] = None,
        resource_id: Optional[int] = None,
        days_ahead: int = 14,
        now_override: Optional[datetime] = None,
    ) -> Optional[NextAvailableOut]:
        provider = (
            await session.execute(select(Provider).where(Provider.id == provider_id))
        ).scalar_one_or_none()
        if not provider or provider.status != ProviderStatus.APPROVED.value:
            return None

        target_service: Optional[Service] = None
        if service_id is not None:
            target_service = (
                await session.execute(
                    select(Service).where(
                        Service.id == service_id,
                        Service.provider_id == provider_id,
                        Service.is_active.is_(True),
                    )
                )
            ).scalar_one_or_none()
        else:
            target_service = (
                await session.execute(
                    select(Service)
                    .where(Service.provider_id == provider_id, Service.is_active.is_(True))
                    .order_by(Service.duration_minutes.asc(), Service.id.asc())
                    .limit(1)
                )
            ).scalar_one_or_none()

        if not target_service:
            return None

        now_amman = get_amman_now(now_override)
        today_amman = now_amman.date()
        max_days = min(days_ahead, provider.max_advance_booking_days)

        for offset in range(max_days + 1):
            cand_date = today_amman + timedelta(days=offset)
            res = await AvailabilityEngine.get_slots(
                session=session,
                provider_id=provider_id,
                service_id=target_service.id,
                target_date=cand_date,
                resource_id=resource_id,
                now_override=now_amman,
            )
            if res.slots:
                first_slot = res.slots[0]
                first_res = first_slot.available_resources[0]
                t_str_en = first_slot.start_time.strftime("%I:%M %p").lstrip("0")
                period_ar = "ص" if first_slot.start_time.hour < 12 else "م"
                hour_12 = first_slot.start_time.hour % 12 or 12
                t_str_ar = f"{hour_12}:{first_slot.start_time.minute:02d} {period_ar}"

                if offset == 0:
                    day_ar, day_en = "اليوم", "Today"
                elif offset == 1:
                    day_ar, day_en = "غداً", "Tomorrow"
                else:
                    dow = to_jordan_day_of_week(cand_date)
                    day_ar = f"{ARABIC_DAYS[dow]} {cand_date.strftime('%d/%m')}"
                    day_en = f"{ENGLISH_DAYS[dow][:3]} {cand_date.strftime('%d/%m')}"

                return NextAvailableOut(
                    date=cand_date,
                    start_time=first_slot.start_time,
                    end_time=first_slot.end_time,
                    resource_id=first_res.id,
                    resource_name_ar=first_res.name_ar,
                    resource_name_en=first_res.name_en,
                    service_id=target_service.id,
                    service_name_ar=target_service.name_ar,
                    label_ar=f"{day_ar} {t_str_ar}",
                    label_en=f"{day_en} {t_str_en}",
                )
        return None
