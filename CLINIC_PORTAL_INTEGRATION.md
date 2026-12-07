# Clinic Portal Integration Guide — Mawaidi

## 1. Centralized Session & Single-Flight Refresh (`wwwroot/js/clinic-portal-app.js`)

- All authenticated requests across Dashboard, Appointments, Calendar, Doctors, Schedules, Leaves, Photo Upload, Manual Booking, Staff Management, Blocked Patients, Clinic Settings, and Outbox Events now execute through `portalFetch(url, opts, retryOn401)`.
- **Tokens:** Stored in `sessionStorage` (`mwd_clinic_token`, `mwd_clinic_refresh`), cleared on logout and revoked on the backend via `POST /api/v1/auth/logout`.
- **Single-Flight Refresh:** Concurrent `401` responses from periodic sync (`loadPortalData` + `notifications/events`) share one `refreshInFlightPromise` calling `POST /api/v1/auth/refresh`. Upon rotation, updated JWT and refresh tokens are saved atomically and each failed call is retried once.
- **Session Expiry:** Failed refresh terminates local state cleanly and returns to the login view with a clear bilingual session-expired banner (`loginMsg`).

---

## 2. Error Handling, Concurrency Guards & RBAC

- **HTTP Status Handling:**
  - `403 Forbidden`: Shows permission-denied toast (`accessDeniedToast`) without corrupting valid sessions.
  - `409 Conflict`: Displays clear Arabic/English conflict message on overlapping manual bookings, reschedules, or stale status transitions.
  - `429 Too Many Requests`: Displays rate-limit warning toast asking the user to wait briefly.
- **Double-Submit Protection:** `inFlightPortalActions` (`Set`) + button disabled states guard appointment lifecycle transitions (`approve`, `check-in`, `complete`, `no-show`, `reject`, `cancel`, `reschedule`), manual booking, doctor save/toggle, leaves delete, staff status, and phone blocking/unblocking.
- **Strict Role & Tenant Scoping:** Backend enforces `ClinicOwnerOnly`, `ClinicAppointmentsManage`, and `clinicId` JWT claims alongside EF Core Global Query Filters. UI role visibility (`ClinicOwner` vs. `Receptionist`) matches server policies without relying on client-supplied `clinicId`.

---

## 3. Live Outbox & Webhook Delivery Visibility

- Added clinic-scoped endpoint `GET /api/v1/portal/notifications/events` returning recent Outbox events and webhook delivery outcomes exclusively for appointments belonging to the caller's clinic.
- Integrated unobtrusively into `renderNotificationsPopover()` inside the existing notifications bell dropdown while preserving the Clinic Portal layout and visual design.
