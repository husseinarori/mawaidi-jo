# TECHNICAL AUDIT — Mawaidi (مواعيدي الأردن) Phase 1: Migration to Microsoft SQL Server

**Audit Date:** 2026-12-07  
**Workspace Root:** `C:\Users\haror\OneDrive\Desktop\Mawaidi`  
**Scope:** Full technical & database audit prior to migrating `MawaidiClinics.Api` from SQLite to Microsoft SQL Server (`MawaidiDB`) while preserving all existing data, endpoints, and Flutter/Web UI behavior.

---

## 1. Current Solution & Architecture

| Component | Path | Technology & Versions | Role |
| :--- | :--- | :--- | :--- |
| **Primary Backend API** | `MawaidiClinics.Api/` | .NET 8.0 (`net8.0`), ASP.NET Core Web API, EF Core `8.0.11` (`Sqlite`), `JwtBearer 8.0.10`, `BCrypt.Net-Next 4.2.0`, `Swashbuckle.AspNetCore 6.6.2` | Active REST API (`/api/v1/*`), Clinic Portal, Super Admin, Patient Auth/Booking, Background Webhook Worker |
| **Web Admin & Clinic Portals** | `MawaidiClinics.Api/wwwroot/` | Static HTML/CSS/Vanilla JS (`clinic-portal.html`, `super-admin.html`, `clinic-portal-app.js`, `mawaidi-ui.js`) | Served directly from ASP.NET Core static files |
| **Mobile & Web Patient App** | `mawaidi_mobile_app/` | Flutter `3.24.5` (stable), Dart `3.5.4`, `http`, `shared_preferences`, `url_launcher`, `share_plus` | Patient discovery, booking, reviews, treatments, favorites, notifications (`ApiConfig.baseUrl` -> `http://localhost:5190/api/v1`) |
| **Legacy Prototype (Inactive)** | `MawaidiClinics.Api/backend/`, `frontend/` | Python FastAPI + Alembic (`mawaidi.db` 0 bytes), React 18 + Vite | Earlier prototype files left inside folder; not part of `MawaidiClinics.Api.csproj` |

### Safe Backup Created Before Any Changes
- Active SQLite file verified: `MawaidiClinics.Api/mawaidi_clinics.db` (`233,472` bytes, WAL mode with `-wal` and `-shm` files).
- Online SQLite snapshot created via `sqlite3.Connection.backup()`:
  `MawaidiClinics.Api/backups/mawaidi_clinics_pre_sqlserver_backup.db` (`233,472` bytes, consistent single-file snapshot with WAL merged).
- Original `mawaidi_clinics.db` is **retained unmodified**.

---

## 2. Current Database Schema & Inventory (`mawaidi_clinics.db`)

Verified row counts from live SQLite inspection:

