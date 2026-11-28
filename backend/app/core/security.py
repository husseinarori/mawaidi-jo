"""Security utilities: Jordanian phone normalization, scrypt hashing, JWT, and API keys."""

from datetime import datetime, timedelta, timezone
import hashlib
import hmac
import re
import secrets
from typing import Any, Optional

import jwt

from app.core.config import get_settings
from app.core.exceptions import AppException


JORDAN_PHONE_RE = re.compile(r"^\+9627[789]\d{7}$")


def normalize_jordan_phone(raw: str) -> str:
    """Normalize and strictly validate Jordanian mobile numbers (+9627[789]XXXXXXX or 07[789]XXXXXXX)."""
    if not raw or not isinstance(raw, str):
        raise AppException(
            status_code=422,
            code="INVALID_PHONE",
            message_ar="رقم الهاتف الأردني مطلوب",
            message_en="Jordanian phone number is required",
        )

    cleaned = re.sub(r"[\s\-\(\)]", "", raw.strip())
    if cleaned.startswith("00962"):
        cleaned = "+962" + cleaned[5:]
    elif cleaned.startswith("962"):
        cleaned = "+962" + cleaned[3:]
    elif cleaned.startswith("07"):
        cleaned = "+962" + cleaned[1:]
    elif cleaned.startswith("7") and len(cleaned) == 9:
        cleaned = "+962" + cleaned

    if not JORDAN_PHONE_RE.match(cleaned):
        raise AppException(
            status_code=422,
            code="INVALID_JORDAN_PHONE",
            message_ar="رقم الهاتف غير صالح. يرجى إدخال رقم خلوي أردني يبدأ بـ 077 أو 078 أو 079",
            message_en="Invalid Jordanian mobile number. Must start with 077, 078, or 079 (or +9627...)",
        )
    return cleaned


def format_local_jordan_phone(normalized: str) -> str:
    """Format canonical +9627XXXXXXXX as local 07XXXXXXXX."""
    if normalized.startswith("+962") and len(normalized) == 13:
        return "0" + normalized[4:]
    return normalized


def hash_password(password: str) -> str:
    """Hash password with stdlib scrypt and random 16-byte salt."""
    salt = secrets.token_bytes(16)
    derived = hashlib.scrypt(password.encode("utf-8"), salt=salt, n=2**14, r=8, p=1, dklen=32)
    return f"scrypt${salt.hex()}${derived.hex()}"


def verify_password(plain_password: str, stored_hash: str) -> bool:
    """Constant-time verification of scrypt password hash."""
    try:
        scheme, salt_hex, hash_hex = stored_hash.split("$", 2)
        if scheme != "scrypt":
            return False
        salt = bytes.fromhex(salt_hex)
        expected = bytes.fromhex(hash_hex)
        derived = hashlib.scrypt(plain_password.encode("utf-8"), salt=salt, n=2**14, r=8, p=1, dklen=32)
        return hmac.compare_digest(derived, expected)
    except Exception:
        return False


def create_token(
    user_id: int,
    role: str,
    token_type: str = "access",
    expires_delta: Optional[timedelta] = None,
    extra_claims: Optional[dict[str, Any]] = None,
) -> str:
    settings = get_settings()
    now = datetime.now(timezone.utc)
    if expires_delta is None:
        if token_type == "refresh":
            expires_delta = timedelta(days=settings.REFRESH_TOKEN_EXPIRE_DAYS)
        else:
            expires_delta = timedelta(minutes=settings.ACCESS_TOKEN_EXPIRE_MINUTES)

    payload: dict[str, Any] = {
        "sub": str(user_id),
        "role": role,
        "type": token_type,
        "iat": int(now.timestamp()),
        "exp": int((now + expires_delta).timestamp()),
    }
    if extra_claims:
        payload.update(extra_claims)

    return jwt.encode(payload, settings.JWT_SECRET_KEY, algorithm=settings.JWT_ALGORITHM)


def decode_token(token: str) -> dict[str, Any]:
    settings = get_settings()
    try:
        return jwt.decode(token, settings.JWT_SECRET_KEY, algorithms=[settings.JWT_ALGORITHM])
    except jwt.ExpiredSignatureError as exc:
        raise AppException(
            status_code=401,
            code="TOKEN_EXPIRED",
            message_ar="انتهت صلاحية الجلسة، يرجى تسجيل الدخول مجدداً",
            message_en="Authentication token has expired",
        ) from exc
    except jwt.InvalidTokenError as exc:
        raise AppException(
            status_code=401,
            code="INVALID_TOKEN",
            message_ar="رمز الدخول غير صالح",
            message_en="Invalid authentication token",
        ) from exc


def generate_api_key() -> tuple[str, str, str]:
    """Generate a partner API key, prefix, and SHA-256 hash."""
    raw = f"mwd_live_{secrets.token_urlsafe(24)}"
    prefix = raw[:16]
    key_hash = hash_api_key(raw)
    return raw, prefix, key_hash


def hash_api_key(raw_key: str) -> str:
    return hashlib.sha256(raw_key.encode("utf-8")).hexdigest()
