# Super Admin Integration Guide — Mawaidi

## 1. Phase 3/4 Authentication Alignment (`wwwroot/super-admin.html`)

- Authenticates exclusively via `POST /api/v1/auth/admin-login` backed by `SuperAdminAccounts` (BCrypt cost `12`, lockout enforcement).
- Legacy `X-Admin-Key` header bypass does not exist on backend or frontend.
- Disabled accounts and forged/expired tokens are rejected (`401`/`403`).

---

## 2. Single-Flight Refresh & Status Handling (`apiFetch`)

- Serializes concurrent `401` token renewals through `adminRefreshInFlight` calling `POST /api/v1/auth/refresh` once, persisting rotated `token` and `refreshToken` in `sessionStorage` and retrying the original call once.
- Distinguishes `401` (session expired -> clean `logout()` + server revoke) from `403` (forbidden action error message) and `429` (rate limit notification).
- Disables login submit button during authentication requests to prevent duplicate submissions.

---

## 3. Outbox & Notification Provider Monitoring Section

- Added the `Outbox والإشعارات` section in `super-admin.html` backed by:
  - `GET /api/v1/admin/outbox` (filterable by `OutboxStatus`, displays `Pending`, `Processing`, `Processed`, `Failed` lag counters, `RetryCount`, `CorrelationId`, truncated `LastError`, and per-row `Retry` action).
  - `POST /api/v1/admin/outbox/{id}/retry` (requeues failed Outbox messages and audits the administrative intervention).
  - `GET /api/v1/admin/notifications/providers` (displays enabled flags, non-secret credential readiness, and required configuration keys for FCM, SMS, WhatsApp Business API, and Email).
- All pre-existing Super Admin capabilities (Overview, Clinics CRUD & credential reset, Doctors & weekly schedules/time-offs, Patients & blocklist, All Appointments status intervention, Webhook delivery logs & retry) remain fully preserved.
