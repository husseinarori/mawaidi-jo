# Regression & End-to-End Test Matrix — Mawaidi

All regression tests execute against real Microsoft SQL Server (`MawaidiDB_Test` on `.\SQLEXPRESS`) via `WebApplicationFactory<Program>` and `AppDbContext`, alongside automated Flutter `flutter_test` unit and widget suites.

## 1. Automated E2E Regression Flows (`MawaidiClinics.Tests/OutboxRemindersAndRegressionTests.cs`)

| Flow | Steps Verified | Expected / Observed Result |
| :--- | :--- | :--- |
| **Patient E2E** | Patient login -> `GET /clinics` -> `GET /clinics/{id}` -> `GET /doctors/{id}` -> `GET /doctors/{id}/slots` -> `POST /appointments` with `X-Idempotency-Key` -> Repeat `POST /appointments` with same key -> `PATCH /reschedule` -> `PATCH /cancel` | Booking created (`201`), idempotent retry returned existing booking (`200`), reschedule & cancel saved (`200`), atomic `OutboxMessages` created (`AppointmentCreated`, `AppointmentRescheduled`, `AppointmentCancelled`). |
| **Receptionist E2E** | Clinic portal login (`Receptionist`) -> `GET /portal/dashboard` -> `POST /portal/appointments/{id}/approve` -> `GET /portal/staff` (`403`) -> `POST /portal/appointments/manual` -> Conflicting manual booking (`409`) | Operational appointment workflows work; ClinicOwner-only endpoints return `403`; conflicting manual bookings blocked with `409 Conflict`. |
| **ClinicOwner E2E** | Clinic portal login (`ClinicOwner`) -> `GET /portal/staff` -> `GET /portal/doctors` -> `GET /portal/notifications/events` | Owner access granted (`200`); clinic-scoped Outbox & webhook events returned. |
| **SuperAdmin E2E** | Legacy `X-Admin-Key` (`401`) -> `POST /auth/admin-login` -> `GET /admin/outbox` -> `GET /admin/notifications/providers` -> `GET /admin/clinics` -> `GET /admin/appointments` -> `GET /admin/audit-logs` | Legacy bypass rejected (`401`); Outbox metrics & 4 provider statuses returned (`200`); core admin tables intact. |

## 2. Backend Outbox & Reminder Matrix (`OutboxRemindersAndRegressionTests.cs`)

1. **`Outbox_SavedAtomicallyWithBooking_AndRolledBackOnConflict`:** Proves booking + `OutboxMessage` commit in the same SQL Server transaction and zero stray Outbox rows are written when a `409` conflict rolls back.
2. **`BookingSucceedsEvenWhenNotificationProviderFails_AndOutboxRetriesWithBackoffUntilFailed`:** Proves booking returns `201` even when external notification dispatch throws; tests exponential backoff delays (`30s -> 60s`), `Failed` state after `maxRetries`, and manual recovery via `RetryMessageAsync` -> `Processed`.
3. **`Outbox_RecoversStaleProcessing_AndPreventsConcurrentDualClaim`:** Simulates crashed worker holding stale `Processing` lease (`NextRetryAt <= UtcNow`), verifies recovery back to `Pending`, and executes 2 concurrent workers claiming batches under `sp_getapplock` + `READPAST` with 0 duplicate claims.
4. **`ReminderWorker_EnqueuesOnceInJordanTime_SkipsCancelledAndRescheduled`:** Verifies `Asia/Amman` window detection, exclusion of cancelled bookings, unique `IdempotencyKey` duplicate prevention across cycles, and worker-side skip when an appointment is rescheduled before delivery.

## 3. Flutter Regression & Phase 4 Suite (`mawaidi_mobile_app/test/`)

- `test/widget_test.dart`: 7 existing model/UI/navigation/localization/review/favorites/appointments/profile tests remain `100%` passing.
- `test/phase4_auth_booking_test.dart`: 7 new Phase 4 tests verifying `SecureTokenStore` & plaintext cleanup, Login/Logout persistence, single-flight Refresh Token rotation across 3 simultaneous `401` responses, expired refresh non-loop logout, `403`/timeout error mapping without unsafe retry, `409 Conflict` slot reload + `X-Idempotency-Key`, and `ApiConfig`.
