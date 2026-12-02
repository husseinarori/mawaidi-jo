"""Provider, Resource, Service, and ResourceService models."""

from enum import Enum
from typing import Any, Optional

from sqlalchemy import (
    Boolean,
    Float,
    ForeignKey,
    Index,
    Integer,
    JSON,
    String,
    Text,
    UniqueConstraint,
)
from sqlalchemy.orm import Mapped, mapped_column, relationship

from app.models.base import Base, TimestampMixin


class ProviderStatus(str, Enum):
    PENDING_REVIEW = "pending_review"
    APPROVED = "approved"
    SUSPENDED = "suspended"


class BookingMode(str, Enum):
    INSTANT_CONFIRM = "instant_confirm"
    MANUAL_APPROVAL = "manual_approval"


class Provider(TimestampMixin, Base):
    __tablename__ = "providers"
    __table_args__ = (
        Index("ix_providers_status_gov_area", "status", "governorate_id", "area_id"),
        Index("ix_providers_status_cat", "status", "category_id"),
        Index("ix_providers_featured_rating", "is_featured", "rating_avg"),
    )

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    owner_user_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("users.id", ondelete="RESTRICT"), nullable=False, index=True
    )
    category_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("categories.id", ondelete="RESTRICT"), nullable=False
    )
    governorate_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("governorates.id", ondelete="RESTRICT"), nullable=False
    )
    area_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("areas.id", ondelete="RESTRICT"), nullable=False
    )

    name_ar: Mapped[str] = mapped_column(String(200), nullable=False)
    name_en: Mapped[str] = mapped_column(String(200), nullable=False)
    slug: Mapped[str] = mapped_column(String(200), unique=True, nullable=False, index=True)
    bio_ar: Mapped[str] = mapped_column(Text, default="", nullable=False)
    address_text_ar: Mapped[str] = mapped_column(String(255), default="", nullable=False)
    landmark_ar: Mapped[str] = mapped_column(String(200), default="", nullable=False)
    latitude: Mapped[Optional[float]] = mapped_column(Float, nullable=True)
    longitude: Mapped[Optional[float]] = mapped_column(Float, nullable=True)

    phone_primary: Mapped[str] = mapped_column(String(24), nullable=False)
    phone_whatsapp: Mapped[Optional[str]] = mapped_column(String(24), nullable=True)
    logo_url: Mapped[Optional[str]] = mapped_column(String(400), nullable=True)
    cover_url: Mapped[Optional[str]] = mapped_column(String(400), nullable=True)

    rating_avg: Mapped[float] = mapped_column(Float, default=0.0, nullable=False)
    rating_count: Mapped[int] = mapped_column(Integer, default=0, nullable=False)

    booking_mode: Mapped[str] = mapped_column(
        String(30), default=BookingMode.INSTANT_CONFIRM.value, nullable=False
    )
    cancellation_window_hours: Mapped[int] = mapped_column(Integer, default=3, nullable=False)
    max_advance_booking_days: Mapped[int] = mapped_column(Integer, default=30, nullable=False)
    buffer_minutes_between_slots: Mapped[int] = mapped_column(Integer, default=0, nullable=False)
    metadata_json: Mapped[dict[str, Any]] = mapped_column(JSON, default=dict, nullable=False)

    status: Mapped[str] = mapped_column(
        String(30), default=ProviderStatus.APPROVED.value, nullable=False
    )
    is_featured: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)

    owner: Mapped["User"] = relationship("User", back_populates="owned_providers")
    category: Mapped["Category"] = relationship("Category", back_populates="providers")
    governorate: Mapped["Governorate"] = relationship("Governorate", back_populates="providers")
    area: Mapped["Area"] = relationship("Area", back_populates="providers")

    resources: Mapped[list["Resource"]] = relationship(
        "Resource", back_populates="provider", cascade="all, delete-orphan"
    )
    services: Mapped[list["Service"]] = relationship(
        "Service", back_populates="provider", cascade="all, delete-orphan"
    )
    weekly_schedules: Mapped[list["WeeklySchedule"]] = relationship(
        "WeeklySchedule", back_populates="provider", cascade="all, delete-orphan"
    )
    blocked_periods: Mapped[list["BlockedPeriod"]] = relationship(
        "BlockedPeriod", back_populates="provider", cascade="all, delete-orphan"
    )
    appointments: Mapped[list["Appointment"]] = relationship(
        "Appointment", back_populates="provider"
    )
    reviews: Mapped[list["Review"]] = relationship("Review", back_populates="provider")


