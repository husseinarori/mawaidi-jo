"""Super Admin command center schemas."""

from datetime import datetime
from typing import Any, Optional

from pydantic import BaseModel, Field


class GovernorateStatOut(BaseModel):
    governorate_id: int
    name_ar: str
    name_en: str
    providers_count: int
    bookings_count: int


class CategoryStatOut(BaseModel):
    category_id: int
    name_ar: str
    name_en: str
    slug: str
    providers_count: int
    bookings_count: int


class AdminOverviewOut(BaseModel):
    total_providers: int
    approved_providers: int
    pending_providers: int
    suspended_providers: int
    total_appointments: int
    active_appointments: int
    completed_appointments: int
    cancelled_appointments: int
    no_show_appointments: int
    no_show_rate_percent: float
    total_customers: int
    total_notifications_sent: int
    by_governorate: list[GovernorateStatOut]
    by_category: list[CategoryStatOut]


class AdminProviderSummaryOut(BaseModel):
    id: int
    name_ar: str
    name_en: str
    slug: str
    category_name_ar: str
    governorate_name_ar: str
    area_name_ar: str
    owner_name: str
    owner_phone: str
    status: str
    is_featured: bool
    rating_avg: float
    rating_count: int
    booking_mode: str
    appointments_count: int
    created_at: datetime


class AdminProviderStatusUpdate(BaseModel):
    status: str = Field(..., pattern="^(pending_review|approved|suspended)$")
    is_featured: Optional[bool] = None
    note: Optional[str] = None


class AdminCategoryCreateUpdate(BaseModel):
    name_ar: str = Field(..., min_length=2, max_length=120)
    name_en: str = Field(..., min_length=2, max_length=120)
    slug: str = Field(..., min_length=2, max_length=100)
    icon: str = "calendar"
    color_hex: str = "#0D9488"
    description_ar: str = ""
    requires_prep_instructions: bool = False
    default_slot_duration_min: int = Field(default=30, ge=5, le=240)
    is_active: bool = True
    sort_order: int = 0


class AdminCategoryFieldCreate(BaseModel):
    field_key: str = Field(..., min_length=2, max_length=80)
    label_ar: str = Field(..., min_length=2, max_length=150)
    label_en: str = Field(..., min_length=2, max_length=150)
    field_type: str = Field(default="boolean", pattern="^(boolean|select|text|multiselect)$")
    options_json: Optional[list[Any]] = None
    is_required: bool = False


class NotificationOutboxOut(BaseModel):
    id: int
    appointment_id: Optional[int] = None
    provider_id: Optional[int] = None
    recipient_phone: str
    recipient_email: Optional[str] = None
    channel: str
    event_type: str
    message_ar: str
    message_en: str
    delivery_status: str
    created_at: datetime


class AuditLogOut(BaseModel):
    id: int
    actor_user_id: Optional[int] = None
    actor_role: str
    action: str
    entity_type: str
    entity_id: Optional[str] = None
    summary_ar: str
    summary_en: str
    payload_json: Optional[dict[str, Any]] = None
    created_at: datetime
