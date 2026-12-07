# Mawaidi — Appointment Lifecycle & Audit History

## 1. Centralized Lifecycle Management

All appointment state changes flow through `IBookingLifecycleService` (`MawaidiClinics.Api/Services/BookingLifecycleService.cs`) and `IBookingTransactionService` (`MawaidiClinics.Api/Services/BookingTransactionService.cs`) across:
- `PatientBookingController` (`PatientPortal`)
- `ClinicPortalController` (`ClinicPortal`)
- `ClinicIntegrationController` (`ExternalClinic`)
- `SuperAdminController` (`SuperAdmin`)

---

## 2. Appointment Status Definitions

| Enum Value | Name | Releases Slot? | Terminal? |
|---|---|---|---|
| `0` | `Pending` | No | No |
| `1` | `Confirmed` | No | No |
| `2` | `SyncedWithClinic` | No | No |
| `3` | `Completed` | No | Yes |
| `4` | `CancelledByPatient` | **Yes** | Yes |
| `5` | `CancelledByClinic` | **Yes** | Yes |
| `6` | `NoShow` | No | Yes |
| `7` | `RejectedByClinic` | **Yes** | Yes |
| `8` | `RescheduleProposed` | No | No |

---

## 3. Allowed Transitions by Actor (`StatusActorRole`)

- **`Patient`**:
  - `Pending | Confirmed | SyncedWithClinic | RescheduleProposed` -> `CancelledByPatient`
  - Reschedule via `CanReschedule` -> `Confirmed` (if `RescheduleProposed` or clinic `AutoApproveBookings`) or `Pending`
- **`ClinicAdmin`**:
  - `Pending | RescheduleProposed` -> `Confirmed` (`Approve`)
  - `Pending` -> `RejectedByClinic` (`Reject`)
  - `Pending | Confirmed | SyncedWithClinic | RescheduleProposed` -> `RescheduleProposed` (`ProposeReschedule`, validating proposed slot)
  - Reschedule via `CanReschedule` -> `Confirmed` (`Reschedule`, updating time atomically and clearing proposal fields)
  - `Pending | Confirmed | SyncedWithClinic | RescheduleProposed` -> `CancelledByClinic` (`Cancel`)
  - `Confirmed | SyncedWithClinic` -> `Completed` (`Complete`)
  - `Confirmed | SyncedWithClinic` -> `NoShow` (`MarkNoShow`)
  - `Confirmed | SyncedWithClinic` Check-in (`CheckInAsync`) -> logs operational `PatientCheckedIn` event once (`409 Conflict` if already checked in)
- **`ExternalClinic`**:
  - `Pending | RescheduleProposed` -> `Confirmed`
  - `Pending | Confirmed` -> `SyncedWithClinic`
  - `Pending` -> `RejectedByClinic`
  - Active non-terminal -> `CancelledByClinic`
  - `Confirmed | SyncedWithClinic` -> `Completed | NoShow`
- **`SuperAdmin`**:
  - Administrative overrides excluding invalid completion overwrites; reactivating a previously slot-releasing status requires doctor-day locking and overlap validation.

### Guardrails
- Self-transitions (`current == target`) are rejected with `409 Conflict` (`INVALID_STATUS_TRANSITION`) to prevent duplicate illogical audit rows, while clinic proposal updates (`RescheduleProposed` with changed proposed date/time) and reschedules are handled explicitly.
- Every state change writes an `AppointmentStatusHistory` record capturing `AppointmentId`, `PreviousStatus`, `NewStatus`, `ChangedBy`, `ChangedAt` (UTC), `Reason`, `Notes`, and `Source`.
