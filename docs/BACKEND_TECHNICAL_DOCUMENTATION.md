# MawaidiClinics.Api — Backend Technical Documentation & Refactoring Guide

**Document Date:** 2026-12-13  
**Solution:** `Mawaidi.sln`  
**Primary Project:** `MawaidiClinics.Api` (`.NET 8.0` ASP.NET Core Web API)  
**Target Database:** Microsoft SQL Server (`Entity Framework Core 8.0.11`)

---

## Table of Contents

1. [Project Overview & Tech Stack](#1-project-overview--tech-stack)
2. [Folder & File Structure](#2-folder--file-structure)
3. [Startup & Middleware Pipeline (`Program.cs`)](#3-startup--middleware-pipeline-programcs)
4. [Complete API Endpoints Reference](#4-complete-api-endpoints-reference)
5. [Core Services & Business Logic](#5-core-services--business-logic)
6. [Database Schema & Migrations (`AppDbContext`)](#6-database-schema--migrations-appdbcontext)
7. [Code Smells & Refactoring Guide for the Next Developer](#7-code-smells--refactoring-guide-for-the-next-developer)

---

## 1. Project Overview & Tech Stack

**Mawaidi (مواعيدي الأردن)** is a multi-tenant medical clinic discovery and appointment booking platform for Jordan (`Asia/Amman`). The active backend is `MawaidiClinics.Api`, an ASP.NET Core 8.0 Web API built with Controllers, Entity Framework Core 8 against SQL Server, JWT Bearer authentication with DB-backed refresh-token rotation, tenant-isolated EF Core global query filters, transactional concurrency locking (`sp_getapplock`), and a SQL-backed Transactional Outbox with background reminder and notification workers.

### Technology Stack

| Component | Technology / Version | Notes |
|---|---|---|
| Runtime & SDK | `.NET 8.0` (`net8.0`), C# with `Nullable` and `ImplicitUsings` enabled | `UserSecretsId`: `mawaidi-clinics-api-2026`; `InternalsVisibleTo`: `MawaidiClinics.Tests` |
| Web Hosting | Kestrel (`Microsoft.NET.Sdk.Web`) | Local dev profiles: `http://localhost:5190`, `https://localhost:7081`; cloud target: `http://178.104.126.99:3951` |
| ORM & Database | `Microsoft.EntityFrameworkCore.SqlServer` `8.0.11`, `Microsoft.EntityFrameworkCore.Design` `8.0.11` | Production DB: `MawaidiDB`; Test DB: `MawaidiDB_Test` (`RetryOnFailure(5, 10s)`, `CommandTimeout(30)`) |
| Legacy Migrator Driver | `Microsoft.EntityFrameworkCore.Sqlite` `8.0.11` | Present in `.csproj` alongside standalone `MawaidiClinics.Migrator` CLI (`mawaidi_clinics.db` -> SQL Server) |
| Authentication | `Microsoft.AspNetCore.Authentication.JwtBearer` `8.0.10` | Symmetric HMAC-SHA256 (`HS256`) JWTs + DB-tracked `AuthSessions` & SHA-256 `AuthRefreshTokens` |
| Password Hashing | `BCrypt.Net-Next` `4.2.0` | Work factor `12` (`PasswordSecurityService`) |
| API Docs | `Swashbuckle.AspNetCore` `6.6.2` | Enabled only when `app.Environment.IsDevelopment()` |
| Testing | `xUnit` `2.9.2`, `Microsoft.AspNetCore.Mvc.Testing` `8.0.11` | `26` integration/concurrency/security/regression tests in `MawaidiClinics.Tests` |

### Connected Clients

1. **Patient Mobile App (`mawaidi_mobile_app`)**: Flutter mobile app (Android/iOS) consuming `/api/v1/locations`, `/api/v1/specialties`, `/api/v1/clinics`, `/api/v1/doctors`, `/api/v1/appointments`, `/api/v1/reviews`, `/api/v1/patient/*`, and `/api/v1/auth/{logout,logout-all,sessions,change-password}`.
2. **Clinic Portal Web UI (`wwwroot/clinic-portal.html` + `wwwroot/js/clinic-portal-app.js`)**: Static HTML/JS SPA served by `MawaidiClinics.Api` and wrapped in `mawaidi_clinic_app` (`jo.mawaidi.clinic_portal`). Consumes `/api/v1/portal/*` and `/api/v1/auth/{refresh,logout,logout-all,change-password}`.
3. **Super Admin Web UI (`wwwroot/super-admin.html`)**: Static HTML/JS console served by `MawaidiClinics.Api` and wrapped in `mawaidi_admin_app` (`jo.mawaidi.super_admin`). Consumes `/api/v1/admin/*`, `/api/v1/auth/{admin-login,refresh,logout,logout-all,change-password}`, and public catalog helpers (`/api/v1/locations`, `/api/v1/specialties`, `/api/v1/clinics/{id}/doctors`).
4. **External Clinic HIS / Integrations**: Third-party clinic systems authenticating with `X-API-Key` against `/api/v1/integration/*` and receiving HMAC-SHA256 signed outbound webhooks (`X-Mawaidi-Signature-256`).

---

## 2. Folder & File Structure

### Solution Map (`Mawaidi.sln`)

| Project | Path | Purpose |
|---|---|---|
| `MawaidiClinics.Api` | `MawaidiClinics.Api/MawaidiClinics.Api.csproj` | Active .NET 8 Web API and hosted static portals (`wwwroot`) |
| `MawaidiClinics.Migrator` | `MawaidiClinics.Migrator/MawaidiClinics.Migrator.csproj` | One-time SQLite (`mawaidi_clinics.db`) -> SQL Server data migration & dry-run validator |
| `MawaidiClinics.Tests` | `MawaidiClinics.Tests/MawaidiClinics.Tests.csproj` | 4 test suites (26 `[Fact]` tests) exercising live SQL Server & `WebApplicationFactory<Program>` |

### `MawaidiClinics.Api` File Map (Active .NET Code & Portals)

| Path | Lines | Responsibility |
|---|---|---|
| `Program.cs` | 544 | Composition root, DI registration, JWT/auth policies, rate limiting, CORS, auto-migrate/dev-seeding, security headers, `/api/v1/health/db`, middleware pipeline |
| `MawaidiClinics.Api.csproj` | 26 | .NET 8 SDK project, NuGet dependencies, `UserSecretsId`, `InternalsVisibleTo` |
| `appsettings.json` | 68 | Base configuration schema (empty secret placeholders, Outbox/Reminder/Notification defaults) |
| `appsettings.Development.json` | 16 | Dev `.\SQLEXPRESS` (`MawaidiDB`), `AutoMigrateOnStartup: true`, `SeedOnStartup: true`, EF SQL logging |
| `appsettings.Testing.json` | 15 | Testing `.\SQLEXPRESS` (`MawaidiDB_Test`), warning log level |
| `appsettings.Production.json` | 16 | Production baseline (`AutoMigrateOnStartup: false`, `SeedOnStartup: false`) |
| `Properties/launchSettings.json` | 41 | Local Kestrel URLs (`http://localhost:5190`, `https://localhost:7081`) & IIS Express |
| **Security** | | |
| `Security/MawaidiAuthorization.cs` | 99 | Policy/rate-limit constants, `ITenantContext`/`HttpTenantContext`, `ClaimsPrincipalExtensions` |
| **Controllers** | | |
| `Controllers/AdminClinicsController.cs` | 251 | SuperAdmin doctor creation, weekly schedule editing, time-off CRUD (inline DTOs) |
| `Controllers/AuthSessionController.cs` | 211 | Shared `/api/v1/auth` refresh, logout, logout-all, active sessions, session revoke, password change |
| `Controllers/ClinicAuthController.cs` | 320 | Clinic login helper (`AuthenticateClinicUserAsync`), `/auth/clinic-login`, `/auth/admin-login`, dev SuperAdmin bootstrapper |
| `Controllers/ClinicIntegrationController.cs` | 325 | External HIS `X-API-Key` endpoints: profile, webhook config, key/secret rotation, appointments, webhook retry |
| `Controllers/ClinicPortalController.cs` | 1,670 | **God controller** (34 endpoints): portal login, analytics dashboard, doctors/photos, schedules/leaves, staff, blocks, appointments/actions, settings, treatments, outbox/webhook feed |
| `Controllers/MockClinicReceiverController.cs` | 77 | `#if DEBUG` mock HIS webhook receiver hardcoded to `Clinic.Id == 1` |
| `Controllers/PatientAuthAndPortalController.cs` | 494 | Patient registration/login/refresh, profile, favorites, notifications, FCM device token, soft-account deletion |
| `Controllers/PatientBookingController.cs` | 1,025 | **Fat controller** (18 endpoints): public locations/specialties/clinics/doctors/slots, booking create, patient appointments, treatments, reviews |
| `Controllers/SuperAdminController.cs` | 788 | **Fat controller** (22 endpoints): overview, clinic provisioning/resets, patient risk list & blocking, appointments, webhooks, admins, sessions, audit logs, outbox, provider status |
| **DTOs** | | |
| `DTOs/ClinicDtos.cs` | 237 | 26 DTO records for lookups, discovery, slots, bookings, clinic portal, integration, reviews, and treatments |
| `DTOs/PatientDtos.cs` | 61 | 8 DTO records for patient auth, profile, schedules, FCM token, and account deletion |
| `DTOs/SuperAdminDtos.cs` | 148 | 16 DTO records for SuperAdmin auth/sessions/accounts, clinic provisioning, patient summaries, and audit/webhook views |
| **Models** | | |
| `Models/ClinicEntities.cs` | 347 | Core domain entities (`CityArea`, `Specialty`, `Clinic`, `Doctor`, `DoctorSchedule`, `DoctorTimeOff`, `Appointment`, `AppointmentStatusHistory`, `BlockedPatient`, `WebhookDeliveryLog`, `PatientAccount`, `PatientFavorite`, `PatientNotification`, `ClinicUser`, `ClinicReview`, `ClinicTreatment`) and enums |
| `Models/SecurityEntities.cs` | 110 | `SuperAdminAccount`, `AuthSession`, `AuthRefreshToken`, `AuditLog`, `SecurityActorTypes`, `SessionStatus` |
| `Models/OutboxEntities.cs` | 58 | `OutboxMessage`, `OutboxStatus`, `OutboxEventTypes` |
| **Data & Migrations** | | |
| `Data/AppDbContext.cs` | 342 | 21 `DbSet<T>` mappings, 10 tenant `HasQueryFilter` rules, `SeedAsync` dev dataset |
| `Data/DesignTimeDbContextFactory.cs` | 41 | `IDesignTimeDbContextFactory<AppDbContext>` for `dotnet ef` CLI commands |
| `Data/Configurations/CoreEntitiesConfiguration.cs` | 110 | Fluent configs for `CityArea`, `Specialty`, `Clinic`, `Doctor` |
| `Data/Configurations/SchedulingEntitiesConfiguration.cs` | 142 | Fluent configs for `DoctorSchedule`, `DoctorTimeOff`, `Appointment`, `AppointmentStatusHistory` |
| `Data/Configurations/PatientAndPortalEntitiesConfiguration.cs` | 226 | Fluent configs for `BlockedPatient`, `WebhookDeliveryLog`, `PatientAccount`, `PatientFavorite`, `PatientNotification`, `ClinicUser`, `ClinicReview`, `ClinicTreatment` |
| `Data/Configurations/SecurityEntitiesConfiguration.cs` | 114 | Fluent configs for `SuperAdminAccount`, `AuthSession`, `AuthRefreshToken`, `AuditLog` |
| `Data/Configurations/OutboxEntityConfiguration.cs` | 35 | Fluent config for `OutboxMessage` |
| `Migrations/20261206214338_*.cs` .. `20261212140609_*.cs` | — | 6 EF Core SQL Server migrations + `AppDbContextModelSnapshot.cs` + stale Phase-1 `InitialSqlServer.sql` |
| **Services & Background Workers** | | |
| `Services/BookingTransactionService.cs` | 1,301 | Transactional booking, manual booking, reschedule, status transitions, check-in, `sp_getapplock`, idempotency, Outbox enqueue |
| `Services/TokenAndSessionService.cs` | 833 | JWT issuing, DB session tracking, refresh token rotation & reuse detection, revocation |
| `Services/OutboxService.cs` | 477 | Outbox enqueue, atomic SQL Server `READPAST` lease claiming, stale recovery, exponential backoff, metrics |
| `Services/NotificationProviders.cs` | 453 | `NotificationChannelRouter` + `FcmNotificationProvider`, `SmsNotificationProvider`, `WhatsappNotificationProvider`, `EmailNotificationProvider` |
| `Services/SlotEngineService.cs` | 296 | Doctor slot generation & booking slot validation (working hours, breaks, leaves, overlaps, grid alignment) |
| `Services/BookingLifecycleService.cs` | 232 | `AppointmentStatus` transition rules per `StatusActorRole` and status history persistence |
| `Services/UrlSecurityValidator.cs` | 231 | Webhook/Maps/Photo URL validation + SSRF-safe `SocketsHttpHandler` with connect-time IP checks |
| `Services/AuditLogService.cs` | 220 | Audit trail persistence with automatic recursive PII/secret redaction & correlation ID extraction |
| `Services/WebhookDispatcherService.cs` | 212 | HMAC-SHA256 outbound webhook HTTP delivery with 3 inline retries and `WebhookDeliveryLogs` persistence |
| `Services/AppointmentReminderWorker.cs` | 150 | `BackgroundService` polling `Asia/Amman` appointment windows and queuing idempotent reminder Outbox messages |
| `Services/JordanTimeService.cs` | 102 | `Asia/Amman` / `Jordan Standard Time` conversion and past-slot clock helpers |
| `Services/PasswordSecurityService.cs` | 102 | BCrypt (work factor 12) hashing/verification, complexity rules, lockout constants (`5` attempts / `15` min) |
| `Services/OutboxProcessorWorker.cs` | 95 | `BackgroundService` running lease recovery and sequential Outbox batch dispatch |
| `Services/WebhookQueueService.cs` | 71 | Bounded `Channel<WebhookJob>(2000)` (`InMemoryWebhookQueue`) and **unregistered** `WebhookBackgroundWorker` |
| `Services/PatientNotificationService.cs` | 57 | Helper creating `PatientNotification` entities in `AppDbContext` |
| `Services/PhoneNormalizer.cs` | 18 | Jordan phone prefix normalization (`+962`/`00962`/`962` -> `07...`) |
| **Web Portals (`wwwroot/`)** | | |
| `wwwroot/clinic-portal.html` | 1,045 | Clinic Portal markup & dialogs |
| `wwwroot/js/clinic-portal-app.js` | 2,018 | Clinic Portal SPA logic, JWT refresh flow, dashboard/schedule/appointment actions |
| `wwwroot/super-admin.html` | 1,925 | Super Admin console HTML + inline JavaScript |
| `wwwroot/js/mawaidi-ui.js` & `wwwroot/css/mawaidi-ds.css` | 746 / 1,846 | Shared portal UI helper utilities & design system stylesheet |

> **Legacy / Non-.NET Clutter Inside `MawaidiClinics.Api/`:**
> The folder `MawaidiClinics.Api/` still contains leftover artifacts from an earlier prototype: Python FastAPI source (`backend/`), React/Vite source (`frontend/`), portable binaries (`.tools/`), SQLite files (`mawaidi.db` 0 bytes, `mawaidi_clinics.db`, `-shm`, `-wal`, `backups/`), and Python-targeted `.env.example`, `start.ps1`, and `start.sh` (which launch `uvicorn` on `:8000` and Vite on `:5173`, **not** `dotnet`). **Do not delete `mawaidi_clinics.db`** prematurely because `MawaidiClinics.Migrator` and `SqlServerMigrationAndIntegrationTests` read it from disk.

---

## 3. Startup & Middleware Pipeline (`Program.cs`)

### DI & Service Configuration Order

1. **Controllers & JSON (`Program.cs:23-27`)**: Registers MVC controllers with `UtcDateTimeJsonConverter`, normalizing parsed `DateTime` values to UTC and formatting serialized `DateTime` values with explicit UTC ISO-8601 suffixes.
2. **Swagger (`28-33`)**: Registers OpenAPI v1 with `CustomSchemaIds(type => type.FullName?.Replace("+", "."))` to avoid collisions on nested controller DTOs.
3. **Tenant Context (`35-36`)**: Registers `HttpTenantContext` (scoped `ITenantContext`), which reads `clinicId` from `HttpContext.User` only when `actorType == "ClinicUser"`.
4. **JWT Key Fail-Fast (`38-43`)**: Reads `Jwt:Key`; throws `InvalidOperationException` on startup if missing or under 32 UTF-8 bytes (256 bits).
5. **Forwarded Headers (`45-58`)**: Configures `XForwardedFor` and `XForwardedProto` (`ForwardLimit = 2`) plus optional `ForwardedHeaders:KnownProxies`.
6. **Authentication (`60-125`)**: `JwtBearerDefaults.AuthenticationScheme` enforcing `ValidateIssuer` (`MawaidiClinics.Api`), `ValidateAudience` (`MawaidiClinicPortal`, `MawaidiPatientApp`, `MawaidiSuperAdmin`), `ValidateLifetime` (`ClockSkew = 30s`), and `ValidateIssuerSigningKey`. `OnTokenValidated` invokes `ITokenAndSessionService.IsAccessTokenSessionValidAsync` on **every authenticated request** to reject revoked/expired sessions, disabled accounts/clinics, tokens issued prior to password change, and `SuperAdmin` tokens flagged `MustChangePassword` outside auth maintenance routes.
7. **Authorization Policies (`127-171`)**: Sets `FallbackPolicy = RequireAuthenticatedUser()` (secure-by-default unless `[AllowAnonymous]` is explicitly declared) and defines:
   - `ClinicPortalAccess`: `actorType == ClinicUser`, `clinicId` present, `Role` in `{ClinicOwner, Receptionist, ClinicAdmin}`
   - `ClinicOwnerOnly`: `actorType == ClinicUser`, `clinicId` present, `Role` in `{ClinicOwner, ClinicAdmin}`
   - `ClinicAppointmentsManage`: `actorType == ClinicUser`, `clinicId` present, `Role` in `{ClinicOwner, Receptionist, ClinicAdmin}`
   - `PatientOnly`: `actorType == Patient`, `patientId` & `patientPhone` present, `Role == Patient`
   - `SuperAdminOnly`: `actorType == SuperAdmin`, `Role == SuperAdmin`
8. **Rate Limiting (`173-288`)**: Returns HTTP `429` JSON (`RATE_LIMIT_EXCEEDED`) and writes an `AuditLogs` record.
   - **Global Limiter**: `180` req/min fixed window partitioned by `sid:{sessionId}` or `ip:{remoteIp}`.
   - **Named Policies** (all `QueueLimit = 0`, defaults overridable via `RateLimiting:*`):
     - `auth-login`: `8` req / `1 min` by IP
     - `auth-refresh`: `20` req / `1 min` by IP
     - `auth-register`: `5` req / `5 min` by IP
     - `booking-write`: `15` req / `1 min` by `ip:actorId`
     - `slots-read`: `60` req / `1 min` by IP
     - `admin-api`: `60` req / `1 min` by `superAdminId:ip`
9. **Database (`290-306`)**: Requires `ConnectionStrings:DefaultConnection` (fail-fast if empty); binds `AppDbContext` to SQL Server with `EnableRetryOnFailure(5, 10s)` and `CommandTimeout(30)`.
10. **App Services & Workers (`308-333`)**: Binds `Outbox`, `Reminders`, `Notifications` option sections; configures named `HttpClient` `"ClinicWebhookClient"` with `UrlSecurityValidator.CreateSsrfSafeHandler` and `"NotificationChannelClient"` (12s timeout); registers all services plus `OutboxProcessorWorker` and `AppointmentReminderWorker`. Note: `IWebhookQueue` is registered as singleton `InMemoryWebhookQueue`, but `WebhookBackgroundWorker` is **not** registered as a hosted service.
11. **CORS (`335-364`)**: Named policy `"MawaidiCors"`:
    - Uses `Cors:AllowedOrigins` with `.AllowAnyHeader().AllowAnyMethod()` when configured.
    - Otherwise in `Development` or `Testing`, allows only `http(s)://localhost` and `127.0.0.1`.
    - Otherwise denies all cross-origin browser requests (`_ => false`).

### Startup Migration & Seeding (`Program.cs:368-434`)

- Runs `db.Database.MigrateAsync()` when `Database:AutoMigrateOnStartup` is `true` (defaults to `IsDevelopment()`).
- Runs `AppDbContext.SeedAsync(db)` **only** when `IsDevelopment() && Database:SeedOnStartup` (`true` default in Dev). Also syncs any `Clinic` missing a `ClinicOwner` row in `ClinicUsers`, and calls `new ClinicAuthController(...).EnsureSuperAdminBootstrappedIfEmptyAsync()` using `SuperAdmin:Username` / `SuperAdmin:Password` config keys.

### HTTP Middleware Execution Order (`Program.cs:436-521`)

1. Non-Development only: `UseExceptionHandler` (returns standardized JSON `{ error: "INTERNAL_ERROR", message, correlationId }`) + `UseHsts()`.
2. Production only: `UseHttpsRedirection()`.
3. `UseForwardedHeaders()`.
4. Custom **Security Headers Middleware** (`463-486`): injects `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`, `Permissions-Policy`, `X-Permitted-Cross-Domain-Policies: none`, `Content-Security-Policy` (note: allows `'unsafe-inline'` scripts/styles and `connect-src 'self'`), and appends `Cache-Control: no-store, no-cache, must-revalidate` + `Pragma: no-cache` on `/api/v1/{auth,admin,portal,patient,integration,appointments}*`.
5. Minimal endpoint `GET /api/v1/health/db` (`[AllowAnonymous]`) checking `db.Database.CanConnectAsync`.
6. Development only: `UseSwagger()` + `UseSwaggerUI()`.
7. `UseRateLimiter()` -> `UseCors("MawaidiCors")` -> `UseStaticFiles()` (disables caching for `.html`, `.js`, `.css`) -> `UseAuthentication()` -> `UseAuthorization()` -> `MapControllers()`.

### Required Configuration Keys (Without Secret Values)

| Key | Required? | Purpose / Notes |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | **Required** | SQL Server connection string (`MawaidiDB` / `MawaidiDB_Test`). App fails on startup if empty. |
| `Jwt:Key` | **Required** | Symmetric HS256 signing key (`>= 32` UTF-8 bytes). Set via User Secrets (`dotnet user-secrets`) or env var `Jwt__Key`. |
| `Jwt:ClinicAccessMinutes`, `ClinicRefreshHours`, `PatientAccessMinutes`, `PatientRefreshHours`, `AdminAccessMinutes`, `AdminRefreshHours` | Optional | Token lifetimes (defaults: Clinic `15m / 168h`, Patient `30m / 720h`, Admin `15m / 12h`). |
| `SuperAdmin:Username`, `SuperAdmin:Password` | Dev/Bootstrap | Used only when `SuperAdminAccounts` table is empty during Dev bootstrap (`EnsureSuperAdminBootstrappedIfEmptyAsync`). |
| `Database:AutoMigrateOnStartup`, `Database:SeedOnStartup` | Optional | Booleans controlling EF auto-migration and dev sample seeding. |
| `Cors:AllowedOrigins` | Prod browser access | Array of allowed origins; empty disables CORS in non-Dev/Testing environments. |
| `ForwardedHeaders:KnownProxies` | Behind reverse proxy | Array of proxy IP addresses trusted for `X-Forwarded-*`. |
| `RateLimiting:{Login,Refresh,Register,Booking,Slots,Admin}PermitLimit` | Optional | Overrides fixed-window permit limits (`8, 20, 5, 15, 60, 60`). |
| `Outbox:*` | Optional | Worker enablement (`Enabled`), `PollIntervalSeconds`, `BatchSize`, `MaxRetries`, backoff & lease durations. |
| `Reminders:*` | Optional | `Enabled`, `PollIntervalSeconds`, `LeadMinutes` (`[1440, 120]`), `WindowToleranceMinutes`. |
| `Notifications:{Fcm,Sms,Whatsapp,Email}:*` | Optional | Channel enable flags and external provider credentials (`appsettings.json` disables all by default). |

---

## 4. Complete API Endpoints Reference

All routes are served under `/api/v1`. Unless marked `[AllowAnonymous]`, endpoints inherit `FallbackPolicy` (`RequireAuthenticatedUser`).  
**Compatibility Marker:** Endpoints marked **⚠️ Keep** are actively called by production clients (`Flutter`, `Portal JS`, `Admin HTML`, or `External HIS`) and must preserve URL paths and JSON contract compatibility during refactoring.

### 4.1 System Health (`Program.cs`)

| Method | Path | Auth / Policy | Rate Limit | Request / Response | Client(s) | Compat |
|---|---|---|---|---|---|---|
| `GET` | `/api/v1/health/db` | `[AllowAnonymous]` | Global | **Res:** `200` `{ status: "healthy" }` or `503` `{ status: "unhealthy" }` | Infra / Health | **⚠️ Keep** |

### 4.2 Shared Authentication & Session Management (`AuthSessionController` & `ClinicAuthController` — `/api/v1/auth`)

| Method | Path | Auth / Policy | Rate Limit | Request Params / DTO | Response Format / Status Codes | Client(s) | Compat |
|---|---|---|---|---|---|---|
| `POST` | `/api/v1/auth/clinic-login` | `[AllowAnonymous]` | `auth-login` | `PortalLoginRequest` (`UsernameOrEmail?`, `ClinicCode?`, `Password`) | `200` `{ token, refreshToken, sessionId, expiresAtUtc, refreshExpiresAtUtc, clinicId, clinicCode, nameAr, autoApproveBookings, clinicUserId, fullName, usernameOrEmail, role }`; `400`/`401`/`403`/`423` | **Unused** (duplicates `/portal/login`) | Safe to deprecate |
| `POST` | `/api/v1/auth/admin-login` | `[AllowAnonymous]` | `auth-login` | `SuperAdminLoginRequest` (`Username`, `Password`) | `200` `SuperAdminLoginResponse` (`Token`, `Username`, `Role`, `RefreshToken`, `ExpiresAtUtc`, `SessionId`, `MustChangePassword`, `MfaEnabled`); `401`/`403`/`423` | Admin HTML | **⚠️ Keep** |
| `POST` | `/api/v1/auth/refresh` | `[AllowAnonymous]` | `auth-refresh` | `RefreshTokenRequest` (`RefreshToken`) | `200` `{ token, refreshToken, sessionId, expiresAtUtc, refreshExpiresAtUtc, actorType, role, clinicId }`; `401`/`4xx` `{ error, message }` | Portal JS, Admin HTML | **⚠️ Keep** |
| `POST` | `/api/v1/auth/logout` | `[Authorize]` | Global | `LogoutRequest?` (`RefreshToken?`) | `200` `{ message }`; `401` | Flutter, Portal JS, Admin HTML | **⚠️ Keep** |
| `POST` | `/api/v1/auth/logout-all` | `[Authorize]` | Global | None | `200` `{ message, revokedCount }`; `401` | Flutter, Portal JS, Admin HTML | **⚠️ Keep** |
| `GET` | `/api/v1/auth/sessions` | `[Authorize]` | Global | None | `200` `List<AuthSessionDto>`; `401` | Flutter | **⚠️ Keep** |
| `DELETE` | `/api/v1/auth/sessions/{sessionId:guid}` | `[Authorize]` | Global | Route: `sessionId` | `200` `{ message, sessionId }`; `401`/`403`/`404` | Flutter | **⚠️ Keep** |
| `POST` | `/api/v1/auth/change-password` | `[Authorize]` | `auth-login` | `ChangePasswordRequest` (`CurrentPassword`, `NewPassword` [8–128]) | `200` `{ message }`; `400`/`401` | Flutter, Portal JS, Admin HTML | **⚠️ Keep** |

### 4.3 Public Catalog, Availability, Patient Booking & Reviews (`PatientBookingController` — `/api/v1`)

| Method | Path | Auth / Policy | Rate Limit | Request Params / DTO | Response Format / Status Codes | Client(s) | Compat |
|---|---|---|---|---|---|---|
| `GET` | `/api/v1/locations` | `[AllowAnonymous]` | Global | None | `200` `List<CityAreaDto>` | Flutter, Admin HTML | **⚠️ Keep** |
| `GET` | `/api/v1/specialties` | `[AllowAnonymous]` | Global | None | `200` `List<SpecialtyDto>` | Flutter, Admin HTML | **⚠️ Keep** |
| `GET` | `/api/v1/clinics` | `[AllowAnonymous]` | Global | Query: `governorate?`, `cityAreaId?`, `specialtyId?`, `search?`, `openNow?`, `sort?`, `page?`, `pageSize?` | `200` `List<ClinicSummaryDto>` | Flutter | **⚠️ Keep** |
| `GET` | `/api/v1/clinics/{clinicId:int}` | `[AllowAnonymous]` | Global | Route: `clinicId` | `200` clinic summary + `reviewsCount`, `maxPatientsPerHour`, `specialties[]`, `doctors[]`, `treatments[]`; `404` | Flutter | **⚠️ Keep** |
| `GET` | `/api/v1/doctors/{doctorId:int}` | `[AllowAnonymous]` | Global | Route: `doctorId` | `200` doctor details + clinic info, `reviewsCount`, `averageRating`, `schedules[]`; `404` | Flutter | **⚠️ Keep** |
| `GET` | `/api/v1/clinics/{clinicId:int}/doctors` | `[AllowAnonymous]` | Global | Route: `clinicId`; Query: `specialtyId?` | `200` `List<DoctorDto>` | Flutter, Admin HTML | **⚠️ Keep** |
| `GET` | `/api/v1/doctors/{doctorId:int}/slots` | `[AllowAnonymous]` | `slots-read` | Route: `doctorId`; Query: `date` (`DateOnly`), `treatmentId?`, `durationMinutes?` (ignored) | `200` `List<TimeSlotDto>`; `404` | Flutter | **⚠️ Keep** |
| `POST` | `/api/v1/appointments` | `[AllowAnonymous]` (enforces phone match if `Patient` JWT present) | `booking-write` | Header: `X-Idempotency-Key?`; Body: `CreateAppointmentRequest` (`ClinicId`, `DoctorId`, `PatientName`, `PatientPhone`, `VisitType`, `PatientNotes?`, `AppointmentDate`, `StartTime`, `TreatmentId?`, `DurationMinutes?`) | `201` (or `200` idempotent replay) `AppointmentResponseDto`; `403`/`4xx` `{ error, message }` | Flutter | **⚠️ Keep** |
| `GET` | `/api/v1/appointments/by-phone` | `PatientOnly` | Global | Query: `phone?` | `200` `List<AppointmentResponseDto>`; `401`/`403` | Flutter | **⚠️ Keep** |
| `GET` | `/api/v1/appointments/{reference}` | `PatientOnly` | Global | Route: `reference` | `200` `AppointmentResponseDto`; `401`/`403`/`404` | Unused directly (`CreatedAtAction` target) | **⚠️ Keep** (`CreatedAtAction`) |
| `GET` | `/api/v1/appointments/{reference}/details` | `PatientOnly` | Global | Route: `reference` | `200` appointment DTO + `statusHistory[]`; `401`/`403`/`404` | Flutter | **⚠️ Keep** |
| `PATCH` | `/api/v1/appointments/{reference}/reschedule` | `PatientOnly` | `booking-write` | Route: `reference`; Body: `RescheduleAppointmentRequest` (`NewDate`, `NewStartTime`) | `200` `AppointmentResponseDto`; `401`/`403`/`4xx` `{ error, message }` | Flutter | **⚠️ Keep** |
| `PATCH` | `/api/v1/appointments/{reference}/cancel` | `PatientOnly` | `booking-write` | Route: `reference` | `200` `AppointmentResponseDto`; `401`/`403`/`404`/`4xx` `{ error, message }` | Flutter | **⚠️ Keep** |
| `GET` | `/api/v1/clinics/{clinicId:int}/treatments` | `[AllowAnonymous]` | Global | Route: `clinicId` | `200` `List<ClinicTreatmentDto>`; `404` | Repo method exists, unused by Flutter UI | Keep/optional |
| `GET` | `/api/v1/clinics/{clinicId:int}/reviews` | `[AllowAnonymous]` (checks Patient JWT for `IsOwnedByCaller`) | Global | Route: `clinicId` | `200` `ClinicReviewsSummaryDto`; `404` | Flutter | **⚠️ Keep** |
| `GET` | `/api/v1/doctors/{doctorId:int}/reviews` | `[AllowAnonymous]` (checks Patient JWT for `IsOwnedByCaller`) | Global | Route: `doctorId` | `200` `ClinicReviewsSummaryDto`; `404` | Flutter | **⚠️ Keep** |
| `POST` | `/api/v1/clinics/{clinicId:int}/reviews` | `PatientOnly` | Global | Route: `clinicId`; Body: `UpsertReviewRequest` (`Rating` 1–5, `Comment?`, `DoctorId?`) | `201` or `200` `{ review: ClinicReviewDto, clinicRating }`; `400`/`401`/`404` | Flutter | **⚠️ Keep** |
| `DELETE` | `/api/v1/reviews/{reviewId:int}` | `PatientOnly` | Global | Route: `reviewId` | `200` `{ message, reviewId }`; `401`/`403`/`404` | Flutter | **⚠️ Keep** |

### 4.4 Patient Account, Favorites, Notifications & Lifecycle (`PatientAuthAndPortalController` — `/api/v1/patient`)

| Method | Path | Auth / Policy | Rate Limit | Request Params / Body DTO | Response Format / Status Codes | Client(s) | Compat |
|---|---|---|---|---|---|---|---|
| `POST` | `/api/v1/patient/auth/register` | `[AllowAnonymous]` | `auth-register` | `PatientRegisterRequest` (`FullName`, `Phone`, `Email?`, `Password`, `PreferredLanguage?`) | `200` `PatientAuthResponse` (`Token`, `Profile`, `RefreshToken`, `ExpiresAtUtc`, `SessionId`); `400`/`409` | Flutter | **⚠️ Keep** |
| `POST` | `/api/v1/patient/auth/login` | `[AllowAnonymous]` | `auth-login` | `PatientLoginRequest` (`Phone`, `Password`) | `200` `PatientAuthResponse`; `401`/`403`/`423` | Flutter | **⚠️ Keep** |
| `POST` | `/api/v1/patient/auth/refresh` | `[AllowAnonymous]` | `auth-refresh` | `RefreshTokenRequest` (`RefreshToken`) | `200` `{ token, refreshToken, sessionId, expiresAtUtc, refreshExpiresAtUtc }`; `401`/`4xx` `{ error, message }` | Flutter | **⚠️ Keep** |
| `GET` | `/api/v1/patient/profile` | `PatientOnly` | Global | None | `200` `PatientProfileDto`; `401`/`404` | Flutter | **⚠️ Keep** |
| `PUT` | `/api/v1/patient/profile` | `PatientOnly` | Global | `PatientUpdateProfileRequest` (`FullName`, `Email?`, `PreferredLanguage?`, `NotificationsEnabled?`) | `200` `PatientProfileDto`; `401`/`404` | Flutter | **⚠️ Keep** |
| `GET` | `/api/v1/patient/favorites` | `PatientOnly` | Global | None | `200` `List<ClinicSummaryDto>`; `401` | Flutter | **⚠️ Keep** |
| `POST` | `/api/v1/patient/favorites/{clinicId:int}` | `PatientOnly` | Global | Route: `clinicId` | `200` `{ message, clinicId }`; `401`/`404` | Flutter | **⚠️ Keep** |
| `DELETE` | `/api/v1/patient/favorites/{clinicId:int}` | `PatientOnly` | Global | Route: `clinicId` | `200` `{ message, clinicId }`; `401` | Flutter | **⚠️ Keep** |
| `GET` | `/api/v1/patient/notifications` | `PatientOnly` | Global | None | `200` up to 50 items `{ id, appointmentId, bookingReference, type, titleAr, titleEn, bodyAr, bodyEn, isRead, createdAt }`; `401` | Flutter | **⚠️ Keep** |
| `PATCH` | `/api/v1/patient/notifications/{id:int}/read` | `PatientOnly` | Global | Route: `id` | `200` `{ id, isRead }`; `401`/`404` | Flutter | **⚠️ Keep** |
| `PATCH` | `/api/v1/patient/notifications/read-all` | `PatientOnly` | Global | None | `200` `{ updated }`; `401` | Flutter | **⚠️ Keep** |
| `POST` | `/api/v1/patient/device-token` | `PatientOnly` | Global | `RegisterDeviceTokenRequest` (`DeviceToken?` max 300) | `200` `{ registered }`; `401`/`404` | Repo method exists, unused by Flutter UI | Keep |
| `POST` | `/api/v1/patient/account/delete` | `PatientOnly` | Global | `DeletePatientAccountRequest` (`CurrentPassword`, `Reason?`) | `200` `{ message }`; `401`/`404` | Flutter | **⚠️ Keep** |

### 4.5 Clinic Portal (`ClinicPortalController` — `/api/v1/portal`)

| Method | Path | Auth / Policy | Rate Limit | Request Params / Body DTO | Response Format / Status Codes | Client(s) | Compat |
|---|---|---|---|---|---|---|---|
| `POST` | `/api/v1/portal/login` | `[AllowAnonymous]` | `auth-login` | `PortalLoginRequest` (`UsernameOrEmail?`, `ClinicCode?`, `Password`) | `200` `{ token, refreshToken, sessionId, expiresAtUtc, refreshExpiresAtUtc, clinicId, clinicCode, nameAr, autoApproveBookings, clinicUserId, fullName, usernameOrEmail, role }`; `400`/`401`/`403`/`423` | Portal JS | **⚠️ Keep** |
| `GET` | `/api/v1/portal/dashboard` | `ClinicPortalAccess` | Global | Query: `date?` (`DateOnly?`) | `200` stats, 14-day `trendDays[]`, `doctorsOverview[]`, `recentActivity[]`, `recentAppointments[]`, `upcomingAppointments[]`, `currentUser`; `401`/`404` | Portal JS | **⚠️ Keep** |
| `GET` | `/api/v1/portal/specialties` | `ClinicOwnerOnly` | Global | None | `200` `[{ id, nameAr, nameEn, iconName }]` | Portal JS | **⚠️ Keep** |
| `GET` | `/api/v1/portal/doctors` | `ClinicPortalAccess` | Global | None | `200` clinic doctors + `schedules[]` + `upcomingLeaves[]`; `401` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/doctors/upload-photo` | `ClinicOwnerOnly` | Global | Multipart `IFormFile? file` (max 5 MB, `[RequestSizeLimit(6MB)]`, jpg/png/webp/gif) | `200` `{ photoUrl, message }`; `400`/`401` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/doctors` | `ClinicOwnerOnly` | Global | `PortalUpsertDoctorRequest` | `201` `{ message, doctor }`; `400`/`401` | Portal JS | **⚠️ Keep** |
| `PUT` | `/api/v1/portal/doctors/{doctorId:int}` | `ClinicOwnerOnly` | Global | Route: `doctorId`; `PortalUpsertDoctorRequest` | `200` `{ message, doctor }`; `400`/`401`/`403`/`404` | Portal JS | **⚠️ Keep** |
| `PATCH` | `/api/v1/portal/doctors/{doctorId:int}/status` | `ClinicOwnerOnly` | Global | Route: `doctorId`; `PortalDoctorStatusRequest?` | `200` `{ message, id, isActive }`; `401`/`403`/`404` | Portal JS | **⚠️ Keep** |
| `PUT` | `/api/v1/portal/doctors/{doctorId:int}/schedules` | `ClinicOwnerOnly` | Global | Route: `doctorId`; `PortalUpdateDoctorSchedulesRequest` | `200` `{ message, doctor }`; `400`/`401`/`403`/`404` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/doctors/{doctorId:int}/leaves` | `ClinicOwnerOnly` | Global | Route: `doctorId`; `PortalAddDoctorLeaveRequest` | `200` `{ message, leave }`; `400`/`401`/`403`/`404` | Portal JS | **⚠️ Keep** |
| `DELETE` | `/api/v1/portal/doctors/{doctorId:int}/leaves/{leaveId:int}` | `ClinicOwnerOnly` | Global | Route: `doctorId`, `leaveId` | `200` `{ message, leaveId }`; `401`/`403`/`404` | Portal JS | **⚠️ Keep** |
| `GET` | `/api/v1/portal/staff` | `ClinicOwnerOnly` | Global | None | `200` `[{ id, clinicId, fullName, usernameOrEmail, role, isActive, createdAt }]`; `401` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/staff` | `ClinicOwnerOnly` | Global | `PortalCreateStaffRequest` (`FullName`, `UsernameOrEmail`, `Password`, `Role?`) | `200` `{ message, staff }`; `400`/`401`/`409` | Portal JS | **⚠️ Keep** |
| `PATCH` | `/api/v1/portal/staff/{userId:int}/status` | `ClinicOwnerOnly` | Global | Route: `userId`; `PortalStaffStatusRequest?` | `200` `{ message, id, isActive }`; `400`/`401`/`403`/`404` | Portal JS | **⚠️ Keep** |
| `GET` | `/api/v1/portal/blocked-patients` | `ClinicPortalAccess` | Global | None | `200` `[{ id, clinicId, patientPhone, reasonAr, blockedAtUtc }]`; `401` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/blocked-patients` | `ClinicPortalAccess` | Global | `BlockPatientRequest` (`PatientPhone`, `ReasonAr?`) | `200` `{ message, phone }`; `400`/`401` | Portal JS | **⚠️ Keep** |
| `DELETE` | `/api/v1/portal/blocked-patients/{phone}` | `ClinicPortalAccess` | Global | Route: `phone` | `200` `{ message, phone }`; `401`/`404` | Portal JS | **⚠️ Keep** |
| `GET` | `/api/v1/portal/appointments` | `ClinicPortalAccess` | Global | Query: `date?` | `200` up to 500 appointments + `bookingSource`, `isCheckedIn`, `integrationStatus`; `401` | Portal JS | **⚠️ Keep** |
| `GET` | `/api/v1/portal/appointments/{id:int}` | `ClinicPortalAccess` | Global | Route: `id` | `200` details + `statusHistory[]` + `webhookLogs[]`; `401`/`404` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/appointments/{id:int}/approve` | `ClinicPortalAccess` | Global | Route: `id` | `200` `{ message, bookingReference, status }`; `401`/`404`/`4xx` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/appointments/{id:int}/reject` | `ClinicPortalAccess` | Global | Route: `id`; `RejectAppointmentRequest` | `200` `{ message, bookingReference, status, clinicDecisionNote }`; `401`/`404`/`4xx` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/appointments/{id:int}/propose-reschedule` | `ClinicPortalAccess` | Global | Route: `id`; `ProposeRescheduleRequest` | `200` `{ message, bookingReference, proposedDate, proposedStartTime }`; `401`/`404`/`4xx` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/appointments/{id:int}/reschedule` | `ClinicPortalAccess` | `booking-write` | Route: `id`; `PortalRescheduleRequest` | `200` `{ message, bookingReference, appointmentDate }`; `401`/`4xx` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/appointments/{id:int}/check-in` | `ClinicPortalAccess` | Global | Route: `id` | `200` `{ message, bookingReference }`; `401`/`4xx` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/appointments/{id:int}/complete` | `ClinicPortalAccess` | Global | Route: `id` | `200` `{ message, bookingReference, status }`; `401`/`404`/`4xx` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/appointments/{id:int}/cancel` | `ClinicPortalAccess` | Global | Route: `id`; `CancelClinicAppointmentRequest?` | `200` `{ message, bookingReference, status }`; `401`/`404`/`4xx` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/appointments/{id:int}/no-show` | `ClinicPortalAccess` | Global | Route: `id` | `200` `{ message, bookingReference, status }`; `401`/`404`/`4xx` | Portal JS | **⚠️ Keep** |
| `POST` | `/api/v1/portal/appointments/manual` | `ClinicPortalAccess` | `booking-write` | `ManualAppointmentRequest` | `201` `{ message, id, bookingReference, appointmentDate, startTime, endTime }`; `401`/`4xx` | Portal JS | **⚠️ Keep** |
| `PUT` | `/api/v1/portal/settings` | `ClinicOwnerOnly` | Global | `UpdateClinicSettingsRequest` (`AutoApproveBookings`, `GoogleMapsUrl?`, `WebhookUrl?`, `MaxPatientsPerHour?`) | `200` `{ message, autoApproveBookings, maxPatientsPerHour, googleMapsUrl, webhookUrl }`; `400`/`401`/`404` | Portal JS | **⚠️ Keep** |
| `GET` | `/api/v1/portal/treatments` | `ClinicOwnerOnly` | Global | None | `200` `List<ClinicTreatmentDto>`; `401` | Unused | Optional |
| `POST` | `/api/v1/portal/treatments` | `ClinicOwnerOnly` | Global | `PortalUpsertTreatmentRequest` | `201` `{ message, treatment: ClinicTreatmentDto }`; `400`/`401` | Unused | Optional |
| `PUT` | `/api/v1/portal/treatments/{treatmentId:int}` | `ClinicOwnerOnly` | Global | Route: `treatmentId`; `PortalUpsertTreatmentRequest` | `200` `{ message, treatment }`; `400`/`401`/`403`/`404` | Unused | Optional |
| `DELETE` | `/api/v1/portal/treatments/{treatmentId:int}` | `ClinicOwnerOnly` | Global | Route: `treatmentId` | `200` `{ message, treatmentId }`; `401`/`403`/`404` | Unused | Optional |
| `GET` | `/api/v1/portal/notifications/events` | `ClinicPortalAccess` | Global | None | `200` `{ outboxEvents[], webhookDeliveries[] }`; `401` | Portal JS | **⚠️ Keep** |

### 4.6 Super Admin (`SuperAdminController` + `AdminClinicsController` — `/api/v1/admin`)

All endpoints require `SuperAdminOnly` + `admin-api` rate limit (`60` req/min).

| Method | Path | Controller | Request Params / Body DTO | Response Format / Status Codes | Client(s) | Compat |
|---|---|---|---|---|---|---|
| `GET` | `/api/v1/admin/overview` | `SuperAdmin` | None | `200` `{ totalClinics, activeClinics, totalAppointments, failedWebhooks, recentAppointments[] }` | Admin HTML | **⚠️ Keep** |
| `GET` | `/api/v1/admin/clinics` | `SuperAdmin` | None | `200` `List<AdminClinicListItemDto>` | Admin HTML | **⚠️ Keep** |
| `POST` | `/api/v1/admin/clinics` | `SuperAdmin` | `CreateSuperAdminClinicRequest` | `200` `{ id, clinicCode, initialPassword, nameAr, autoApproveBookings, maxPatientsPerHour }`; `400`/`409` | Admin HTML | **⚠️ Keep** |
| `PUT` | `/api/v1/admin/clinics/{id:int}` | `SuperAdmin` | Route: `id`; `UpdateSuperAdminClinicRequest` | `200` `{ message }`; `400`/`404` | Admin HTML | **⚠️ Keep** |
| `PATCH` | `/api/v1/admin/clinics/{id:int}/toggle-active` | `SuperAdmin` | Route: `id` | `200` `{ id, isActive }`; `404` | Admin HTML | **⚠️ Keep** |
| `POST` | `/api/v1/admin/clinics/{id:int}/reset-credentials` | `SuperAdmin` | Route: `id` | `200` `ResetClinicCredentialsResponse`; `404` | Admin HTML | **⚠️ Keep** |
| `POST` | `/api/v1/admin/doctors` | `AdminClinics` | Inline `CreateDoctorRequest` | `200` doctor summary; `400`/`404` | Admin HTML | **⚠️ Keep** |
| `GET` | `/api/v1/admin/doctors/{doctorId:int}/schedule` | `AdminClinics` | Route: `doctorId` | `200` `{ doctorId, fullNameAr, isActive, schedules[], timeOffs[] }`; `404` | Admin HTML | **⚠️ Keep** |
| `PUT` | `/api/v1/admin/doctors/{doctorId:int}/schedule` | `AdminClinics` | Route: `doctorId`; inline `SetDoctorScheduleRequest` | `200` `{ message, schedule }`; `400`/`404` | Admin HTML | **⚠️ Keep** |
| `POST` | `/api/v1/admin/doctors/{doctorId:int}/time-off` | `AdminClinics` | Route: `doctorId`; inline `AddDoctorTimeOffRequest` | `200` `{ message, timeOff }`; `400`/`404` | Admin HTML | **⚠️ Keep** |
| `DELETE` | `/api/v1/admin/doctors/{doctorId:int}/time-off/{timeOffId:int}` | `AdminClinics` | Route: `doctorId`, `timeOffId` | `200` `{ message, timeOffId }`; `404` | Admin HTML | **⚠️ Keep** |
| `GET` | `/api/v1/admin/users` | `SuperAdmin` | Query: `search?`, `page=1`, `pageSize=100` | `200` `List<PatientAdminSummaryDto>` | Admin HTML | **⚠️ Keep** |
| `POST` | `/api/v1/admin/users/block` | `SuperAdmin` | `BlockPatientRequest` | `200` `{ message, phone }`; `400` | Admin HTML | **⚠️ Keep** |
| `DELETE` | `/api/v1/admin/users/block/{phone}` | `SuperAdmin` | Route: `phone` | `200` `{ message, phone }` | Admin HTML | **⚠️ Keep** |
| `GET` | `/api/v1/admin/appointments` | `SuperAdmin` | Query: `clinicId?`, `status?`, `search?`, `page=1`, `pageSize=200` | `200` `List<AdminAppointmentItemDto>` | Admin HTML | **⚠️ Keep** |
| `PATCH` | `/api/v1/admin/appointments/{id:int}/status` | `SuperAdmin` | Route: `id`; `AdminChangeAppointmentStatusRequest` | `200` `{ message, id, status }`; `4xx` | Admin HTML | **⚠️ Keep** |
| `GET` | `/api/v1/admin/webhook-logs` | `SuperAdmin` | Query: `failedOnly?` | `200` `List<AdminWebhookLogDto>` (top 100) | Admin HTML | **⚠️ Keep** |
| `POST` | `/api/v1/admin/webhook-logs/{id:int}/retry` | `SuperAdmin` | Route: `id` | `200` `{ message }`; `404` | Admin HTML | **⚠️ Keep** |
| `GET` | `/api/v1/admin/admins` | `SuperAdmin` | None | `200` list of SuperAdmin accounts (without hashes/secrets) | Admin HTML | **⚠️ Keep** |
| `POST` | `/api/v1/admin/admins` | `SuperAdmin` | `CreateSuperAdminAccountRequest` | `200` created account; `400`/`409` | Admin HTML | **⚠️ Keep** |
| `PATCH` | `/api/v1/admin/admins/{id:int}/status` | `SuperAdmin` | Route: `id`; `ToggleSuperAdminStatusRequest?` | `200` `{ id, username, isActive }`; `400`/`404` | Admin HTML | **⚠️ Keep** |
| `POST` | `/api/v1/admin/sessions/{sessionId:guid}/revoke` | `SuperAdmin` | Route: `sessionId` | `200` `{ message, sessionId }`; `404` | Unused | Optional |
| `POST` | `/api/v1/admin/clinic-users/{userId:int}/revoke-sessions` | `SuperAdmin` | Route: `userId` | `200` `{ message, userId, revokedCount }` | Admin HTML | **⚠️ Keep** |
| `GET` | `/api/v1/admin/audit-logs` | `SuperAdmin` | Query: `action?`, `actorType?`, `clinicId?`, `result?`, `fromUtc?`, `toUtc?`, `page=1`, `pageSize=50` | `200` `{ totalCount, page, pageSize, items[] }` | Admin HTML | **⚠️ Keep** |
| `GET` | `/api/v1/admin/outbox` | `SuperAdmin` | Query: `status?`, `eventType?`, `page=1`, `pageSize=50` | `200` `{ totalCount, page, pageSize, metrics, items[] }` | Admin HTML | **⚠️ Keep** |
| `POST` | `/api/v1/admin/outbox/{id:long}/retry` | `SuperAdmin` | Route: `id` | `200` `{ message, id }`; `404`/`503` | Admin HTML | **⚠️ Keep** |
| `GET` | `/api/v1/admin/notifications/providers` | `SuperAdmin` | None | `200` `{ providers: NotificationProviderStatusDto[] }` | Admin HTML | **⚠️ Keep** |

### 4.7 External Clinic Integrations & Debug Mock (`ClinicIntegrationController` & `MockClinicReceiverController`)

| Method | Path | Auth / Policy | Rate Limit | Request Params / Body DTO | Response Format / Status Codes | Client(s) | Compat |
|---|---|---|---|---|---|---|---|
| `GET` | `/api/v1/integration/profile` | `[AllowAnonymous]` + `X-API-Key` | `admin-api` | Header: `X-API-Key` | `200` clinic integration profile; `401` | Webhook/Ext | **⚠️ Keep** |
| `PUT` | `/api/v1/integration/webhook` | `[AllowAnonymous]` + `X-API-Key` | `admin-api` | Header: `X-API-Key`; `ClinicWebhookConfigRequest` | `200` `{ message, webhookUrl }`; `400`/`401` | Webhook/Ext | **⚠️ Keep** |
| `POST` | `/api/v1/integration/rotate-secret` | `[AllowAnonymous]` + `X-API-Key` | `admin-api` | Header: `X-API-Key` | `200` `{ message, webhookSecret }`; `401` | Webhook/Ext | **⚠️ Keep** |
| `POST` | `/api/v1/integration/rotate-api-key` | `[AllowAnonymous]` + `X-API-Key` | `admin-api` | Header: `X-API-Key` | `200` `{ message, apiKey }`; `401` | Webhook/Ext | **⚠️ Keep** |
| `GET` | `/api/v1/integration/appointments` | `[AllowAnonymous]` + `X-API-Key` | `admin-api` | Header: `X-API-Key`; Query: `date?` | `200` up to 500 clinic appointments; `401` | Webhook/Ext | **⚠️ Keep** |
| `PATCH` | `/api/v1/integration/appointments/{bookingReference}/status` | `[AllowAnonymous]` + `X-API-Key` | `admin-api` | Header: `X-API-Key`; Route: `bookingReference`; `ExternalAppointmentStatusUpdateRequest` | `200` `{ message, bookingReference, status, externalClinicAppointmentId }`; `401`/`404`/`4xx` | Webhook/Ext | **⚠️ Keep** |
| `GET` | `/api/v1/integration/webhook-logs` | `[AllowAnonymous]` + `X-API-Key` | `admin-api` | Header: `X-API-Key` | `200` last 50 `WebhookDeliveryLog` rows; `401` | Webhook/Ext | **⚠️ Keep** |
| `POST` | `/api/v1/integration/webhook-logs/{logId:int}/retry` | `[AllowAnonymous]` + `X-API-Key` | `admin-api` | Header: `X-API-Key`; Route: `logId` | `200` `{ message }`; `401`/`404` | Webhook/Ext | **⚠️ Keep** |
| `POST` | `/api/v1/mock-clinic/webhook` (`#if DEBUG`) | Inherits `FallbackPolicy` (`[Authorize]`) + `IsDevelopment()` | Global | Raw JSON + `X-Mawaidi-*` headers | `200` `{ received, signatureVerified, ... }`; `401`/`404` | Mock only | Safe to move to test project |

---

## 5. Core Services & Business Logic

### 5.1 Booking Engine

#### `SlotEngineService` (`ISlotEngineService`)
- **Blocking Rule (`IsSlotBlockingStatus`)**: Every `AppointmentStatus` *except* `CancelledByPatient`, `CancelledByClinic`, and `RejectedByClinic`. (`Completed` and `NoShow` still block overlapping times.)
- **Overlap Formula (`IntervalsOverlap`)**: `startA < endB && endA > startB`.
- **Slot Generation (`GetSlotsForDoctorAsync`)**:
  - Verifies active `Doctor` and active `Clinic` (`AsNoTracking`).
  - Checks `DoctorSchedule` for `date.DayOfWeek` (`IsWorkingDay == true`, `EndTime > StartTime`).
  - Queries `DoctorTimeOffs` for `(doctorId, date)`; any leave where `StartTime == null || EndTime == null` clears the day. (Note: no clinic-wide holiday entity exists.)
  - Computes `slotLength = clamp(durationMinutesOverride ?? doctor.SlotDurationMinutes, 10..240)` and `gridStep = clamp(doctor.SlotDurationMinutes, 10..240)`.
  - Walks `cursor` from `schedule.StartTime` to `schedule.EndTime - slotLength`, jumping over `BreakStart..BreakEnd` and marking `IsAvailable = !isPast && !hasTimeOff && !isBooked` against `JordanTimeService`.
- **Slot Validation (`ValidateSlotForBookingAsync`)**: Validates time bounds (`INVALID_TIME_RANGE`, 400), active doctor/clinic (`404`), non-past Jordan wall-clock time (`SLOT_IN_THE_PAST`, 422), working day & bounds (`OUTSIDE_DOCTOR_SCHEDULE` / `OUTSIDE_WORKING_HOURS`, 409), break conflict (`SLOT_IN_BREAK`, 409), schedule grid alignment (`INVALID_SLOT_ALIGNMENT`, 400 when `requireScheduleGridAlignment == true`), leaves (`DOCTOR_ON_LEAVE`, 409), and overlapping appointments (`SLOT_ALREADY_BOOKED`, 409).

#### `BookingTransactionService` (`IBookingTransactionService`)
- **Temporary Reservations**: Not used; bookings materialize immediately as `Pending` or `Confirmed`.
- **SQL Server Concurrency & Locking (`AcquireBookingLocksAsync`)**:
  - Wraps writes in EF `CreateExecutionStrategy().ExecuteAsync(...)`, clears `ChangeTracker`, and opens `BeginTransactionAsync(IsolationLevel.ReadCommitted)`.
  - On SQL Server, acquires deterministic transaction-scoped `sp_getapplock` (`Exclusive`, `Transaction`, `10000ms` timeout) in strict hierarchy to eliminate deadlocks:
    1. `mawaidi:clinic:{clinicId}:date:{date:yyyy-MM-dd}`
    2. `mawaidi:doctor:{doctorId}:date:{date:yyyy-MM-dd}`
    3. `mawaidi:appt:{appointmentId}`
  - Backed by `Appointment.RowVersion` optimistic concurrency (`DbUpdateConcurrencyException` -> `409 CONCURRENCY_CONFLICT`).
- **Patient Booking (`CreatePatientBookingAsync`)**:
  - Normalizes Jordan phone (`07[789]\d{7}`).
  - **Idempotency**: Checks `(ClinicId, PatientPhone, IdempotencyKey)` before and inside the lock (enforced by filtered unique index `UX_Appointments_Clinic_Phone_IdempotencyKey`). Conflicting payloads return `409 IDEMPOTENCY_KEY_CONFLICT`; identical replays return HTTP `200` (notes redacted if caller is unauthenticated).
  - Enforces `BlockedPatients` (`IgnoreQueryFilters()`, global `ClinicId == null` or clinic-scoped) -> `400 PATIENT_PHONE_BLOCKED`.
  - Enforces max `10` future active bookings per `(ClinicId, PatientPhone)` -> `429 ACTIVE_BOOKING_LIMIT_REACHED`.
  - Derives slot duration **server-side** from `ClinicTreatments.DurationMinutes ?? doctor.SlotDurationMinutes` (ignoring client `DurationMinutes`).
  - Checks same-patient overlapping booking (`409 DUPLICATE_PATIENT_BOOKING`) and `Clinic.MaxPatientsPerHour` (`409 CLINIC_HOURLY_CAPACITY_EXCEEDED`).
  - Generates `BookingReference` (`MWD-{yyMMdd}-{6 digits}`, fallback 8-char hex), persists `Appointment` + initial `AppointmentStatusHistory` + `PatientNotification` + `OutboxMessage` (`AppointmentCreated`, `idempotencyKey: booking:{id}:created`) in one transaction.
  - Post-commit: logs `AppointmentBooked` via `IAuditLogService` and pushes `WebhookJob` to `IWebhookQueue`.
- **Clinic Manual Booking (`CreateManualClinicBookingAsync`)**: Sets `Confirmed` immediately, allows optional non-grid-aligned `DurationMinutes` (10–240) and in-progress slots, enqueues Outbox `AppointmentCreated` (does not create `PatientNotification` or push to `IWebhookQueue`).
- **Reschedule, Transitions & Check-In**: `RescheduleByPatientAsync` (grid-aligned; promotes clinic-proposed slot acceptance to `Confirmed`), `RescheduleByClinicAsync` (non-grid-aligned, sets `Confirmed`), `TransitionStatusAsync` (updates proposals, enforces slot validation on SuperAdmin reactivations), and `CheckInAsync` (appends `"PatientCheckedIn"` history entry, rejects duplicate check-in with `409`).

#### `BookingLifecycleService` (`IBookingLifecycleService`)
Defines 9 `AppointmentStatus` states:
- **Non-terminal**: `Pending (0)`, `Confirmed (1)`, `SyncedWithClinic (2)`, `RescheduleProposed (8)`
- **Terminal**: `Completed (3)`, `CancelledByPatient (4)`, `CancelledByClinic (5)`, `NoShow (6)`, `RejectedByClinic (7)`

Transition rules by `StatusActorRole` (`CanTransition`):
- Self-transitions (`current == target`) are rejected globally (`BookingTransactionService` explicitly handles updating an existing `RescheduleProposed` proposal).
- `SuperAdmin`: any `current != target` except transitioning away from `Completed` is blocked.
- `Patient`: `{Pending, Confirmed, SyncedWithClinic} -> CancelledByPatient`; `RescheduleProposed -> {CancelledByPatient, Confirmed}`.
- `ClinicAdmin`: `{Pending, RescheduleProposed} -> Confirmed`; `Pending -> RejectedByClinic`; `{Pending, Confirmed, SyncedWithClinic, RescheduleProposed} -> {RescheduleProposed, CancelledByClinic}`; `{Confirmed, SyncedWithClinic} -> {Completed, NoShow}`; `{Pending, Confirmed} -> SyncedWithClinic`.
- `ExternalClinic`: same as `ClinicAdmin` except cannot set `RescheduleProposed`.

### 5.2 Security Services

- **`PasswordSecurityService`**: BCrypt work factor `12` (`VerifyAndNeedsRehash` transparently upgrades older BCrypt cost factors on login; **no legacy SHA fallback**). Enforces `8..128` chars containing at least one Latin/Arabic letter and one digit, no control characters. Lockout policy: `5` failed logins -> `15 min` lockout (`423 Locked`).
- **`TokenAndSessionService`**:
  - Issues JWTs (`sub`, `jti`, `iat`, `sid`, `actorType`, plus role-specific claims `clinicId`/`clinicUserId` or `patientId`/`patientPhone` or `superAdminId`).
  - Generates 32-byte URL-safe random refresh tokens stored strictly as lowercase SHA-256 hex in `AuthRefreshTokens` and `AuthSessions.CurrentTokenHash`.
  - `RefreshSessionAsync` locks `mawaidi:session:{sessionId:N}` via `sp_getapplock`. If a previously used or revoked refresh token is presented (`UsedAtUtc != null || RevokedAtUtc != null`), marks the entire `AuthSession` `Compromised`, revokes all tokens in the family, writes a `RefreshTokenReuseDetected` audit log, and returns `401 REFRESH_TOKEN_REUSED`.
- **`AuditLogService`**: Buffers (`EnqueueAuditEntry`) or immediately saves (`LogAsync`) entries to `AuditLogs`, safely extracting validated `X-Correlation-ID` headers and recursively replacing JSON keys matching `password`, `token`, `secret`, `apikey`, `api_key`, `authorization`, `cookie`, `hash`, or `mfa` with `"***REDACTED***"`.
- **`UrlSecurityValidator`**: Validates outbound webhook URLs (`https` only outside Development localhost), Google Maps URLs (`maps.google.com`, `google.com/maps`, `maps.app.goo.gl`, `goo.gl/maps`), and `/uploads/...` or public `https` photo URLs. Provides `SocketsHttpHandler` (`AllowAutoRedirect = false`, `ConnectCallback`) that performs connect-time DNS resolution and blocks loopback, RFC1918 private, CGNAT, link-local/IMDS (`169.254/16`), multicast, and IPv6 ULA ranges to defeat DNS rebinding / SSRF.
- **`PhoneNormalizer` & `JordanTimeService`**: Normalizes `+962`/`00962`/`962` numbers to `07...` and resolves `Asia/Amman` / `Jordan Standard Time` wall-clock dates cleanly.

### 5.3 Background Processing, Outbox & Notifications

- **`OutboxService` & `OutboxProcessorWorker`**:
  - Polls every `5s` (`Outbox:PollIntervalSeconds`, batch `20`). Recovers stale `Processing` rows whose lease (`NextRetryAt <= utcNow`) expired on startup and every 6th cycle.
  - On SQL Server, `ClaimPendingBatchAsync` acquires `sp_getapplock('mawaidi:outbox:claim')` and executes `UPDATE ... OUTPUT INSERTED.Id` over `SELECT TOP (@batchSize) ... WITH (ROWLOCK, READPAST)` to avoid multi-worker race conditions.
  - On error, retries up to `MaxRetries` (`5`) with clamped exponential backoff (`BaseRetryDelaySeconds * 2^(retry-1)`, `30s..1800s`) before transitioning to `OutboxStatus.Failed`.
- **`AppointmentReminderWorker`**: Polls every `60s` (`Asia/Amman`), scans upcoming `Confirmed`/`SyncedWithClinic` bookings matching configured `LeadMinutes` (`[1440, 120]`, tolerance `15m`), and queues idempotent `AppointmentReminder` Outbox messages keyed by `reminder:{apptId}:{yyyyMMdd}:{hhmm}:{leadMinutes}`.
- **`NotificationProviders` (`NotificationChannelRouter`)**: Implements real adapters for FCM HTTP v1, generic bearer SMS HTTP endpoint, Meta WhatsApp Cloud API (`v20.0`), and `System.Net.Mail.SmtpClient`. Each returns `SkippedUnconfigured` when disabled/missing credentials, or throws on transport failure to trigger Outbox retry.
- **`WebhookDispatcherService` & `InMemoryWebhookQueue`**:
  - `WebhookDispatcherService` re-validates SSRF rules, signs JSON payloads with HMAC-SHA256 (`X-Mawaidi-Signature-256`), retries **3 times inline** (`attempt * 2s`), captures `externalAppointmentId` (auto-promoting `Confirmed -> SyncedWithClinic`), and logs `WebhookDeliveryLog`.
  - **Known Issue**: `BookingTransactionService` writes to `OutboxMessages` *and* enqueues to `InMemoryWebhookQueue` (`Channel<WebhookJob>(2000)`), but `WebhookBackgroundWorker` is not registered in `Program.cs` (see Section 7).

---

## 6. Database Schema & Migrations (`AppDbContext`)

### 6.1 Table Catalog (21 SQL Server Tables)

| Table | Entity | PK | Foreign Keys (`DeleteBehavior`) | Unique Constraints / Filtered Indexes |
|---|---|---|---|---|
| `CityAreas` | `CityArea` | `Id` | — | `UX_CityAreas_GovernorateAr_AreaAr` (`GovernorateAr`, `AreaAr`) |
| `Specialties` | `Specialty` | `Id` | — | — |
| `Clinics` | `Clinic` | `Id` | `CityAreaId -> CityAreas` (`Restrict`) | `IX_Clinics_ClinicCode`, `IX_Clinics_ApiKey`, **Filtered:** `UX_Clinics_ApiKeyHash` (`ApiKeyHash IS NOT NULL`) |
| `Doctors` | `Doctor` | `Id` | `ClinicId -> Clinics` (`Cascade`), `SpecialtyId -> Specialties` (`Restrict`) | — |
| `DoctorSchedules` | `DoctorSchedule` | `Id` | `DoctorId -> Doctors` (`Cascade`) | `UX_DoctorSchedules_DoctorId_DayOfWeek` (`DoctorId`, `DayOfWeek`) |
| `DoctorTimeOffs` | `DoctorTimeOff` | `Id` | `DoctorId -> Doctors` (`Cascade`) | — |
| `Appointments` | `Appointment` | `Id` (+ `RowVersion`) | `ClinicId -> Clinics` (`Restrict`), `DoctorId -> Doctors` (`Restrict`), `PatientAccountId -> PatientAccounts` (`Restrict`) | `UX_Appointments_BookingReference`, **Filtered:** `UX_Appointments_Clinic_Phone_IdempotencyKey` (`ClinicId`, `PatientPhone`, `IdempotencyKey` where `IdempotencyKey IS NOT NULL`) |
| `AppointmentStatusHistories` | `AppointmentStatusHistory` | `Id` | `AppointmentId -> Appointments` (`Cascade`) | — |
| `BlockedPatients` | `BlockedPatient` | `Id` | `ClinicId -> Clinics` (`Cascade`, nullable) | **Filtered:** `UX_BlockedPatients_ClinicId_PatientPhone` (`ClinicId IS NOT NULL`) |
| `WebhookDeliveryLogs` | `WebhookDeliveryLog` | `Id` | `ClinicId -> Clinics` (`Restrict`), `AppointmentId -> Appointments` (`Cascade`) | — |
| `PatientAccounts` | `PatientAccount` | `Id` | — | `UX_PatientAccounts_Phone` (`Phone`) |
| `PatientFavorites` | `PatientFavorite` | `Id` | `ClinicId -> Clinics` (`Cascade`) | `UX_PatientFavorites_PatientPhone_ClinicId` (`PatientPhone`, `ClinicId`) |
| `PatientNotifications` | `PatientNotification` | `Id` | None (nullable `AppointmentId` indexed without FK) | — |
| `ClinicUsers` | `ClinicUser` | `Id` | `ClinicId -> Clinics` (`Cascade`) | `UX_ClinicUsers_UsernameOrEmail` (`UsernameOrEmail`) |
| `ClinicReviews` | `ClinicReview` | `Id` | `ClinicId -> Clinics` (`Cascade`), `DoctorId -> Doctors` (`NoAction`) | — |
| `ClinicTreatments` | `ClinicTreatment` | `Id` | `ClinicId -> Clinics` (`Cascade`) | — |
| `SuperAdminAccounts` | `SuperAdminAccount` | `Id` | — | `UX_SuperAdminAccounts_Username` (`Username`) |
| `AuthSessions` | `AuthSession` | `Id` (`Guid`) | None | — (Non-unique indexes on `Actor/Status`, `CurrentTokenHash`, `ExpiresAtUtc`) |
| `AuthRefreshTokens` | `AuthRefreshToken` | `Id` (`Guid`) | `SessionId -> AuthSessions` (`Cascade`) | `UX_AuthRefreshTokens_TokenHash` (`TokenHash`) |
| `AuditLogs` | `AuditLog` | `Id` (`bigint`) | None | — |
| `OutboxMessages` | `OutboxMessage` | `Id` (`bigint`) | None | `UX_OutboxMessages_IdempotencyKey` (`IdempotencyKey`) |

### 6.2 Multi-Tenant Global Query Filters (`AppDbContext`)

When `ITenantContext.ScopedClinicId` is populated (i.e., authenticated `ClinicUser`), EF Core automatically restricts queries on **10 entities**:
- Direct `ClinicId == CurrentClinicTenantId`: `Doctor`, `Appointment`, `ClinicUser`, `ClinicTreatment`, `ClinicReview`, `WebhookDeliveryLog`, `BlockedPatient`
- Navigation-based: `DoctorSchedule` (`Doctor.ClinicId`), `DoctorTimeOff` (`Doctor.ClinicId`), `AppointmentStatusHistory` (`Appointment.ClinicId`)

*(Note: When `Patient`, `SuperAdmin`, or anonymous requests execute, `ScopedClinicId` is `null` and filters pass through. Explicit `.IgnoreQueryFilters()` is used in login lookups and global `BlockedPatients` checks.)*

### 6.3 Migration History (6 Migrations)

1. `20261206214338_InitialSqlServer`: Created initial 16 core tables, FKs, and indexes.
2. `20261207004458_Phase2BookingConcurrencyAndLifecycle`: Added `AppointmentStatusHistories.Source` and `Appointments.RowVersion`.
3. `20261207020309_Phase3SecurityAuthRbacAndAudit`: Added nullable clinic scope to `BlockedPatients`, lockout/password columns on `PatientAccounts` and `ClinicUsers`, and tables `AuditLogs`, `AuthSessions`, `SuperAdminAccounts`, `AuthRefreshTokens`.
4. `20261207025745_Phase4OutboxAndNotificationProviders`: Added `Appointments.IdempotencyKey` + filtered unique index and `OutboxMessages` table.
5. `20261207052952_Phase5AccountDeletionAndDeviceToken`: Added `PatientAccounts.FcmDeviceToken`.
6. `20261212140609_SecurityHardeningPhase6`: Added `Clinics.ApiKeyHash` + filtered unique index and `Appointments.PatientAccountId` FK (`Restrict`).

---

## 7. Code Smells & Refactoring Guide for the Next Developer

### 7.1 Critical & Architectural Issues

1. **Unregistered `WebhookBackgroundWorker` + Bounded Channel Deadlock Risk (`WebhookQueueService.cs` + `BookingTransactionService.cs` + `Program.cs`)**
   - `Program.cs` registers `IWebhookQueue` (`Channel<WebhookJob>(2000)` with `BoundedChannelFullMode.Wait`), **never registers `WebhookBackgroundWorker`**, and `BookingTransactionService` writes to **both** `OutboxMessages` and `_webhookQueue.EnqueueAsync(...)`. After 2,000 bookings in one process lifetime, `EnqueueAsync` would block HTTP booking requests indefinitely; conversely, registering the worker without removing `_webhookQueue` calls would trigger duplicate webhook deliveries. **Fix:** Remove `IWebhookQueue` / `WebhookQueueService.cs` and rely solely on `OutboxService` (`RetryWebhookLog` in `SuperAdminController` should also use `IOutboxService`, matching `ClinicIntegrationController`).
2. **God / Fat Controllers & Services**
   - `ClinicPortalController.cs` (**1,670 lines**, 34 endpoints), `BookingTransactionService.cs` (**1,301 lines**), `PatientBookingController.cs` (**1,025 lines**, 18 endpoints), `TokenAndSessionService.cs` (**833 lines**), and `SuperAdminController.cs` (**788 lines**, 22 endpoints) concentrate authorization, validation, queries, DTO projections, file I/O, and orchestration.
3. **Cross-Controller & Startup Tight Coupling**
   - `Program.cs:431` instantiates `new ClinicAuthController(...)` directly to invoke `EnsureSuperAdminBootstrappedIfEmptyAsync`.
   - `ClinicPortalController.Login` calls `ClinicAuthController.AuthenticateClinicUserAsync`.
   - `ClinicPortalController`, `PatientAuthAndPortalController`, `SuperAdminController`, and `BookingTransactionService` call `internal static` helpers on `PatientBookingController` (`MapStatusAr`, `ToClinicSummaryDto`).
4. **Synchronous Retry Delays Inside Sequential Outbox Worker (`WebhookDispatcherService.cs` + `OutboxProcessorWorker.cs`)**
   - `WebhookDispatcherService` runs `Task.Delay(attempt * 2s)` up to 3 times inline while `OutboxProcessorWorker` processes batch items sequentially inside a single 60s `Processing` lease. Failing webhooks burn lease time and delay other tenants' notifications. Similarly, `NotificationChannelRouter` runs all 4 channels inside one Outbox item, meaning an SMTP failure causes FCM/SMS/WhatsApp to re-execute on Outbox retry.
5. **Side-Effecting HTTP `GET` (`PatientAuthAndPortalController.GetNotifications`)**
   - `GET /api/v1/patient/notifications` inserts `AppointmentReminder` rows into `PatientNotifications` during a read operation, overlapping with `AppointmentReminderWorker`.
6. **In-Memory Query Pagination & Cross-Tenant Scans**
   - `ClinicPortalController.GetClinicNotificationEvents` loads the latest 200 `OutboxMessages` globally into memory and filters by clinic booking references in C#.
   - `SuperAdminController.GetPatients` loads all matching `Appointments` and `BlockedPatients` into memory before grouping by phone and paginating.
   - `PatientBookingController.GetClinics` loads matching clinics into memory to evaluate `IsOpenNow` before paginating.
7. **Duplicate Routes, Split Admin Prefix & Unused Code**
   - `POST /api/v1/auth/clinic-login` duplicates `POST /api/v1/portal/login`; legacy `ClinicLoginRequest`/`ClinicLoginResponse` in `ClinicDtos.cs` are unreferenced.
   - `POST /api/v1/auth/refresh` and `POST /api/v1/patient/auth/refresh` duplicate refresh logic with slightly different payloads.
   - `AdminClinicsController` and `SuperAdminController` split `[Route("api/v1/admin")]`, with inline DTOs inside `AdminClinicsController.cs`.
   - `ClinicIntegrationController` applies `MawaidiRateLimitPolicies.AdminApi` (which keys on `superAdminId` claim) instead of a dedicated `clinicId` / API-key rate-limit policy.
   - `MockClinicReceiverController` (`#if DEBUG`) sits inside the production API project and inherits `FallbackPolicy` (`[Authorize]`).
8. **Schema & Repository Clutter**
   - `Clinic.PasswordHash` goes stale after `AuthSessionController.ChangePassword` updates `ClinicUser.PasswordHash`.
   - `SuperAdminAccount.MfaSecretProtected` is unused; `OutboxMessage.NextRetryAt` is overloaded for retry time (`Pending`) and worker lease expiration (`Processing`).
   - Legacy Python `backend/`, React `frontend/`, `.tools/`, `backups/`, `mawaidi.db`, `Migrations/InitialSqlServer.sql`, and Python `start.ps1`/`start.sh`/`.env.example` pollute `MawaidiClinics.Api/`.

---

### 7.2 Safe Step-by-Step Refactoring Plan

Execute one small, test-verified step at a time while keeping every `⚠️ Keep` endpoint path and JSON schema intact:

1. **Step 1 — Establish Green Baseline & Isolate Non-.NET Clutter**
   - Run `dotnet test` to verify all 26 SQL Server tests pass before touching code.
   - Archive or relocate legacy `backend/`, `frontend/`, `start.ps1`, `start.sh`, and `.env.example` outside `MawaidiClinics.Api/` (preserve `mawaidi_clinics.db` until `SqlServerMigrationAndIntegrationTests` is decoupled or uses an explicit test fixture path). Move `MockClinicReceiverController.cs` into a test/dev helper project.
2. **Step 2 — Eliminate `InMemoryWebhookQueue` Deadlock & Unify Outbox Dispatch**
   - Update `SuperAdminController.RetryWebhookLog` to dispatch via `IOutboxService` (passing the original `log.EventType`).
   - Remove post-commit `_webhookQueue.EnqueueAsync(...)` calls from `BookingTransactionService` and delete `WebhookQueueService.cs`.
   - Reduce `WebhookDispatcherService` inline retries to 1 attempt (let `OutboxProcessorWorker` handle retries/backoff cleanly) or extract per-channel Outbox fan-out so an Email failure does not re-send SMS/WhatsApp.
3. **Step 3 — Extract Cross-Controller & Startup Helpers into Proper Application Services**
   - Move `EnsureSuperAdminBootstrappedIfEmptyAsync` into a dedicated `ISuperAdminBootstrapService` (stop instantiating `ClinicAuthController` in `Program.cs`).
   - Move `ClinicAuthController.AuthenticateClinicUserAsync` into an `IClinicAuthService` shared by `/portal/login` and `/auth/clinic-login`.
   - Move `PatientBookingController.MapStatusAr` and `ToClinicSummaryDto` into dedicated mapper/domain helper classes (`AppointmentMappers`, `ClinicMappers`).
   - Replace direct `DateTime.UtcNow` in `PatientNotificationService` and `WebhookDispatcherService` with `IJordanTimeProvider.UtcNow`, and unify phone validation via `PhoneNormalizer`.
4. **Step 4 — Split Fat Controllers & Fat Services by Feature**
   - Decompose `ClinicPortalController` into focused controllers keeping exact `[Route("api/v1/portal/...")]` paths: `PortalAuthController`, `PortalDashboardController`, `PortalDoctorsController` (delegating photo storage to an `IMediaStorageService`), `PortalStaffController`, `PortalAppointmentsController`, `PortalSettingsController`.
   - Split `PatientBookingController` into `PublicCatalogController` (`locations`, `specialties`, `clinics`, `doctors`, `slots`), `PatientAppointmentsController`, and `ReviewsController`.
   - Split `BookingTransactionService` into `CreateBookingHandler`, `BookingMutationHandler` (reschedule/cancel/status/check-in), and `BookingLockCoordinator`.
   - Move `AdminClinicsController` DTOs into `DTOs/` and merge into cohesive Admin sub-controllers (`AdminClinicsController`, `AdminDoctorsController`, `AdminSecurityController`, `AdminOperationsController`).
5. **Step 5 — Optimize SQL Queries & Stop Side-Effecting GETs**
   - Remove the DB write inside `GET /api/v1/patient/notifications`; rely exclusively on `AppointmentReminderWorker` + `OutboxService`.
   - Add a `ClinicId` column or JSON/indexed filter on `OutboxMessages` so `GetClinicNotificationEvents` filters in SQL instead of reading 200 global rows in memory.
   - Push pagination/aggregation for `SuperAdminController.GetPatients` into SQL (`GroupBy` / projection before `Skip`/`Take`).
   - Introduce a dedicated `IntegrationApiKey` rate-limit policy partitioned by clinic ID / API key hash for `ClinicIntegrationController`.
6. **Step 6 — Schema Hygiene (New EF Core Migration)**
   - Stop storing/reading stale `Clinic.PasswordHash` once all clinics authenticate exclusively via `ClinicUsers`.
   - Split `OutboxMessage.ProcessingLeaseUntilUtc` from `NextRetryAt`, add missing FKs/indexes (`PatientNotifications.AppointmentId`, `ClinicReviews.PatientAccountId`), and implement/remove `MfaSecretProtected`.

---

### 7.3 How to Build, Configure & Run Tests

#### Prerequisites
- `.NET 8 SDK`
- Local SQL Server (default test target: `.\SQLEXPRESS` with Windows Authentication, or any reachable SQL Server 2019/2022 instance)

#### 1. Configure Secrets (Do Not Commit Secrets)
From `C:\Users\haror\OneDrive\Desktop\Mawaidi\MawaidiClinics.Api`:
```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=.\SQLEXPRESS;Database=MawaidiDB;Trusted_Connection=True;MultipleActiveResultSets=True;TrustServerCertificate=True;"
dotnet user-secrets set "Jwt:Key" "<your-32+-byte-random-secret>"
dotnet user-secrets set "SuperAdmin:Username" "admin"
dotnet user-secrets set "SuperAdmin:Password" "<strong-admin-password>"
```

#### 2. Build the Solution
From `C:\Users\haror\OneDrive\Desktop\Mawaidi`:
```powershell
dotnet restore Mawaidi.sln
dotnet build Mawaidi.sln --no-restore
```

#### 3. Run the Test Suite (`MawaidiClinics.Tests`)
All 4 test classes belong to `[Collection("SqlServerDatabase")]` (`DisableParallelization = true`) and reset `MawaidiDB_Test` per test.
```powershell
# Optional override if not using .\SQLEXPRESS:
# $env:MAWAIDI_TEST_SQLSERVER_CONNECTION = "Server=localhost,1433;Database=MawaidiDB_Test;User Id=sa;Password=<pwd>;TrustServerCertificate=True;"

dotnet test MawaidiClinics.Tests\MawaidiClinics.Tests.csproj --no-build --verbosity normal
```
**Expected baseline (`26` tests total):**
- `SqlServerMigrationAndIntegrationTests`: 5 tests
- `BookingConcurrencyAndLifecycleTests`: 6 tests
- `SecurityAuthRbacAndMultiTenantTests`: 8 tests
- `OutboxRemindersAndRegressionTests`: 7 tests

#### 4. Run the API Locally
From `C:\Users\haror\OneDrive\Desktop\Mawaidi\MawaidiClinics.Api`:
```powershell
dotnet run --launch-profile http
```
- Swagger UI: `http://localhost:5190/swagger` (Development only)
- Health Check: `GET http://localhost:5190/api/v1/health/db`
- Clinic Portal: `http://localhost:5190/clinic-portal.html`
- Super Admin Console: `http://localhost:5190/super-admin.html`
