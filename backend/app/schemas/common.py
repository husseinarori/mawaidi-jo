"""Shared response schemas."""

from typing import Optional

from pydantic import BaseModel


class MessageResponse(BaseModel):
    message_ar: str
    message_en: str
    id: Optional[int] = None
