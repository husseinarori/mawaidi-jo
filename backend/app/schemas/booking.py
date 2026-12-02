"""Booking creation, self-service lookup, rescheduling, cancellation, and reviews."""

from datetime import date, datetime, time
from typing import Optional

from pydantic import BaseModel, Field


class BookingCreateRequest(BaseModel):
    provider_id: int
    service_id: int
    resource_id: Optional[int] = None
    appointment_date: date
    start_time: time
    customer_name: str = Field(..., min_length=2, max_length=150)
    customer_phone: str = Field(..., min_length=9, max_length=24)
    customer_notes: Optional[str] = Field(default=None, max_length=500)
    source: str = Field(default="web", pattern="^(web|mobile_api|walk_in_panel)$")


class RescheduleRequest(BaseModel):
    phone: Optional[str] = None
    appointment_date: date
    start_time: time
    resource_id: Optional[int] = None


class CancelBookingRequest(BaseModel):
    phone: Optional[str] = None
    reason: Optional[str] = Field(default=None, max_length=400)


class ReviewCreateRequest(BaseModel):
    phone: Optional[str] = None
    rating: int = Field(..., ge=1, le=5)
    comment: Optional[str] = Field(default=None, max_length=800)


class StatusLogOut(BaseModel):
    id: int
    old_status: Optional[str] = None
    new_status: str
    changed_by_role: str
    note: Optional[str] = None
    created_at: datetime


class AppointmentReviewOut(BaseModel):
    id: int
    rating: int
    comment: Optional[str] = None
    created_at: datetime


class AppointmentOut(BaseModel):
    id: int
    booking_reference: str
    provider_id: int
    provider_name_ar: str
    provider_name_en: str
    provider_slug: str
    provider_address_ar: str
    provider_area_ar: str
    provider_governorate_ar: str
    provider_phone: str
    provider_whatsapp: Optional[str] = None
    resource_id: int
    resource_name_ar: str
    resource_name_en: str
    resource_title_ar: str
    service_id: int
    service_name_ar: str
    service_name_en: str
    prep_instructions_ar: Optional[str] = None
    customer_name: str
    customer_phone: str
    customer_phone_local: str
    customer_notes: Optional[str] = None
    appointment_date: date
    start_time: time
    end_time: time
    total_duration_minutes: int
    price_jod: Optional[float] = None
    status: str
    cancellation_reason: Optional[str] = None
    source: str
    reminder_sent: bool
    cancellation_window_hours: int
    can_cancel: bool
    can_reschedule: bool
    can_review: bool
    review: Optional[AppointmentReviewOut] = None
    status_logs: list[StatusLogOut] = []
    created_at: datetime
