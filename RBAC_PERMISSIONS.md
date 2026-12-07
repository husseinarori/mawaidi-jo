# Mawaidi — RBAC & Authorization Policies

## 1. Backend Policy Matrix (`MawaidiPolicies`)

| Policy Name | Required Claims | Allowed Roles | Scope |
|---|---|---|---|
| `ClinicPortalAccess` | `actorType = ClinicUser`, `clinicId` | `ClinicOwner`, `Receptionist`, `ClinicAdmin` | Single clinic dashboard, calendar, appointments, read-only doctor list |
| `ClinicAppointmentsManage` | `actorType = ClinicUser`, `clinicId` | `ClinicOwner`, `Receptionist`, `ClinicAdmin` | Daily appointments, manual booking, approve, reject, reschedule, check-in, complete, cancel, no-show |
| `ClinicOwnerOnly` | `actorType = ClinicUser`, `clinicId` | `ClinicOwner`, `ClinicAdmin` | Staff creation/activation, doctor CRUD/photo upload, schedules, time-offs, clinic settings, treatments CRUD |
| `PatientOnly` | `actorType = Patient`, `patientId`, `patientPhone` | `Patient` | Own profile, favorites, notifications, own appointment lookup/reschedule/cancel, reviews |
| `SuperAdminOnly` | `actorType = SuperAdmin` | `SuperAdmin` | Platform overview, clinics governance, admin doctor/schedule overrides, admin accounts, session revocation, audit logs |

---

## 2. Role Boundaries & Escalation Controls

- **`ClinicOwner`**: Full operational control within own `ClinicId`; cannot create `SuperAdmin` accounts or access other clinics or `/api/v1/admin/*`.
- **`Receptionist`**: Limited to daily clinic operations (viewing appointments, manual bookings, appointment lifecycle transitions, clinic blocked-list viewing/blocking). Rejected (`403 Forbidden`) from staff creation/toggling, doctor edits, schedule edits, settings updates, treatments CRUD, and SuperAdmin endpoints.
- **`SuperAdmin`**: Authenticated solely via DB-backed `SuperAdminAccounts` + BCrypt + JWT (`SuperAdminOnly`). Legacy `X-Admin-Key` header bypass in `AdminClinicsController` has been removed completely.
- **Role Assignment Guard**: `ClinicPortalController.CreateStaff` strictly permits only `"Receptionist"` or `"ClinicOwner"`, blocking arbitrary/elevated role injection (`400 Bad Request` + `PrivilegeEscalationBlocked` audit log).
