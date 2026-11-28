"""Public Booking & Self-Service API (/api/v1/bookings)."""

from typing import Optional

from fastapi import APIRouter, Depends, Query, Response
from sqlalchemy import or_, select
from sqlalchemy.ext.asyncio import AsyncSession
from sqlalchemy.orm import selectinload

from app.api.deps import get_current_user_optional, rate_limit_dependency
from app.core.config import get_settings
from app.core.database import get_db
from app.core.exceptions import AppException
from app.core.security import normalize_jordan_phone
from app.models import Appointment, Provider, User
from app.schemas.booking import (
    AppointmentOut,
    BookingCreateRequest,
    CancelBookingRequest,
    RescheduleRequest,
    ReviewCreateRequest,
)
from app.services.booking_service import BookingService, _appointment_to_schema


settings = get_settings()
router = APIRouter(prefix="/bookings", tags=["Bookings & Self-Service"])


@router.post(
    "",
    response_model=AppointmentOut,
    status_code=201,
    summary="Create appointment atomically with double-booking prevention",
    dependencies=[Depends(rate_limit_dependency("public_booking", settings.RATE_LIMIT_PUBLIC_BOOKING_PER_MIN))],
)
async def create_booking(
    payload: BookingCreateRequest,
    current_user: Optional[User] = Depends(get_current_user_optional),
    session: AsyncSession = Depends(get_db),
) -> AppointmentOut:
    return await BookingService.create_booking(
        session=session,
        data=payload,
        customer_user_id=current_user.id if current_user else None,
        actor_role=current_user.role if current_user else "customer",
    )


@router.get("/lookup", response_model=AppointmentOut, summary="Lookup appointment by reference code and optional Jordanian phone")
async def lookup_booking(
    reference: str = Query(..., min_length=4),
    phone: Optional[str] = Query(default=None),
    session: AsyncSession = Depends(get_db),
) -> AppointmentOut:
    appt = await BookingService.load_appointment_full(session, booking_reference=reference)
    if not appt:
        raise AppException(
            status_code=404,
            code="BOOKING_LOOKUP_FAILED",
            message_ar="لم يتم العثور على حجز يطابق رقم المرجع المدخل",
            message_en="No appointment found matching that reference code",
        )
    if phone and phone.strip():
        norm_phone = normalize_jordan_phone(phone)
        if appt.customer_phone != norm_phone:
            raise AppException(
                status_code=404,
                code="BOOKING_LOOKUP_FAILED",
                message_ar="لم يتم العثور على حجز يطابق رقم المرجع ورقم الهاتف المدخلين",
                message_en="No appointment found matching that reference and phone number",
            )
    return _appointment_to_schema(appt)


@router.get("/my-history", response_model=list[AppointmentOut], summary="List upcoming and past appointments by phone or authenticated user")
async def my_booking_history(
    phone: Optional[str] = Query(default=None),
    current_user: Optional[User] = Depends(get_current_user_optional),
    session: AsyncSession = Depends(get_db),
) -> list[AppointmentOut]:
    norm_phone: Optional[str] = None
    if phone and phone.strip():
        norm_phone = normalize_jordan_phone(phone)
    elif current_user is not None:
        norm_phone = current_user.phone
    else:
        raise AppException(
            status_code=422,
            code="PHONE_REQUIRED",
            message_ar="يرجى إدخال رقم الهاتف أو تسجيل الدخول لعرض مواعيدك",
            message_en="Phone number or authentication is required",
        )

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
        .order_by(Appointment.appointment_date.desc(), Appointment.start_time.desc())
    )
    if current_user is not None and not phone:
        stmt = stmt.where(
            or_(
                Appointment.customer_user_id == current_user.id,
                Appointment.customer_phone == norm_phone,
            )
        )
    else:
        stmt = stmt.where(Appointment.customer_phone == norm_phone)

    appts = (await session.execute(stmt)).scalars().all()
    return [_appointment_to_schema(a) for a in appts]


@router.patch("/{reference}/reschedule", response_model=AppointmentOut, summary="Reschedule appointment atomically")
async def reschedule_booking(
    reference: str,
    payload: RescheduleRequest,
    current_user: Optional[User] = Depends(get_current_user_optional),
    session: AsyncSession = Depends(get_db),
) -> AppointmentOut:
    return await BookingService.reschedule_booking(
        session=session,
        booking_reference=reference,
        new_date=payload.appointment_date,
        new_start_time=payload.start_time,
        new_resource_id=payload.resource_id,
        phone=payload.phone,
        actor_user_id=current_user.id if current_user else None,
        actor_role=current_user.role if current_user else "customer",
    )


@router.patch("/{reference}/cancel", response_model=AppointmentOut, summary="Cancel appointment enforcing cancellation window")
async def cancel_booking(
    reference: str,
    payload: CancelBookingRequest,
    current_user: Optional[User] = Depends(get_current_user_optional),
    session: AsyncSession = Depends(get_db),
) -> AppointmentOut:
    return await BookingService.cancel_booking(
        session=session,
        booking_reference=reference,
        phone=payload.phone,
        reason=payload.reason,
        actor_user_id=current_user.id if current_user else None,
        actor_role=current_user.role if current_user else "customer",
    )


@router.post("/{reference}/review", response_model=AppointmentOut, summary="Submit verified post-completion review")
async def review_booking(
    reference: str,
    payload: ReviewCreateRequest,
    current_user: Optional[User] = Depends(get_current_user_optional),
    session: AsyncSession = Depends(get_db),
) -> AppointmentOut:
    return await BookingService.submit_review(
        session=session,
        booking_reference=reference,
        rating=payload.rating,
        comment=payload.comment,
        phone=payload.phone,
        actor_user_id=current_user.id if current_user else None,
        actor_role=current_user.role if current_user else "customer",
    )


@router.get("/{reference}/calendar.ics", summary="Download .ics calendar file for Apple/Google Calendar")
async def download_booking_ics(
    reference: str,
    session: AsyncSession = Depends(get_db),
) -> Response:
    appt = await BookingService.load_appointment_full(session, booking_reference=reference)
    if not appt:
        raise AppException(
            status_code=404,
            code="APPOINTMENT_NOT_FOUND",
            message_ar="رقم الحجز غير موجود",
            message_en="Appointment not found",
        )
    ics_content = BookingService.build_ics_calendar(appt)
    return Response(
        content=ics_content,
        media_type="text/calendar; charset=utf-8",
        headers={
            "Content-Disposition": f'attachment; filename="mawaidi-{appt.booking_reference}.ics"'
        },
    )
