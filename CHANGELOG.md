# Changelog — Mawaidi (مواعيدي الأردن) Phase 1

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
