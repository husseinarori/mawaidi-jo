# Mawaidi — Booking Concurrency & Double-Booking Prevention

## 1. Architectural Strategy

Mawaidi guarantees double-booking prevention at the **backend transactional layer** and **Microsoft SQL Server database layer**. UI availability checks are purely advisory; every booking and reschedule passes through `IBookingTransactionService` (`MawaidiClinics.Api/Services/BookingTransactionService.cs`).

### Concurrency Safeguards Implemented

1. **EF Core Retry Execution Strategy Wrapper**:
   - All transactional booking, rescheduling, and lifecycle transitions wrap `BeginTransactionAsync` inside `_db.Database.CreateExecutionStrategy().ExecuteAsync(...)` with `_db.ChangeTracker.Clear()` at retry entry, ensuring full compatibility with `SqlServerRetryingExecutionStrategy` (`EnableRetryOnFailure`).
2. **Transaction-Scoped SQL Server Application Locks (`sp_getapplock`)**:
   - Inside an explicit `IsolationLevel.ReadCommitted` transaction, exclusive locks (`@LockMode = 'Exclusive'`, `@LockOwner = 'Transaction'`, `@LockTimeout = 10000`) are acquired in a strict cycle-free DAG order:
     1. `mawaidi:clinic:{clinicId}:date:{yyyy-MM-dd}` (protects `Clinic.MaxPatientsPerHour` across all doctors in the clinic)
     2. `mawaidi:doctor:{doctorId}:date:{yyyy-MM-dd}` (serializes all slot bookings/reschedules for a specific doctor on a specific calendar date without blocking other doctors or other dates)
     3. `mawaidi:appt:{appointmentId}` (protects concurrent mutations/cancellations/completions on the same appointment row)
3. **Time-Interval Overlap Validation**:
   - Both `SlotEngineService.ValidateSlotForBookingAsync` and duplicate-patient checks evaluate exact interval overlap rather than equality:
     - `existing.StartTime < requestedEnd && existing.EndTime > requestedStart`
     - Excludes only slot-releasing terminal states (`CancelledByPatient`, `CancelledByClinic`, `RejectedByClinic`).
4. **Optimistic Concurrency Token (`Appointment.RowVersion`)**:
   - `Appointment` carries `[Timestamp] public byte[] RowVersion` mapped as SQL Server `rowversion` (`20261207004458_Phase2BookingConcurrencyAndLifecycle`).
   - Any conflicting concurrent update raises `DbUpdateConcurrencyException`, which rolls back cleanly and returns `409 Conflict`.
5. **Post-Commit External Side Effects**:
   - In-DB `PatientNotification` rows are committed atomically inside the database transaction.
   - Outbound clinic webhooks (`IWebhookQueue.EnqueueAsync`) execute **strictly after `tx.CommitAsync()` succeeds** — failed/conflicting bookings never dispatch webhooks.

---

## 2. Decision on Temporary Slot Holds (Reservations)

**Architectural Decision:** Temporary pre-checkout reservations (`Hold` / `ExpirationTime`) were **explicitly not added** in Phase 2, in favor of immediate atomic single-step booking (`sp_getapplock` + `RowVersion` + overlap validation).

**Rationale:**
- Neither the Flutter patient app (`BookingFlowScreen`) nor the web Clinic Portal uses a multi-minute payment/checkout cart that requires locking slots prior to submission.
- Immediate atomic booking avoids abandoned hold states artificially blocking doctor calendars or requiring background expiration sweepers, while guaranteeing strict serialization under concurrent booking spikes and returning `409 Conflict` so the UI immediately refreshes open slots.

---

## 3. Standardized Conflict & Validation Responses

| Condition | HTTP Status | Error Code (`error`) |
|---|---|---|
| Concurrent overlap / slot already booked | `409 Conflict` | `SLOT_ALREADY_BOOKED` |
| Duplicate active booking by same patient in overlapping slot | `409 Conflict` | `DUPLICATE_PATIENT_BOOKING` |
| Clinic hourly limit reached | `409 Conflict` | `CLINIC_HOURLY_CAPACITY_EXCEEDED` |
| Doctor on leave (`DoctorTimeOff`) | `409 Conflict` | `DOCTOR_ON_LEAVE` |
| Outside schedule / break | `409 Conflict` | `OUTSIDE_WORKING_HOURS` / `OUTSIDE_DOCTOR_SCHEDULE` / `SLOT_IN_BREAK` |
| Stale optimistic row / status conflict | `409 Conflict` | `CONCURRENCY_CONFLICT` / `INVALID_STATUS_TRANSITION` |
| Slot in the past (`Asia/Amman`) | `422 Unprocessable Entity` | `SLOT_IN_THE_PAST` |
| Blocked patient phone | `400 Bad Request` | `PATIENT_PHONE_BLOCKED` |
| Inactive/missing clinic, doctor, or treatment | `404 Not Found` | `DOCTOR_OR_CLINIC_UNAVAILABLE` / `TREATMENT_UNAVAILABLE` |
