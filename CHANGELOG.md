# Changelog — Mawaidi (مواعيدي الأردن)

## [Phase 4 — Transactional Outbox, Reminders, Notification Channels & Full Client Integration] - 2026-12-07

### Added
- **Transactional Outbox (`OutboxMessages` & Migration `20261207025745_Phase4OutboxAndNotificationProviders`):**
  - Added `OutboxMessages` table (`Id`, `EventType`, `Payload`, `CreatedAt`, `ProcessedAt`, `Status`, `RetryCount`, `NextRetryAt`, `LastError`, `CorrelationId`, `IdempotencyKey`) and nullable `Appointments.IdempotencyKey` with unique filtered index `UX_Appointments_Clinic_Phone_IdempotencyKey`.
  - Wired atomic Outbox insertion inside `BookingTransactionService` across patient bookings, manual clinic bookings, reschedules, approvals, rejections, cancellations, completions, and no-shows.
- **Background Workers (`OutboxProcessorWorker` & `AppointmentReminderWorker`):**
  - Atomic batch claiming via SQL Server `sp_getapplock` + `WITH (ROWLOCK, READPAST)` `UPDATE ... OUTPUT INSERTED.Id`, stale `Processing` lease recovery after restarts, exponential backoff (`30s * 2^(attempt-1)`), `Failed` dead-letter state after `MaxRetries`, lag metrics, and Jordan (`Asia/Amman`) configurable appointment reminders (`Reminders:LeadMinutes`).
- **Extensible Notification Providers (`NotificationProviders.cs`):**
  - Added DI interfaces and configuration-driven implementations for `IFcmNotificationProvider`, `ISmsNotificationProvider`, `IWhatsappNotificationProvider`, `IEmailNotificationProvider`, and `INotificationChannelRouter` with safe skip behavior when credentials are unconfigured.
- **Admin & Clinic Monitoring Endpoints:**
  - Added `GET /api/v1/admin/outbox`, `POST /api/v1/admin/outbox/{id}/retry`, `GET /api/v1/admin/notifications/providers`, and clinic-scoped `GET /api/v1/portal/notifications/events`.
- **Automated Phase 4 Verification:**
  - Added `OutboxRemindersAndRegressionTests.cs` (5 Outbox, Reminder, Idempotency & All-Role E2E Regression test suites against `MawaidiDB_Test`) and `mawaidi_mobile_app/test/phase4_auth_booking_test.dart` (7 Flutter Auth/Single-Flight Refresh/Conflict/Timeout/Idempotency tests).
- **Phase 4 Documentation:** `OUTBOX_AND_NOTIFICATIONS.md`, `FLUTTER_AUTHENTICATION.md`, `CLINIC_PORTAL_INTEGRATION.md`, `SUPER_ADMIN_INTEGRATION.md`, `API_CONTRACT.md`, `REGRESSION_TESTS.md`, `PRODUCTION_READINESS.md`, `FINAL_IMPLEMENTATION_REPORT.md`.

### Changed
- **Flutter (`mawaidi_mobile_app`):** Integrated `flutter_secure_storage` (`SecureTokenStore`) for encrypted/platform-appropriate token storage, single-flight refresh locking (`_refreshInFlight`) in `ApiClient`, platform-aware `ApiConfig` (`localhost` for Web/Desktop, `10.0.2.2` for Android Emulator + `API_BASE_URL` override), localized `400/401/403/404/409/422/429/500/Timeout/Network` error mapping, `X-Idempotency-Key` double-booking guard in `BookingFlowScreen`, and fixed a 2px date-chip RenderFlex overflow in `booking_flow_screen.dart`.
- **Clinic Portal (`wwwroot/js/clinic-portal-app.js`):** Centralized all 20+ authenticated endpoints onto `portalFetch` with single-flight Refresh Token rotation, `403`/`429` handling, `inFlightPortalActions` duplicate-submit prevention, and Outbox/Webhook event visibility in the notifications popover.
- **Super Admin (`wwwroot/super-admin.html`):** Upgraded `apiFetch` with single-flight `adminRefreshInFlight`, `403`/`429` error handling, login submit lock, and the new `Outbox والإشعارات` monitoring & retry tab.

---

## [Phase 3 — Application Security, Auth, Refresh Tokens, RBAC & Multi-Tenant Isolation] - 2026-12-07

### Added
- **Security Entities & Migration (`20261207020309_Phase3SecurityAuthRbacAndAudit`):**
  - Added `SuperAdminAccounts`, `AuthSessions`, `AuthRefreshTokens`, and `AuditLogs` tables; added `BlockedPatients.ClinicId` (`int?` with filtered unique index `UX_BlockedPatients_ClinicId_PatientPhone`); added lockout and password-change tracking columns to `ClinicUsers` and `PatientAccounts`.
