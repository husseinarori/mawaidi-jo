# Mawaidi — Multi-Tenant Architecture & Isolation

## 1. Tenant Identity Source of Truth

All clinic portal operations resolve `ClinicId` exclusively from the validated JWT `"clinicId"` claim (`ClaimsPrincipal.GetClinicId()`) bound to `actorType == "ClinicUser"`. Any `ClinicId` passed in URL parameters, request bodies, or client storage is ignored or rejected on clinic portal routes.

---

## 2. Layered Tenant Isolation Boundaries

1. **EF Core Defense-in-Depth Global Query Filters (`AppDbContext`)**:
   - `HttpTenantContext` extracts `ScopedClinicId` strictly when an authenticated request carries `actorType = ClinicUser` and a valid `clinicId` claim.
   - Automatic query filters scope `Doctor`, `Appointment`, `ClinicUser`, `ClinicTreatment`, `ClinicReview`, `WebhookDeliveryLog`, `BlockedPatient`, `DoctorSchedule`, `DoctorTimeOff`, and `AppointmentStatusHistory` to `ClinicId == CurrentClinicTenantId`.
   - Public booking routes, SuperAdmin operations, and background workers operate with `ScopedClinicId == null`.
2. **Explicit Resource Ownership & Conflict Verification**:
   - `FindOwnedDoctorAsync`, `ToggleStaffStatus`, `UpdatePortalTreatment`, `DeletePortalTreatment`, `RescheduleByClinicAsync`, `CreateManualClinicBookingAsync`, and `TransitionStatusAsync(..., scopedClinicId: clinicId)` verify `entity.ClinicId == clinicId` and log `CrossTenantIdorBlocked` audit events on violations.
3. **Clinic-Scoped `BlockedPatients`**:
   - Added `BlockedPatients.ClinicId` (`int?`) with filtered unique index `UX_BlockedPatients_ClinicId_PatientPhone`.
   - Clinic A blocking a patient phone (`POST /api/v1/portal/blocked-patients`) only restricts bookings for Clinic A and is invisible/non-deletable from Clinic B; platform-wide admin blocks use `ClinicId = null`.
4. **Patient-to-Patient Isolation**:
   - `GET /api/v1/appointments/by-phone`, `GET /api/v1/appointments/{reference}`, `/details`, `PATCH /reschedule`, and `PATCH /cancel` require `PatientOnly` policy and strictly verify `appt.PatientPhone == callerPhone` (`403 Forbidden` + `CrossPatientIdorBlocked` audit entry otherwise).
