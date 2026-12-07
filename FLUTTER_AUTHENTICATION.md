# Flutter Patient App Authentication, Refresh & Booking Idempotency — Mawaidi

## 1. Platform-Aware API Base URL (`lib/core/config/api_config.dart`)

- Supports build-time override via `--dart-define=API_BASE_URL=https://api.example.com/api/v1`.
- **Web / Windows / macOS / Linux default:** `http://localhost:5190/api/v1`.
- **Android Emulator default:** `http://10.0.2.2:5190/api/v1`.
- For physical Android devices on LAN, pass `--dart-define=API_BASE_URL=http://<LAN_IP>:5190/api/v1`.

---

## 2. Secure Token Storage (`lib/data/services/session_service.dart`)

- Uses `SecureTokenStore` backed by `FlutterSecureStorage` (`flutter_secure_storage` v10: custom Android ciphers / WebCrypto store on web), replacing plaintext `SharedPreferences` storage for `mwd_patient_token` and `mwd_patient_refresh_token`.
- Automatically scrubs any legacy plaintext token keys from `SharedPreferences` on read/write and `clearAuth()`.
- Exposes `InMemorySecureTokenStore` for deterministic automated unit and widget tests.

---

## 3. Single-Flight Refresh Token Rotation (`lib/data/services/api_client.dart`, `lib/state/app_state.dart`)

1. All authenticated API calls attach `Authorization: Bearer <token>`.
2. When an authenticated endpoint returns `401 Unauthorized`, concurrent callers share a single `_refreshInFlight` `Future<bool>` (`_performSingleFlightRefresh()`), guaranteeing `/patient/auth/refresh` is invoked **once** rather than triggering concurrent reuse-detection compromises.
3. On successful refresh, both the rotated `token` and `refreshToken` are persisted to `SecureTokenStore`, and the failed request is retried **at most once**.
4. Requests to `/auth/refresh` (`skipRefresh: true`) never trigger recursive refresh attempts.
5. If refresh fails or the retried request returns `401`, `onUnauthorized` clears stored credentials (`clearAuth()`), clears user state, and updates listeners cleanly.

---

## 4. Arabic/English Error Mapping & Safe Booking Submission

- **`ApiClient` Error Handling:**
  Translates HTTP `400`, `401`, `403`, `404`, `409`, `422`, `429`, `500+`, `TimeoutException` (`408`), and network exceptions (`0`) into clear localized Arabic/English messages (`langProvider`), never auto-retrying unsafe `POST` bookings on network timeout.
- **`BookingFlowScreen` Idempotency & `409 Conflict` Handling:**
  - Disables submit button and blocks double-taps via `_submitting`.
  - Computes a stable per-slot `X-Idempotency-Key` (`mwd-<clinicId>-<doctorId>-<timestamp>`) passed to `POST /api/v1/appointments`. Retrying after an uncertain timeout for the same slot returns the existing booking without duplication.
  - On `409 Conflict`, clears the old idempotency key, notifies the user in Arabic that the slot is no longer available, reloads live doctor slots, and returns the user to step 1 (`Slot` selection) without automatic rebooking.
- **`AppointmentDetailsScreen`:** Guarded modal save state prevents duplicate reschedule requests and reloads live slots on `409 Conflict`.
