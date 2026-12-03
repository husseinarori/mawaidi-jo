"""Sector categories and dynamic per-category metadata field schemas."""

from typing import Any, Optional

from sqlalchemy import Boolean, ForeignKey, Integer, JSON, String, Text, UniqueConstraint
from sqlalchemy.orm import Mapped, mapped_column, relationship

from app.models.base import Base, TimestampMixin


class Category(TimestampMixin, Base):
    __tablename__ = "categories"

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    name_ar: Mapped[str] = mapped_column(String(120), nullable=False)
    name_en: Mapped[str] = mapped_column(String(120), nullable=False)
    slug: Mapped[str] = mapped_column(String(100), unique=True, nullable=False, index=True)
    icon: Mapped[str] = mapped_column(String(60), default="calendar", nullable=False)
    color_hex: Mapped[str] = mapped_column(String(16), default="#0D9488", nullable=False)
    description_ar: Mapped[str] = mapped_column(Text, default="", nullable=False)
    requires_prep_instructions: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)
    default_slot_duration_min: Mapped[int] = mapped_column(Integer, default=30, nullable=False)
    is_active: Mapped[bool] = mapped_column(Boolean, default=True, nullable=False)
    sort_order: Mapped[int] = mapped_column(Integer, default=0, nullable=False)

    fields: Mapped[list["CategoryField"]] = relationship(
        "CategoryField", back_populates="category", cascade="all, delete-orphan"
    )
    providers: Mapped[list["Provider"]] = relationship("Provider", back_populates="category")


class CategoryField(TimestampMixin, Base):
    __tablename__ = "category_fields"
    __table_args__ = (UniqueConstraint("category_id", "field_key", name="uq_cat_field_key"),)

    id: Mapped[int] = mapped_column(Integer, primary_key=True, autoincrement=True)
    category_id: Mapped[int] = mapped_column(
        Integer, ForeignKey("categories.id", ondelete="CASCADE"), nullable=False, index=True
    )
    field_key: Mapped[str] = mapped_column(String(80), nullable=False)
    label_ar: Mapped[str] = mapped_column(String(150), nullable=False)
    label_en: Mapped[str] = mapped_column(String(150), nullable=False)
    field_type: Mapped[str] = mapped_column(String(30), default="boolean", nullable=False)
    options_json: Mapped[Optional[list[Any]]] = mapped_column(JSON, nullable=True)
    is_required: Mapped[bool] = mapped_column(Boolean, default=False, nullable=False)

    category: Mapped["Category"] = relationship("Category", back_populates="fields")
