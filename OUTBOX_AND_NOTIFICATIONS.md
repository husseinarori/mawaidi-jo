# Transactional Outbox, Reminders & Extensible Notification Providers — Mawaidi

## 1. Transactional Outbox Design (`OutboxMessages`)

All critical booking and appointment lifecycle transitions persist an `OutboxMessage` inside the **exact same SQL Server database transaction** (`AppDbContext` + `BookingTransactionService`) as the `Appointment` and `AppointmentStatusHistory` mutations. If a booking transaction rolls back (e.g., `409 Conflict` slot overlap, hourly capacity limit, validation error), zero stray Outbox messages remain.

### Schema (`MawaidiClinics.Api/Models/OutboxEntities.cs`)

| Column | Type | Purpose |
| :--- | :--- | :--- |
| `Id` | `bigint` (Identity PK) | Monotonic sequence for ordered FIFO claiming |
| `EventType` | `nvarchar(80)` | Core event (`AppointmentCreated`, `AppointmentConfirmed`, `AppointmentRejected`, `AppointmentRescheduled`, `AppointmentCancelled`, `AppointmentCompleted`, `AppointmentNoShow`, `AppointmentReminder`) |
| `Payload` | `nvarchar(max)` | Minimal non-sensitive JSON (`appointmentId`, `bookingReference`, `clinicId`, `doctorId`, `appointmentDate`, `startTime`, `endTime`, `status`, `webhookEventType`, `reminderLeadMinutes`) |
| `CreatedAt` | `datetime2` | UTC creation timestamp |
| `ProcessedAt` | `datetime2` (nullable) | UTC completion timestamp |
| `Status` | `int` (`OutboxStatus`) | `Pending (0)`, `Processing (1)`, `Processed (2)`, `Failed (3)` |
| `RetryCount` | `int` | Accumulated delivery failure count |
| `NextRetryAt` | `datetime2` (nullable) | Next eligible retry UTC time when `Pending`; active claim lease expiration UTC when `Processing` |
| `LastError` | `nvarchar(1000)` (nullable) | Truncated sanitized error or skip note |
| `CorrelationId` | `nvarchar(80)` | Booking reference or request `X-Idempotency-Key` |
| `IdempotencyKey` | `nvarchar(180)` (Unique) | Unique key preventing duplicate enqueueing (`UX_OutboxMessages_IdempotencyKey`) |

---

## 2. Atomic Worker & Concurrency (`OutboxProcessorWorker`)

- **Atomic SQL Server Claiming (`OutboxService.ClaimPendingBatchAsync`):**
  Uses transaction-scoped `sp_getapplock` (`mawaidi:outbox:claim`) combined with `UPDATE ... OUTPUT INSERTED.Id ... FROM OutboxMessages WITH (ROWLOCK, READPAST)` to transition eligible `Pending` messages atomically to `Processing` with a configurable lease deadline (`Outbox:ProcessingLeaseSeconds`, default `60s`). Two concurrent workers never claim the same row.
- **Crash Recovery (`RecoverStaleProcessingAsync`):**
  On startup and periodically every 6 cycles, expired `Processing` leases (`NextRetryAt <= UtcNow`) are reset back to `Pending` for safe recovery.
- **Retry & Exponential Backoff:**
  Failure in an external webhook or configured external notification channel increments `RetryCount` and schedules `NextRetryAt = UtcNow + clamp(BaseRetryDelaySeconds * 2^(retryCount-1), MaxRetryDelaySeconds)` (default base `30s`, max `1800s`, max retries `5`) before transitioning permanently to `Failed`.
- **Booking Isolation:** External notification and webhook failures **never** roll back or fail committed patient or clinic bookings.
- **Admin Visibility & Manual Retry:**
  - `GET /api/v1/admin/outbox` returns paginated messages and lag metrics (`pendingCount`, `processingCount`, `failedCount`, `staleProcessingCount`, `oldestPendingAgeSeconds`).
  - `POST /api/v1/admin/outbox/{id}/retry` requeues a `Failed` message back to `Pending` and writes an `AuditLog`.
- **Delivery Guarantee Boundary:** Outbox guarantees **at-least-once** local processing with stable `IdempotencyKey` headers (`X-Mawaidi-Idempotency-Key`, `X-Idempotency-Key`, `Idempotency-Key`). Exactly-once external delivery depends on downstream provider deduplication support.

---

## 3. Configurable Notification Channel Providers

`Services/NotificationProviders.cs` decouples event creation from delivery via interfaces and DI:

- `IFcmNotificationProvider` -> `FcmNotificationProvider` (`Notifications:Fcm:*`)
- `ISmsNotificationProvider` -> `SmsNotificationProvider` (`Notifications:Sms:*`)
- `IWhatsappNotificationProvider` -> `WhatsappNotificationProvider` (`Notifications:Whatsapp:*`)
- `IEmailNotificationProvider` -> `EmailNotificationProvider` (`Notifications:Email:*`)
- `INotificationChannelRouter` -> `NotificationChannelRouter`

When credentials are absent or `Enabled` is `false` (default), providers return `SkippedUnconfigured = true` without sending external traffic or failing Outbox delivery. Inspect non-secret runtime readiness via `GET /api/v1/admin/notifications/providers`.

---

## 4. Jordan-Time Appointment Reminders (`AppointmentReminderWorker`)

- Resolves current wall-clock time via `IJordanTimeProvider` (`Asia/Amman`).
- Evaluates configurable lead windows (`Reminders:LeadMinutes`, default `[1440, 120]`) within `Reminders:WindowToleranceMinutes` (default `15`).
- Only targets `Confirmed` and `SyncedWithClinic` appointments.
- Uses deterministic `IdempotencyKey` (`reminder:{appt.Id}:{yyyyMMdd}:{hhmm}:{leadMinutes}`) so duplicate reminders are never queued, while rescheduled appointments naturally ignore stale slots and trigger once for the updated slot.
- Before dispatching, `OutboxService` re-verifies that the appointment was not cancelled, rejected, or rescheduled after queueing.
