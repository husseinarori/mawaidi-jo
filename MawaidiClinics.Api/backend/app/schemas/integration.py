"""API Key and Integration/Webhook schemas."""

from datetime import datetime
from typing import Any, Optional

from pydantic import BaseModel, Field


class ApiKeyCreateRequest(BaseModel):
    name: str = Field(..., min_length=2, max_length=120)
    provider_id: Optional[int] = None
    scopes: list[str] = ["read:slots", "write:bookings", "read:providers"]


class ApiKeyOut(BaseModel):
    id: int
    name: str
    key_prefix: str
    provider_id: Optional[int] = None
    scopes_json: list[str]
    is_active: bool
    last_used_at: Optional[datetime] = None
    created_at: datetime


class ApiKeyCreatedOut(ApiKeyOut):
    raw_key: str


class WebhookTestRequest(BaseModel):
    event_type: str = "booking.confirmed"
    target_url: Optional[str] = None
    payload: dict[str, Any] = {}


class WebhookTestOut(BaseModel):
    status: str
    simulated_delivery: bool
    timestamp: datetime
    headers: dict[str, str]
    body: dict[str, Any]
