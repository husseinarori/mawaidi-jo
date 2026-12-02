"""Location models: Governorates and Areas across Jordan."""

from sqlalchemy import Boolean, ForeignKey, Index, Integer, String
from sqlalchemy.orm import Mapped, mapped_column, relationship

from app.models.base import Base, TimestampMixin


class Governorate(TimestampMixin, Base):
    __tablename__ = "governorates"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    name_ar: Mapped[str] = mapped_column(String(100), nullable=False)
    name_en: Mapped[str] = mapped_column(String(100), nullable=False)
    slug: Mapped[str] = mapped_column(String(100), unique=True, nullable=False, index=True)
    is_active: Mapped[bool] = mapped_column(Boolean, default=True, nullable=False)
    sort_order: Mapped[int] = mapped_column(Integer, default=0, nullable=False)

    areas: Mapped[list["Area"]] = relationship(
        "Area", back_populates="governorate", cascade="all, delete-orphan"
    )
    providers: Mapped[list["Provider"]] = relationship("Provider", back_populates="governorate")


class Area(TimestampMixin, Base):
    __tablename__ = "areas"
    __table_args__ = (Index("ix_areas_gov_active", "governorate_id", "is_active"),)

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    governorate_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("governorates.id", ondelete="CASCADE"), nullable=False
    )
    name_ar: Mapped[str] = mapped_column(String(120), nullable=False)
    name_en: Mapped[str] = mapped_column(String(120), nullable=False)
    slug: Mapped[str] = mapped_column(String(120), unique=True, nullable=False, index=True)
    is_active: Mapped[bool] = mapped_column(Boolean, default=True, nullable=False)

    governorate: Mapped["Governorate"] = relationship("Governorate", back_populates="areas")
    providers: Mapped[list["Provider"]] = relationship("Provider", back_populates="area")
