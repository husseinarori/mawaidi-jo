"""Authentication & RBAC schemas."""

from typing import Optional

from pydantic import BaseModel, EmailStr, Field


class RegisterRequest(BaseModel):
    full_name: str = Field(..., min_length=2, max_length=150)
    phone: str = Field(..., min_length=9, max_length=24)
    email: Optional[EmailStr] = None
    password: str = Field(..., min_length=6, max_length=128)
    role: str = Field(default="customer", pattern="^(customer|provider_owner)$")


class LoginRequest(BaseModel):
    identifier: str = Field(..., min_length=3, max_length=180, description="Jordanian phone or email")
    password: str = Field(..., min_length=1, max_length=128)


class DemoSwitchRequest(BaseModel):
    role_key: str = Field(
        ...,
        pattern="^(customer|clinic_owner|barber_owner|lab_manager|super_admin)$",
    )


class UserOut(BaseModel):
    id: int
    full_name: str
    phone: str
    phone_local: str
    email: Optional[str] = None
    role: str
    is_active: bool
    is_verified: bool
    provider_id: Optional[int] = None
    provider_name_ar: Optional[str] = None
    provider_name_en: Optional[str] = None


class TokenResponse(BaseModel):
    access_token: str
    refresh_token: str
    token_type: str = "bearer"
    user: UserOut


class DemoAccountOut(BaseModel):
    role_key: str
    label_ar: str
    label_en: str
    phone: str
    email: str
    password: str
    role: str
    provider_name_ar: Optional[str] = None