- **Security Services & Policies:**
  - `PasswordSecurityService` (`BCrypt` cost `12` with transparent rehash upgrade, complexity validation, 5-attempt / 15-minute lockout).
  - `TokenAndSessionService` (short-lived JWTs with `30s` skew, live `OnTokenValidated` session/account revocation check, SHA-256 Refresh Token storage, SQL Server `sp_getapplock` serialized rotation, and session-compromising Reuse Detection).
  - `AuditLogService` (`AuditLogs` recording with `CorrelationId`, IP, and automatic secret/PII redaction).
  - `MawaidiPolicies` + `HttpTenantContext` (Role, Policy, Resource ownership, and EF Core Defense-in-Depth Global Query Filters).
- **Auth Session Endpoints (`AuthSessionController` & `PatientAuthAndPortalController`):**
  - Added `/api/v1/auth/refresh`, `/api/v1/auth/logout`, `/api/v1/auth/logout-all`, `/api/v1/auth/sessions`, `/api/v1/auth/sessions/{sessionId}`, `/api/v1/auth/change-password`, and `/api/v1/patient/auth/refresh`.
- **Automated HTTP + SQL Server Security Test Suite (`SecurityAuthRbacAndMultiTenantTests.cs`):**
  - Verified auth lockout, JWT expiration/tampering, refresh rotation & reuse detection, logout/logout-all, disabled user revocation, RBAC, multi-tenant IDOR, legacy `X-Admin-Key` removal, audit logging, and `429` rate limiting.
- **Phase 3 Documentation:** `SECURITY_AUDIT.md`, `SECURITY_ARCHITECTURE.md`, `AUTHENTICATION_AND_REFRESH_TOKENS.md`, `MULTI_TENANCY.md`, `RBAC_PERMISSIONS.md`, `AUDIT_LOGGING.md`.

### Changed
- Eliminated `X-Admin-Key` authentication in `AdminClinicsController` and removed hardcoded key literal from `wwwroot/super-admin.html`, unifying Super Admin authentication via `SuperAdminAccounts` + JWT Bearer + Refresh Tokens.
- Scoped `BlockedPatients` per clinic in `ClinicPortalController` and `BookingTransactionService`; enforced `PatientOnly` ownership checks in `PatientBookingController`.
- Replaced permissive `AllowAll` CORS with configurable `MawaidiCors`, added HTTP security headers middleware, global exception handling, magic-byte validation on doctor image uploads, and multi-policy `RateLimiting`.
- Updated `wwwroot/super-admin.html`, `wwwroot/js/clinic-portal-app.js`, and `mawaidi_mobile_app` (`SessionService`, `ApiClient`, `MawaidiRepository`, `AppState`) for refresh rotation and session logout.

---

## [Phase 2 — Booking Engine, SQL Server Concurrency, Jordan Timezone & Lifecycle] - 2026-12-07

### Added
- **Timezone Service (`MawaidiClinics.Api/Services/JordanTimeService.cs`):**
  - `IJordanTimeProvider` / `JordanTimeService` singleton resolving `Asia/Amman` / `Jordan Standard Time` consistently across slot checks, bookings, dashboards, and UTC conversions.
  - Added `UtcDateTimeJsonConverter` in `Program.cs` so UTC `datetime2` values serialize with ISO-8601 `Z`.
- **Transactional Concurrency & Double-Booking Coordinator (`MawaidiClinics.Api/Services/BookingTransactionService.cs`):**
  - `IBookingTransactionService` / `BookingTransactionService` wrapping `CreateExecutionStrategy()` retries with transaction-scoped SQL Server `sp_getapplock` locks in strict DAG hierarchy (`ClinicDate -> DoctorDate -> AppointmentId`), interval overlap validation, clinic hourly capacity checks, optimistic `RowVersion` conflict handling (`409 Conflict`), and strictly post-commit webhook dispatching.
- **Database Schema Migration (`20261207004458_Phase2BookingConcurrencyAndLifecycle`):**
  - Added `Appointments.RowVersion` (`rowversion` optimistic concurrency token) and `AppointmentStatusHistories.Source` (`nvarchar(60)`, default `"System"`), applied cleanly to `MawaidiDB` without data loss.
- **Automated Verification (`MawaidiClinics.Tests/BookingConcurrencyAndLifecycleTests.cs`):**
  - Added 6 automated unit, integration, and multi-threaded real SQL Server concurrency tests (`10` parallel bookings on the same slot, overlapping patient/manual interval race, simultaneous cancel vs. complete race, slot engine boundaries/breaks/leaves/overlaps, lifecycle rules, `Asia/Amman` clock logic).
- **Phase 2 Documentation:**
  - Created `BOOKING_CONCURRENCY.md`, `APPOINTMENT_LIFECYCLE.md`, `JORDAN_TIMEZONE_HANDLING.md`, and `TESTING_GUIDE.md`.

### Changed
- **`SlotEngineService`:** Enforced `Clinic.IsActive` alongside `Doctor.IsActive`, added optional `treatmentId` / `durationMinutesOverride` slot support, direct DB interval overlap (`StartTime < endTime && EndTime > startTime`), past-slot enforcement via `IJordanTimeProvider`, and structured `ValidateSlotForBookingAsync`.
- **`BookingLifecycleService`:** Enforced strict actor-role transition matrix, prevented duplicate/irrational same-status or duplicate check-in transitions, added `Source` audit tracking and `RecordInitialBooking` / `CanReschedule` / `CanCheckIn`.
- **Controllers & Portal JS:** Unified booking, reschedule, check-in, approve, reject, cancel, complete, no-show, external integration, and super-admin status actions through `IBookingTransactionService`; removed hardcoded `+3` fallbacks; anchored portal JS timestamps and default dates to `Asia/Amman`.

