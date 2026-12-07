# API Contract Reference — Mawaidi (Phase 4 Verified)

Base path: `/api/v1`

## 1. Authentication & Session Endpoints

| Endpoint | Auth | Request | Response | Status Codes |
| :--- | :--- | :--- | :--- | :--- |
| `POST /patient/auth/register` | Public | `{ fullName, phone, email?, password, preferredLanguage }` | `{ token, refreshToken, sessionId, expiresAtUtc, refreshExpiresAtUtc, profile }` | `200`, `400`, `409`, `429` |
| `POST /patient/auth/login` | Public | `{ phone, password }` | `{ token, refreshToken, sessionId, expiresAtUtc, refreshExpiresAtUtc, profile }` | `200`, `401`, `423`, `429` |
| `POST /patient/auth/refresh` | Public | `{ refreshToken }` | `{ token, refreshToken, sessionId, expiresAtUtc, refreshExpiresAtUtc }` | `200`, `401`, `429` |
| `POST /portal/login` | Public | `{ usernameOrEmail?, clinicCode?, password }` | `{ token, refreshToken, sessionId, clinicId, clinicCode, nameAr, autoApproveBookings, clinicUserId, fullName, role }` | `200`, `401`, `423`, `429` |
| `POST /auth/admin-login` | Public | `{ username, password }` | `{ token, refreshToken, sessionId, expiresAtUtc, refreshExpiresAtUtc, username, fullName, mustChangePassword }` | `200`, `401`, `423`, `429` |
| `POST /auth/refresh` | Public | `{ refreshToken }` | `{ token, refreshToken, sessionId, expiresAtUtc, refreshExpiresAtUtc }` | `200`, `401`, `429` |
| `POST /auth/logout` | Bearer | `{ refreshToken? }` | `{ message }` | `200`, `401` |
| `POST /auth/logout-all` | Bearer | — | `{ message, revokedCount }` | `200`, `401` |

---

## 2. Patient Discovery & Booking Endpoints

| Endpoint | Auth | Notes / DTOs | Status Codes |
| :--- | :--- | :--- | :--- |
| `GET /health/db` | Public | Returns `{ status: "healthy", provider, database }` | `200`, `503` |
| `GET /locations`, `GET /specialties`, `GET /clinics` | Public | Supports `governorate`, `cityAreaId`, `specialtyId`, `search`, `openNow`, `sort`, `page`, `pageSize` | `200` |
| `GET /clinics/{id}`, `GET /clinics/{id}/doctors`, `GET /doctors/{id}` | Public | Clinic details, doctors, schedules, leaves | `200`, `404` |
| `GET /doctors/{doctorId}/slots?date=yyyy-MM-dd` | Public | Computed Jordan `Asia/Amman` slot availability | `200`, `404` |
| `POST /appointments` | Public | Body: `{ clinicId, doctorId, patientName, patientPhone, visitType, patientNotes?, appointmentDate, startTime }`. Optional header `X-Idempotency-Key` prevents duplicate creation on retry (`200` returns existing booking). | `201`, `200`, `400`, `404`, `409`, `429` |
| `GET /appointments/by-phone`, `GET /appointments/{ref}`, `GET /appointments/{ref}/details` | `PatientOnly` | Strict `patientPhone` ownership check (`403` on cross-patient access) | `200`, `401`, `403`, `404` |
| `PATCH /appointments/{ref}/reschedule` | `PatientOnly` | `{ newDate, newStartTime }` -> updates + saves `OutboxMessage` atomically | `200`, `400`, `401`, `403`, `404`, `409` |
| `PATCH /appointments/{ref}/cancel` | `PatientOnly` | Cancels + saves `AppointmentCancelled` Outbox event atomically | `200`, `400`, `401`, `403`, `404`, `409` |

---

## 3. Clinic Portal Endpoints (`/api/v1/portal/*`, Policy: `ClinicPortalAccess`)

- Read & appointment workflows (`ClinicOwner` + `Receptionist`): `dashboard`, `appointments`, `appointments/{id}`, `appointments/manual` (`409` on overlap/capacity), `appointments/{id}/approve|reject|propose-reschedule|reschedule|check-in|complete|cancel|no-show`, `doctors` (GET), `blocked-patients`, `notifications/events` (clinic-scoped Outbox & webhook statuses).
- Owner-only configuration (`ClinicOwnerOnly`): `POST/PUT/PATCH doctors`, `POST doctors/upload-photo`, `PUT doctors/{id}/schedules`, `POST/DELETE doctors/{id}/leaves`, `GET/POST/PATCH staff`, `PUT settings`, `POST/PUT/DELETE treatments`.

---

## 4. Super Admin Endpoints (`/api/v1/admin/*`, Policy: `SuperAdminOnly`)

- Existing endpoints preserved: `overview`, `clinics` CRUD & `reset-credentials` & `toggle-active`, `doctors` CRUD & `schedule` & `time-off`, `patients`, `blocked-patients`, `appointments` & `appointments/{id}/status`, `webhook-logs` & `retry`, `admins`, `sessions/{id}/revoke`, `audit-logs`.
- **Phase 4 Additions:**
  - `GET /api/v1/admin/outbox?status=&eventType=&page=1&pageSize=50`
  - `POST /api/v1/admin/outbox/{id}/retry`
  - `GET /api/v1/admin/notifications/providers`

## 5. Error Response Structure

Standard error payloads return `{ "error": "<CODE>", "message": "<Arabic message>" }` (or `{ "message": "<Arabic message>" }` for validation/auth responses) with HTTP codes `400`, `401`, `403`, `404`, `409`, `423`, `429`, `500`.