| Table | Rows | Primary Key | Foreign Keys / Relationships | Current Indexes |
| :--- | ---: | :--- | :--- | :--- |
| `CityAreas` | 122 | `Id` (INT IDENTITY) | Referenced by `Clinics.CityAreaId` | PK only |
| `Specialties` | 4 | `Id` (INT IDENTITY) | Referenced by `Doctors.SpecialtyId` | PK only |
| `Clinics` | 5 | `Id` (INT IDENTITY) | `CityAreaId -> CityAreas.Id` | `UQ(ClinicCode)`, `UQ(ApiKey)` |
| `ClinicUsers` | 12 | `Id` (INT IDENTITY) | `ClinicId -> Clinics.Id` | `UQ(UsernameOrEmail)`, `(ClinicId, IsActive)` |
| `Doctors` | 10 | `Id` (INT IDENTITY) | `ClinicId -> Clinics.Id`, `SpecialtyId -> Specialties.Id` | `IX(ClinicId)`, `IX(SpecialtyId)` (EF auto) |
| `DoctorSchedules` | 70 | `Id` (INT IDENTITY) | `DoctorId -> Doctors.Id` | `IX(DoctorId)` (EF auto) |
| `DoctorTimeOffs` | 1 | `Id` (INT IDENTITY) | `DoctorId -> Doctors.Id` | `(DoctorId, Date)` |
| `Appointments` | 27 | `Id` (INT IDENTITY) | `ClinicId -> Clinics.Id`, `DoctorId -> Doctors.Id` | `UQ(BookingReference)`, `(DoctorId, AppointmentDate, StartTime)` |
| `AppointmentStatusHistories` | 25 | `Id` (INT IDENTITY) | `AppointmentId -> Appointments.Id` | `(AppointmentId, ChangedAt)` |
| `BlockedPatients` | 0 | `Id` (INT IDENTITY) | None (phone-keyed) | `UQ(PatientPhone)` |
| `WebhookDeliveryLogs` | 22 | `Id` (INT IDENTITY) | `ClinicId -> Clinics.Id`, `AppointmentId -> Appointments.Id` | EF auto FK indexes |
| `PatientAccounts` | 2 | `Id` (INT IDENTITY) | Referenced loosely via phone/id | `UQ(Phone)` |
| `PatientFavorites` | 1 | `Id` (INT IDENTITY) | `ClinicId -> Clinics.Id` | `UQ(PatientPhone, ClinicId)` |
| `PatientNotifications` | 28 | `Id` (INT IDENTITY) | Loose `AppointmentId`, `BookingReference` | `(PatientPhone, IsRead, CreatedAt)` |
| `ClinicReviews` | 0 | `Id` (INT IDENTITY) | `ClinicId -> Clinics.Id`, `DoctorId -> Doctors.Id (nullable)` | `(ClinicId, CreatedAt)`, `(DoctorId, CreatedAt)` |
| `ClinicTreatments` | 0 | `Id` (INT IDENTITY) | `ClinicId -> Clinics.Id` | `(ClinicId, IsAvailable)` |

---

## 3. SQLite-Specific Issues & SQL Server Compatibility Risks

1. **Zero EF Core Migrations History (`Migrations/` missing):**
   - `Program.cs` uses `db.Database.EnsureCreatedAsync()` followed by manual raw SQLite DDL (`PRAGMA table_info(Doctors)`, `ALTER TABLE Doctors ADD COLUMN ...`, and `CREATE TABLE IF NOT EXISTS ... PRIMARY KEY AUTOINCREMENT` with SQLite `TEXT`/`INTEGER` affinity).
   - **Impact on SQL Server:** `PRAGMA`, `AUTOINCREMENT`, `INTEGER` for `BIT` booleans, and `TEXT` for `decimal`/`datetime2` will immediately throw T-SQL syntax/runtime errors against SQL Server.

2. **Multiple Cascade Paths (`Msg 1785` on SQL Server DDL):**
   - EF Core defaults non-nullable foreign keys to `DeleteBehavior.Cascade`. In the current entity graph:
     - `Clinics -> Appointments` (`Cascade`) **AND** `Clinics -> Doctors -> Appointments` (`Cascade`) creates multiple cascade paths.
     - `Clinics -> WebhookDeliveryLogs` (`Cascade`) **AND** `Clinics -> Appointments -> WebhookDeliveryLogs` (`Cascade`) creates multiple cascade paths.
     - `Clinics -> ClinicReviews` (`Cascade`) **AND** `Clinics -> Doctors -> ClinicReviews` (`SetNull` or `Cascade`) creates multiple cascade paths on SQL Server.
   - **Resolution Required:** Explicitly configure `IEntityTypeConfiguration<T>` delete behaviors (e.g., `DeleteBehavior.Restrict` / `DeleteBehavior.NoAction` on secondary/diamond edges such as `Appointment.Clinic`, `Appointment.Doctor`, `WebhookDeliveryLog.Clinic`, `ClinicReview.Doctor`).

