# Mawaidi — Central Security Audit Logging

## 1. Design & Schema (`AuditLogs`)

Implemented via `IAuditLogService` / `AuditLogService` (`MawaidiClinics.Api/Services/AuditLogService.cs`) backed by SQL Server table `AuditLogs`:

- **Fields:** `Id` (`bigint`), `ActorId`, `ActorType`, `ClinicId` (nullable), `Action`, `EntityType`, `EntityId`, `TimestampUtc` (`datetime2`), `Result` (`Success`, `Failed`, `Denied`, `LockedOut`, `RateLimited`), `CorrelationId`, `IpAddress`, `DetailsJson`.
- **Indexes:** `IX_AuditLogs_TimestampUtc`, `IX_AuditLogs_Actor_Timestamp`, `IX_AuditLogs_ClinicId_Timestamp`, `IX_AuditLogs_Action_Result_Timestamp`.
- **Immutability:** Read-only SuperAdmin inspection endpoint (`GET /api/v1/admin/audit-logs` with filters `action`, `actorType`, `clinicId`, `result`, `fromUtc`, `toUtc` and pagination `page`/`pageSize`); no update or delete endpoints exist.

---

## 2. Secret Redaction & Failure Safety

- `AuditLogService.SerializeRedactedDetails` inspects JSON properties recursively and automatically replaces any key containing `password`, `token`, `secret`, `apikey`, `api_key`, `authorization`, `cookie`, `hash`, or `mfa` with `"***REDACTED***"`.
- Audit persistence isolates secondary logging errors so an audit write exception does not break request error responses or leak sensitive exception traces.

---

## 3. Audited Event Categories

- **Authentication & Sessions:** `ClinicLoginSuccess`, `ClinicLoginFailed`, `ClinicLoginLockedOut`, `PatientRegistered`, `PatientLoginSuccess`, `PatientLoginFailed`, `PatientLoginLockedOut`, `SuperAdminLoginSuccess`, `SuperAdminLoginFailed`, `SuperAdminLoginLockedOut`, `AccountLockedOut`, `SuperAdminBootstrapped`, `TokenRefreshed`, `TokenRefreshRejected`, `RefreshTokenReuseDetected`, `SessionRevoked`, `AllSessionsRevoked`, `PasswordChanged`.
- **Authorization & Protection:** `PrivilegeEscalationBlocked`, `CrossTenantIdorBlocked`, `CrossPatientIdorBlocked`, `UnauthorizedSessionRevoke`, `RateLimitExceeded`.
- **Clinic, Staff & Booking Operations:** `ClinicCreated`, `ClinicUpdated`, `ClinicActiveToggled`, `ClinicCredentialsReset`, `StaffCreated`, `StaffStatusChanged`, `DoctorCreated`, `AdminDoctorCreated`, `AdminScheduleUpdated`, `AdminTimeOffAdded`, `AdminTimeOffDeleted`, `ClinicSettingsUpdated`, `ClinicBlockedPatient`, `ClinicUnblockedPatient`, `AdminBlockedPatient`, `AdminUnblockedPatient`, `AppointmentBooked`, `ManualAppointmentCreated`, `SuperAdminCreated`, `SuperAdminStatusChanged`, `AdminRevokedUserSessions`.