class Resource(TimestampMixin, Base):
    __tablename__ = "resources"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    provider_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("providers.id", ondelete="CASCADE"), nullable=False, index=True
    )
    staff_user_id: Mapped[Optional[int]] = mapped_column(
        Integer, ForeignKey("users.id", ondelete="SET NULL"), nullable=True
    )
    name_ar: Mapped[str] = mapped_column(String(150), nullable=False)
    name_en: Mapped[str] = mapped_column(String(150), nullable=False)
    title_ar: Mapped[str] = mapped_column(String(150), default="", nullable=False)
    specialty_ar: Mapped[str] = mapped_column(String(150), default="", nullable=False)
    avatar_url: Mapped[Optional[str]] = mapped_column(String(400), nullable=True)
    capacity_per_slot: Mapped[int] = mapped_column(Integer, default=1, nullable=False)
    is_active: Mapped[bool] = mapped_column(Boolean, default=True, nullable=False)

    provider: Mapped["Provider"] = relationship("Provider", back_populates="resources")
    staff_user: Mapped[Optional["User"]] = relationship("User", back_populates="staff_resources")
    resource_services: Mapped[list["ResourceService"]] = relationship(
        "ResourceService", back_populates="resource", cascade="all, delete-orphan"
    )
    weekly_schedules: Mapped[list["WeeklySchedule"]] = relationship(
        "WeeklySchedule", back_populates="resource", cascade="all, delete-orphan"
    )
    blocked_periods: Mapped[list["BlockedPeriod"]] = relationship(
        "BlockedPeriod", back_populates="resource", cascade="all, delete-orphan"
    )


class Service(TimestampMixin, Base):
    __tablename__ = "services"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    provider_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("providers.id", ondelete="CASCADE"), nullable=False, index=True
    )
    name_ar: Mapped[str] = mapped_column(String(180), nullable=False)
    name_en: Mapped[str] = mapped_column(String(180), nullable=False)
    description_ar: Mapped[str] = mapped_column(Text, default="", nullable=False)
    duration_minutes: Mapped[int] = mapped_column(Integer, default=30, nullable=False)
    price_jod: Mapped[Optional[float]] = mapped_column(Float, nullable=True)
    prep_instructions_ar: Mapped[Optional[str]] = mapped_column(Text, nullable=True)
    is_active: Mapped[bool] = mapped_column(Boolean, default=True, nullable=False)

    provider: Mapped["Provider"] = relationship("Provider", back_populates="services")
    resource_services: Mapped[list["ResourceService"]] = relationship(
        "ResourceService", back_populates="service", cascade="all, delete-orphan"
    )


class ResourceService(TimestampMixin, Base):
    __tablename__ = "resource_services"
    __table_args__ = (UniqueConstraint("resource_id", "service_id", name="uq_resource_service"),)

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    resource_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("resources.id", ondelete="CASCADE"), nullable=False, index=True
    )
    service_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("services.id", ondelete="CASCADE"), nullable=False, index=True
    )
    custom_duration_minutes: Mapped[Optional[int]] = mapped_column(Integer, nullable=True)
    custom_price_jod: Mapped[Optional[float]] = mapped_column(Float, nullable=True)

    resource: Mapped["Resource"] = relationship("Resource", back_populates="resource_services")
    service: Mapped["Service"] = relationship("Service", back_populates="resource_services")
