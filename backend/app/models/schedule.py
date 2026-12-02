"""Weekly working hours, breaks, and blocked periods (day_of_week: 0=Sunday .. 6=Saturday)."""

from datetime import datetime, time
from typing import Optional

from sqlalchemy import Boolean, DateTime, ForeignKey, Index, Integer, String, Time
from sqlalchemy.orm import Mapped, mapped_column, relationship

from app.models.base import Base, TimestampMixin


class WeeklySchedule(TimestampMixin, Base):
    __tablename__ = "weekly_schedules"
    __table_args__ = (
        Index("ix_weekly_sched_provider_day", "provider_id", "resource_id", "day_of_week"),
    )

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    provider_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("providers.id", ondelete="CASCADE"), nullable=False
    )
    resource_id: Mapped[Optional[int]] = mapped_column(
        Integer, ForeignKey("resources.id", ondelete="CASCADE"), nullable=True
    )
    # 0=Sunday, 1=Monday, 2=Tuesday, 3=Wednesday, 4=Thursday, 5=Friday, 6=Saturday
    day_of_week: Mapped[int] = mapped_column(Integer, nullable=False)
    start_time: Mapped[time] = mapped_column(Time, nullable=False)
    end_time: Mapped[time] = mapped_column(Time, nullable=False)
    is_working_day: Mapped[bool] = mapped_column(Boolean, default=True, nullable=False)

    provider: Mapped["Provider"] = relationship("Provider", back_populates="weekly_schedules")
    resource: Mapped[Optional["Resource"]] = relationship("Resource", back_populates="weekly_schedules")
    breaks: Mapped[list["ScheduleBreak"]] = relationship(
        "ScheduleBreak", back_populates="weekly_schedule", cascade="all, delete-orphan"
    )


class ScheduleBreak(TimestampMixin, Base):
    __tablename__ = "schedule_breaks"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    weekly_schedule_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("weekly_schedules.id", ondelete="CASCADE"), nullable=False, index=True
    )
    break_start: Mapped[time] = mapped_column(Time, nullable=False)
    break_end: Mapped[time] = mapped_column(Time, nullable=False)
    label_ar: Mapped[str] = mapped_column(String(150), default="استراحة", nullable=False)

    weekly_schedule: Mapped["WeeklySchedule"] = relationship(
        "WeeklySchedule", back_populates="breaks"
    )


class BlockedPeriod(TimestampMixin, Base):
    __tablename__ = "blocked_periods"
    __table_args__ = (
        Index("ix_blocked_provider_range", "provider_id", "start_datetime", "end_datetime"),
    )

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    provider_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("providers.id", ondelete="CASCADE"), nullable=False
    )
    resource_id: Mapped[Optional[int]] = mapped_column(
        Integer, ForeignKey("resources.id", ondelete="CASCADE"), nullable=True
    )
    start_datetime: Mapped[datetime] = mapped_column(DateTime(timezone=False), nullable=False)
    end_datetime: Mapped[datetime] = mapped_column(DateTime(timezone=False), nullable=False)
    reason_ar: Mapped[str] = mapped_column(String(255), default="وقت مغلق", nullable=False)

    provider: Mapped["Provider"] = relationship("Provider", back_populates="blocked_periods")
    resource: Mapped[Optional["Resource"]] = relationship(
        "Resource", back_populates="blocked_periods"
    )
