"""Appointments, status audit logs, verified reviews, and notification outbox."""

from datetime import date, datetime, time
from enum import Enum
from typing import Optional

from sqlalchemy import (
    Boolean,
    Date,
    DateTime,
    Float,
    ForeignKey,
    Index,
    Integer,
    String,
    Text,
    Time,
    func,
)
from sqlalchemy.orm import Mapped, mapped_column, relationship

from app.models.base import Base, TimestampMixin


class AppointmentStatus(str, Enum):
    PENDING = "pending"
    CONFIRMED = "confirmed"
    CHECKED_IN = "checked_in"
    IN_PROGRESS = "in_progress"
    COMPLETED = "completed"
    CANCELLED_BY_CUSTOMER = "cancelled_by_customer"
    CANCELLED_BY_PROVIDER = "cancelled_by_provider"
    NO_SHOW = "no_show"


NON_BLOCKING_STATUSES = {
    AppointmentStatus.CANCELLED_BY_CUSTOMER.value,
    AppointmentStatus.CANCELLED_BY_PROVIDER.value,
    AppointmentStatus.NO_SHOW.value,
}

ACTIVE_BOOKING_STATUSES = {
    AppointmentStatus.PENDING.value,
    AppointmentStatus.CONFIRMED.value,
    AppointmentStatus.CHECKED_IN.value,
    AppointmentStatus.IN_PROGRESS.value,
}


class AppointmentSource(str, Enum):
    WEB = "web"
    MOBILE_API = "mobile_api"
    WALK_IN_PANEL = "walk_in_panel"


class Appointment(TimestampMixin, Base):
    __tablename__ = "appointments"
    __table_args__ = (
        Index("ix_appt_provider_date_status", "provider_id", "appointment_date", "status"),
        Index(
            "ix_appt_resource_date_time",
            "resource_id",
            "appointment_date",
            "start_time",
            "end_time",
        ),
        Index("ix_appt_phone_date", "customer_phone", "appointment_date"),
    )

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    booking_reference: Mapped[str] = mapped_column(String(32), unique=True, nullable=False, index=True)
    provider_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("providers.id", ondelete="RESTRICT"), nullable=False
    )
    resource_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("resources.id", ondelete="RESTRICT"), nullable=False
    )
    service_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("services.id", ondelete="RESTRICT"), nullable=False
    )
    customer_user_id: Mapped[Optional[int]] = mapped_column(
        Integer, ForeignKey("users.id", ondelete="SET NULL"), nullable=True
    )

    customer_name: Mapped[str] = mapped_column(String(150), nullable=False)
    customer_phone: Mapped[str] = mapped_column(String(24), nullable=False)
    customer_notes: Mapped[Optional[str]] = mapped_column(Text, nullable=True)

    appointment_date: Mapped[date] = mapped_column(Date, nullable=False)
    start_time: Mapped[time] = mapped_column(Time, nullable=False)
    end_time: Mapped[time] = mapped_column(Time, nullable=False)
    total_duration_minutes: Mapped[int] = mapped_column(Integer, nullable=False)
    price_jod: Mapped[Optional[float]] = mapped_column(Float, nullable=True)

    status: Mapped[str] = mapped_column(
        String(32), default=AppointmentStatus.CONFIRMED.value, nullable=False
    )
    cancellation_reason: Mapped[Optional[str]] = mapped_column(Text, nullable=True)
    source: Mapped[str] = mapped_column(
        String(30), default=AppointmentSource.WEB.value, nullable=False
    )
    reminder_sent: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)

    provider: Mapped["Provider"] = relationship("Provider", back_populates="appointments")
    resource: Mapped["Resource"] = relationship("Resource")
    service: Mapped["Service"] = relationship("Service")
    status_logs: Mapped[list["AppointmentStatusLog"]] = relationship(
        "AppointmentStatusLog", back_populates="appointment", cascade="all, delete-orphan"
    )
    review: Mapped[Optional["Review"]] = relationship(
        "Review", back_populates="appointment", uselist=False, cascade="all, delete-orphan"
    )


class AppointmentStatusLog(Base):
    __tablename__ = "appointment_status_logs"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    appointment_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("appointments.id", ondelete="CASCADE"), nullable=False, index=True
    )
    old_status: Mapped[Optional[str]] = mapped_column(String(32), nullable=True)
    new_status: Mapped[str] = mapped_column(String(32), nullable=False)
    changed_by_role: Mapped[str] = mapped_column(String(40), nullable=False)
    note: Mapped[Optional[str]] = mapped_column(Text, nullable=True)
    created_at: Mapped[datetime] = mapped_column(
        DateTime(timezone=True), server_default=func.now(), nullable=False
    )

    appointment: Mapped["Appointment"] = relationship("Appointment", back_populates="status_logs")


class Review(TimestampMixin, Base):
    __tablename__ = "reviews"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    appointment_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("appointments.id", ondelete="CASCADE"), unique=True, nullable=False
    )
    provider_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("providers.id", ondelete="CASCADE"), nullable=False, index=True
    )
    customer_name: Mapped[str] = mapped_column(String(150), nullable=False)
    rating: Mapped[int] = mapped_column(Integer, nullable=False)
    comment: Mapped[Optional[str]] = mapped_column(Text, nullable=True)

    appointment: Mapped["Appointment"] = relationship("Appointment", back_populates="review")
    provider: Mapped["Provider"] = relationship("Provider", back_populates="reviews")


class NotificationOutbox(TimestampMixin, Base):
    __tablename__ = "notification_outbox"
    __table_args__ = (Index("ix_notif_created_channel", "created_at", "channel"),)

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    appointment_id: Mapped[Optional[int]] = mapped_column(
        Integer, ForeignKey("appointments.id", ondelete="SET NULL"), nullable=True
    )
    provider_id: Mapped[Optional[int]] = mapped_column(
        Integer, ForeignKey("providers.id", ondelete="SET NULL"), nullable=True
    )
    recipient_phone: Mapped[str] = mapped_column(String(24), nullable=False)
    recipient_email: Mapped[Optional[str]] = mapped_column(String(180), nullable=True)
    channel: Mapped[str] = mapped_column(String(20), default="whatsapp", nullable=False)
    event_type: Mapped[str] = mapped_column(String(50), nullable=False)
    message_ar: Mapped[str] = mapped_column(Text, nullable=False)
    message_en: Mapped[str] = mapped_column(Text, nullable=False)
    delivery_status: Mapped[str] = mapped_column(String(24), default="delivered", nullable=False)
