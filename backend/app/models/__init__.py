"""Export all ORM models so Alembic and SQLAlchemy metadata register every table."""

from app.models.base import Base
from app.models.booking import (
    ACTIVE_BOOKING_STATUSES,
    NON_BLOCKING_STATUSES,
    Appointment,
    AppointmentSource,
    AppointmentStatus,
    AppointmentStatusLog,
    NotificationOutbox,
    Review,
)
from app.models.category import Category, CategoryField
from app.models.location import Area, Governorate
from app.models.provider import (
    BookingMode,
    Provider,
    ProviderStatus,
    Resource,
    ResourceService,
    Service,
)
from app.models.schedule import BlockedPeriod, ScheduleBreak, WeeklySchedule
from app.models.user import ApiKey, AuditLog, Role, User, UserRole

__all__ = [
    "Base",
    "Governorate",
    "Area",
    "Category",
    "CategoryField",
    "Role",
    "User",
    "UserRole",
    "ApiKey",
    "AuditLog",
    "Provider",
    "ProviderStatus",
    "BookingMode",
    "Resource",
    "Service",
    "ResourceService",
    "WeeklySchedule",
    "ScheduleBreak",
    "BlockedPeriod",
    "Appointment",
    "AppointmentStatus",
    "AppointmentSource",
    "NON_BLOCKING_STATUSES",
    "ACTIVE_BOOKING_STATUSES",
    "AppointmentStatusLog",
    "Review",
    "NotificationOutbox",
]