3. **Data Types & Precision:**
   - `Doctor.ConsultationFeeJod` and `ClinicTreatment.PriceJod` use `[Column(TypeName = "decimal(10,2)")]`; reinforce `.HasPrecision(10, 2)` in Fluent configurations.
   - `Appointment.AppointmentDate`, `Appointment.ProposedDate`, `DoctorTimeOff.Date` use `DateOnly` (maps to SQL Server `date` in EF Core 8); `StartTime`, `EndTime`, `BreakStart`, `BreakEnd`, `ProposedStartTime` use `TimeSpan` (maps to SQL Server `time` / `time(7)`); audit fields `CreatedAt`, `UpdatedAt`, `BlockedAtUtc`, `SentAt`, `ChangedAt` use `DateTime` (maps to `datetime2`).
   - `WebhookDeliveryLog.PayloadJson` is unbounded `nvarchar(max)` (`[Required]`), and text fields have `MaxLength(...)` annotations that should be preserved in `IEntityTypeConfiguration<T>` classes.

4. **LINQ / Raw SQL / Query Optimization Issues:**
   - `SuperAdminController.GetPatients` (`Controllers/SuperAdminController.cs:254`): calls `await _db.Appointments.ToListAsync(ct)` without `AsNoTracking()`, pulling the entire `Appointments` table into memory and using `StringComparison.OrdinalIgnoreCase` client-side.
   - `ClinicPortalController.GetDashboard` (`Controllers/ClinicPortalController.cs:231`): loads every historical appointment for the clinic (`ToListAsync`) into memory to compute KPIs and trends.
   - `PatientBookingController.GetClinics` (`Controllers/PatientBookingController.cs:67`): multi-collection `Include(c => c.Doctors).ThenInclude(d => d.Schedules)` without `AsNoTracking()` or `AsSplitQuery()`, risking Cartesian explosion on SQL Server.
   - `PatientBookingController.GetByPhone`, `AdminClinicsController`, `SuperAdminController.GetAllAppointments`, `ClinicPortalController.GetAppointments`: missing `.AsNoTracking()` on read queries and optional pagination guards.
   - `ClinicAuthController` / `ClinicPortalController` use `.ToLower()` / `.ToUpper()` inside `.Where(...)` predicates which inhibit index seeks unless normalized or handled carefully.

5. **Missing Database Indexes Found During Audit:**
   - `Appointments`: missing `(ClinicId, AppointmentDate, StartTime)`, `(PatientPhone, AppointmentDate)`, `(ClinicId, Status, AppointmentDate)`, and `(CreatedAt)`.
   - `Doctors`: missing `(ClinicId, IsActive)` and `(SpecialtyId, IsActive)`.
   - `Clinics`: missing `(CityAreaId, IsActive)` and `(IsActive, Rating)`.
   - `DoctorSchedules`: missing unique index `(DoctorId, DayOfWeek)`.
   - `WebhookDeliveryLogs`: missing `(ClinicId, SentAt)` and `(IsSuccess, SentAt)`.
   - `ClinicReviews`: missing `(ClinicId, DoctorId, PatientPhone)` for fast review upserts.

6. **Secrets & Environment Configuration Risks:**
   - `MawaidiClinics.Api/appsettings.json` currently stores plain-text development values (`AdminApiKey`, `SuperAdmin:Password`, `Jwt:Key`) alongside SQLite `DefaultConnection`.
   - No separate `appsettings.Testing.json`, `appsettings.Production.json`, User Secrets ID, or Docker Compose SQL Server definition currently exist.

7. **Host Environment Check (Tools & SQL Server Availability):**
   - Verified on current host (`2026-12-07`):
     - `C:\Program Files\Microsoft SQL Server` -> Not installed (`False`)
     - `C:\Program Files (x86)\Microsoft SQL Server` -> Not installed (`False`)
     - `sqllocaldb`, `sqlcmd`, `docker`, `dotnet-ef` -> Not found in `PATH` (`dotnet tool list -g` empty)
     - `Microsoft.EntityFrameworkCore.SqlServer` -> Not yet cached in local NuGet store
   - Therefore, installing NuGet packages, `dotnet-ef`, creating EF Core SQL Server configurations/migrations, xUnit integration tests, and the SQLite -> SQL Server migrator can all be built/tested in code, while live `MawaidiDB` execution requires an available SQL Server instance (local or Docker) on the host.

