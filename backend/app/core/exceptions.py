"""Structured bilingual (Arabic & English) exceptions and FastAPI handlers."""

from typing import Any, Optional

from fastapi import HTTPException, Request
from fastapi.responses import JSONResponse


class AppException(HTTPException):
    def __init__(
        self,
        status_code: int,
        code: str,
        message_ar: str,
        message_en: str,
        details: Optional[dict[str, Any]] = None,
    ) -> None:
        self.code = code
        self.message_ar = message_ar
        self.message_en = message_en
        self.details = details or {}
        super().__init__(status_code=status_code, detail=message_en)


async def app_exception_handler(_request: Request, exc: AppException) -> JSONResponse:
    return JSONResponse(
        status_code=exc.status_code,
        content={
            "detail": exc.message_en,
            "error": {
                "code": exc.code,
                "message_ar": exc.message_ar,
                "message_en": exc.message_en,
                "details": exc.details,
            },
        },
    )
