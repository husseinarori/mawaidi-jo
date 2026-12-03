"""Public discovery, search, profile, and real-time slot schemas."""

from datetime import date, datetime, time
from typing import Any, Optional

from pydantic import BaseModel


class AreaOut(BaseModel):
    id: int
    governorate_id: int
    name_ar: str
    name_en: str
    slug: str
    provider_count: int = 0


class GovernorateOut(BaseModel):
    id: int
    name_ar: str
    name_en: str
    slug: str
    sort_order: int
    provider_count: int = 0
    areas: list[AreaOut] = []


class CategoryFieldOut(BaseModel):
    id: int
    field_key: str
    label_ar: str
    label_en: str
    field_type: str
    options_json: Optional[list[Any]] = None
    is_required: bool


class CategoryOut(BaseModel):
    id: int
    name_ar: str
    name_en: str
    slug: str
    icon: str
    color_hex: str
    description_ar: str
    requires_prep_instructions: bool
    default_slot_duration_min: int
    sort_order: int
    active_provider_count: int = 0
    fields: list[CategoryFieldOut] = []


class ServiceOut(BaseModel):
    id: int
    provider_id: int
    name_ar: str
    name_en: str
    description_ar: str
    duration_minutes: int
    price_jod: Optional[float] = None
    prep_instructions_ar: Optional[str] = None
    is_active: bool


class ResourceOut(BaseModel):
    id: int
    provider_id: int
    name_ar: str
    name_en: str
    title_ar: str
    specialty_ar: str
    avatar_url: Optional[str] = None
    capacity_per_slot: int
    is_active: bool
    service_ids: list[int] = []


class ScheduleBreakOut(BaseModel):
    id: int
    break_start: time
    break_end: time
    label_ar: str


class WeeklyScheduleOut(BaseModel):
    id: int
    resource_id: Optional[int] = None
    day_of_week: int
    start_time: time
    end_time: time
    is_working_day: bool
    breaks: list[ScheduleBreakOut] = []


class ReviewOut(BaseModel):
    id: int
    customer_name: str
    rating: int
    comment: Optional[str] = None
    created_at: datetime


class NextAvailableOut(BaseModel):
    date: date
    start_time: time
    end_time: time
    resource_id: int
    resource_name_ar: str
    resource_name_en: str
    service_id: Optional[int] = None
    service_name_ar: Optional[str] = None
    label_ar: str
    label_en: str


class ProviderCardOut(BaseModel):
    id: int
    name_ar: str
    name_en: str
    slug: str
    bio_ar: str
    address_text_ar: str
    landmark_ar: str
    category_id: int
    category_name_ar: str
    category_name_en: str
    category_slug: str
    category_color: str
    governorate_id: int
    governorate_name_ar: str
    governorate_name_en: str
    area_id: int
    area_name_ar: str
    area_name_en: str
    phone_primary: str
    phone_whatsapp: Optional[str] = None
    rating_avg: float
    rating_count: int
    booking_mode: str
    is_featured: bool
    price_min_jod: Optional[float] = None
    price_max_jod: Optional[float] = None
    services_count: int = 0
    resources_count: int = 0
    metadata_json: dict[str, Any] = {}
    next_available: Optional[NextAvailableOut] = None


class ProviderListOut(BaseModel):
    items: list[ProviderCardOut]
    total: int
    page: int
    page_size: int
    total_pages: int


class ProviderDetailOut(ProviderCardOut):
    latitude: Optional[float] = None
    longitude: Optional[float] = None
    cancellation_window_hours: int
    max_advance_booking_days: int
    buffer_minutes_between_slots: int
    status: str
    services: list[ServiceOut] = []
    resources: list[ResourceOut] = []
    weekly_schedules: list[WeeklyScheduleOut] = []
    reviews: list[ReviewOut] = []


class SlotResourceOut(BaseModel):
    id: int
    name_ar: str
    name_en: str
    title_ar: str
    capacity_per_slot: int
    remaining_capacity: int


class TimeSlotOut(BaseModel):
    start_time: time
    end_time: time
    period: str
    is_peak_hour: bool
    available_resources: list[SlotResourceOut]


class SlotsResponseOut(BaseModel):
    provider_id: int
    service_id: int
    duration_minutes: int
    date: date
    day_of_week: int
    is_working_day: bool
    slots: list[TimeSlotOut]
    message_ar: str
    message_en: str