---

## 4. Files Affected in Phase 1

- `Mawaidi.sln` (new solution tying API, Migrator, and Tests together cleanly)
- `MawaidiClinics.Api/MawaidiClinics.Api.csproj` (add `Microsoft.EntityFrameworkCore.SqlServer 8.0.11`, UserSecretsId, `InternalsVisibleTo` for tests)
- `MawaidiClinics.Api/Data/AppDbContext.cs` & `Data/Configurations/*.cs` (16 entity configurations, SQL Server-safe cascade rules, decimal precision, indexes)
- `MawaidiClinics.Api/Data/DesignTimeDbContextFactory.cs` (reliable `dotnet ef` design-time support for SQL Server)
- `MawaidiClinics.Api/Migrations/` (SQL Server initial migration generated via `dotnet ef migrations add`)
- `MawaidiClinics.Api/Program.cs` (environment-aware SQL Server DI, `MigrateAsync`, conditional SQLite schema patch guard only if SQLite test mode is explicitly selected, secure config validation)
- `MawaidiClinics.Api/Controllers/*.cs` (`AsNoTracking()`, `AsSplitQuery()`, DB-side aggregation/pagination improvements without breaking API contracts)
- `MawaidiClinics.Api/appsettings*.json` (`Development`, `Testing`, `Production` configs with no hardcoded secrets)
- `MawaidiClinics.Migrator/` (standalone console/service tool supporting `--dry-run` & `--execute` SQLite -> `MawaidiDB` transfer with `IDENTITY_INSERT`, orphan/FK validation, idempotency, and verification report)
- `MawaidiClinics.Tests/` (xUnit unit + SQL Server / EF integration tests)
- `docker-compose.yml` & `.env.example` (local SQL Server 2022 container & environment template)
- Documentation: `TECHNICAL_AUDIT.md`, `SQL_SERVER_SETUP.md`, `SQLITE_TO_SQLSERVER_MIGRATION.md`, `DATABASE_SCHEMA.md`, `DEVELOPMENT_SETUP.md`, `CHANGELOG.md`

---

## 5. Implementation Plan

1. Add `Microsoft.EntityFrameworkCore.SqlServer` (`8.0.11`) and `dotnet-ef` CLI (`8.0.11`), create `Mawaidi.sln`, and modularize `IEntityTypeConfiguration<T>` classes under `MawaidiClinics.Api/Data/Configurations/`.
2. Replace `EnsureCreatedAsync` + SQLite `PRAGMA` startup coupling in `Program.cs` with proper SQL Server `UseSqlServer(...)` (`EnableRetryOnFailure`), `MigrateAsync()` flow, and environment-separated configuration (`Development`, `Testing`, `Production`, User Secrets, Env Vars).
3. Generate clean SQL Server EF Core Migration (`InitialSqlServer`).
4. Build `MawaidiClinics.Migrator` supporting **Dry Run** and **Execute** modes for lossless SQLite (`mawaidi_clinics.db`) -> SQL Server (`MawaidiDB`) data migration with dependency-ordered insertion, `SET IDENTITY_INSERT ... ON/OFF`, null/type normalization, duplicate protection, and post-migration verification report.
5. Optimize queries & indexes across `Controllers/` (`AsNoTracking()`, `AsSplitQuery()`, DB-side filtering/aggregation, optional pagination).
6. Create `MawaidiClinics.Tests` and run `dotnet restore`, `dotnet build`, `dotnet test`, `dotnet ef migrations list`, and Dry Run checks; verify live SQL Server execution if an instance is available or document exact host installation blocker if SQL Server is absent.