---

## [Phase 1 — Technical Audit & SQL Server Architecture] - 2026-12-07

### Added
- **Solution & Projects:**
  - `Mawaidi.sln` binding `MawaidiClinics.Api`, `MawaidiClinics.Migrator`, and `MawaidiClinics.Tests`.
  - `MawaidiClinics.Migrator/` standalone SQLite -> Microsoft SQL Server (`MawaidiDB`) migration tool supporting `--dry-run` and idempotent `--execute` (`SET IDENTITY_INSERT`, FK order, orphan & collision checks, Markdown report generation).
  - `MawaidiClinics.Tests/` xUnit verification suite (`ModelAndSchema`, `MigratorDryRun`, and `SqlServerIntegration`).
  - `MawaidiClinics.Api/Data/Configurations/` modular EF Core `IEntityTypeConfiguration<T>` classes (`CoreEntitiesConfiguration.cs`, `SchedulingEntitiesConfiguration.cs`, `PatientAndPortalEntitiesConfiguration.cs`).
  - `MawaidiClinics.Api/Data/DesignTimeDbContextFactory.cs` for offline `dotnet ef` design-time scaffolding.
  - `MawaidiClinics.Api/Migrations/20261206214338_InitialSqlServer.cs` (+ `InitialSqlServer.sql` idempotent T-SQL DDL script).
  - `docker-compose.yml` for SQL Server 2022 Developer container setup and `.env.example` environment template.
  - Documentation suite: `TECHNICAL_AUDIT.md`, `SQL_SERVER_SETUP.md`, `SQLITE_TO_SQLSERVER_MIGRATION.md`, `DATABASE_SCHEMA.md`, `DEVELOPMENT_SETUP.md`, `CHANGELOG.md`.
- **Safe Backup:** Consistent online SQLite backup created at `MawaidiClinics.Api/backups/mawaidi_clinics_pre_sqlserver_backup.db` (`233,472` bytes).

### Changed
- **Database Provider (`MawaidiClinics.Api`):**
  - Added `Microsoft.EntityFrameworkCore.SqlServer` (`8.0.11`) and configured `UseSqlServer(...)` with `EnableRetryOnFailure` and explicit `MigrationsAssembly`.
  - Removed startup `EnsureCreatedAsync()`, SQLite `PRAGMA table_info`, and raw SQLite DDL from `Program.cs` and `AppDbContext.SeedAsync`, replacing schema startup with `MigrateAsync()`.
  - Added `GET /api/v1/health/db` health-check endpoint.
  - Configured explicit `DeleteBehavior.Restrict` / `NoAction` on diamond FK edges (`Appointments`, `WebhookDeliveryLogs`, `ClinicReviews`) to prevent SQL Server Msg 1785 multiple-cascade-path errors, reinforced `decimal(10,2)` precision, and added composite performance indexes across `Appointments`, `Doctors`, `Clinics`, `DoctorSchedules`, `WebhookDeliveryLogs`, `PatientNotifications`, and `ClinicReviews`.
- **Environment & Secret Hygiene:**
  - Separated `appsettings.json`, `appsettings.Development.json`, `appsettings.Testing.json`, and `appsettings.Production.json` (gitignored local configs).
  - Removed hardcoded JWT/Admin/SuperAdmin secret fallback literals from `Program.cs`, `AdminClinicsController.cs`, `ClinicAuthController.cs`, and `PatientAuthAndPortalController.cs`, adopting `UserSecretsId` (`mawaidi-clinics-api-2026`) and Environment Variables.
- **Query Optimizations:**
  - Added `.AsNoTracking()`, `.AsSplitQuery()`, DB-side `GroupBy` KPI aggregation (`ClinicPortalController.GetDashboard`), SQL-side search filtering & pagination (`SuperAdminController.GetPatients`, `GetAllAppointments`, `PatientBookingController.GetClinics`).

### Verification & Open Blocker
- **Passed:** `dotnet restore Mawaidi.sln`, `dotnet build Mawaidi.sln` (`0` errors, `0` warnings), `dotnet ef migrations list`, Migrator `--dry-run` (`16` tables audited, `0` orphans, `0` collisions), `4/5` xUnit tests in `MawaidiClinics.Tests`, and `7/7` Flutter tests (`flutter test --no-pub`).
- **Blocked / Failed Due to Missing Host Runtime:** Neither SQL Server, SQL Server Express, LocalDB, nor Docker is installed on the host machine (`error: 52 - Unable to locate a Local Database Runtime installation`). Consequently, `dotnet ef database update` and `SqlServer_Migrate_Seed_Crud_Booking_And_Idempotent_SqliteTransfer_Work_EndToEnd` (`1/5` test) failed to connect to SQL Server. Phase 1 cannot close until a SQL Server instance is started and those live checks pass.
