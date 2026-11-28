"""Provider management portal schemas."""

from datetime import date, datetime, time
from typing import Any, Optional

from pydantic import BaseModel, Field

from app.schemas.booking import AppointmentOut


class ResourceUtilizationOut(BaseModel):
    resource_id: int
    name_ar: str
    name_en: str
    bookings_count: int
    booked_minutes: int


class ProviderDashboardStatsOut(BaseModel):
    provider_id: int
    provider_name_ar: str
    provider_name_en: str
    date: date
    today_total: int
    today_confirmed: int
    today_pending: int
    today_checked_in: int
    today_in_progress: int
    today_completed: int
    today_cancelled: int
    today_no_show: int
    utilization_percent: float
    estimated_revenue_jod: float
    upcoming_appointments: list[AppointmentOut]
    resource_utilization: list[ResourceUtilizationOut]


class WalkInCreateRequest(BaseModel):
    service_id: int
    resource_id: Optional[int] = None
    appointment_date: date
    start_time: time
    customer_name: str = Field(..., min_length=2, max_length=150)
    customer_phone: str = Field(..., min_length=9, max_length=24)
    customer_notes: Optional[str] = Field(default=None, max_length=500)


class AppointmentStatusUpdateRequest(BaseModel):
    action: str = Field(
        ...,
        pattern="^(confirm|check_in|start|complete|no_show|cancel)$",
    )
    note: Optional[str] = Field(default=None, max_length=400)


class ServiceIn(BaseModel):
    name_ar: str = Field(..., min_length=2, max_length=180)
    name_en: str = Field(..., min_length=2, max_length=180)
    description_ar: str = ""
    duration_minutes: int = Field(..., ge=5, le=480)
    price_jod: Optional[float] = Field(default=None, ge=0)
    prep_instructions_ar: Optional[str] = None
    is_active: bool = True


class ResourceIn(BaseModel):
    name_ar: str = Field(..., min_length=2, max_length=150)
    name_en: str = Field(..., min_length=2, max_length=150)
    title_ar: str = ""
    specialty_ar: str = ""
    capacity_per_slot: int = Field(default=1, ge=1, le=50)
    is_active: bool = True
    service_ids: list[int] = []


class ScheduleBreakIn(BaseModel):
    break_start: time
    break_end: time
    label_ar: str = "استراحة صلاة وغداء"


class WeeklyScheduleItemIn(BaseModel):
    resource_id: Optional[int] = None
    day_of_week: int = Field(..., ge=0, le=6)
    start_time: time
    end_time: time
    is_working_day: bool = True
    breaks: list[ScheduleBreakIn] = []


class SchedulesBulkUpdateRequest(BaseModel):
    schedules: list[WeeklyScheduleItemIn]


class BlockedPeriodCreateRequest(BaseModel):
    resource_id: Optional[int] = None
    start_datetime: datetime
    end_datetime: datetime
    reason_ar: str = Field(default="إغلاق طارئ / إجازة", min_length=2, max_length=255)


class BlockedPeriodOut(BaseModel):
    id: int
    provider_id: int
    resource_id: Optional[int] = None
    resource_name_ar: Optional[str] = None
    start_datetime: datetime
    end_datetime: datetime
    reason_ar: str


class ProviderSettingsUpdateRequest(BaseModel):
    name_ar: Optional[str] = None
    name_en: Optional[str] = None
    bio_ar: Optional[str] = None
    address_text_ar: Optional[str] = None
    landmark_ar: Optional[str] = None
    phone_primary: Optional[str] = None
    phone_whatsapp: Optional[str] = None
    booking_mode: Optional[str] = Field(default=None, pattern="^(instant_confirm|manual_approval)$")
    cancellation_window_hours: Optional[int] = Field(default=None, ge=0, le=168)
    max_advance_booking_days: Optional[int] = Field(default=None, ge=1, le=180)
    buffer_minutes_between_slots: Optional[int] = Field(default=None, ge=0, le=120)
    metadata_json: Optional[dict[str, Any]] = None
