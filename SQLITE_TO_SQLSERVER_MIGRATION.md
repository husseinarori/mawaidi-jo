# SQLite to SQL Server Data Migration Guide

This guide describes how to migrate all existing data from `MawaidiClinics.Api/mawaidi_clinics.db` into Microsoft SQL Server (`MawaidiDB`) without losing IDs, relationships, bookings, staff roles, or patient history.

---

## 1. Safety & Backup Policy

- **Original SQLite file is NEVER modified or deleted.**
- Pre-migration consistent online backup created via `sqlite3.Connection.backup()`:
  `MawaidiClinics.Api/backups/mawaidi_clinics_pre_sqlserver_backup.db` (`233,472` bytes).
- `MawaidiClinics.Migrator` opens `mawaidi_clinics.db` in `Mode=ReadOnly`.
- **Dry Run** performs zero writes to SQL Server.
- **Execute** runs inside a single SQL Server `SqlTransaction`, preserves primary keys using `SET IDENTITY_INSERT [dbo].[Table] ON/OFF`, skips already-migrated IDs cleanly (idempotent), and verifies post-migration counts & zero orphan records.

---

## 2. Dependency Table Order

Tables are migrated strictly in parent-to-child foreign-key order:

1. `CityAreas`
2. `Specialties`
3. `Clinics`
4. `ClinicUsers`
5. `Doctors`
6. `DoctorSchedules`
7. `DoctorTimeOffs`
8. `Appointments`
9. `AppointmentStatusHistories`
10. `BlockedPatients`
11. `WebhookDeliveryLogs`
12. `PatientAccounts`
13. `PatientFavorites`
14. `PatientNotifications`
15. `ClinicReviews`
16. `ClinicTreatments`

---

## 3. Running Dry Run (Audit Without Writing)

```powershell
cd C:\Users\haror\OneDrive\Desktop\Mawaidi

dotnet run --project MawaidiClinics.Migrator -- --dry-run --report MawaidiClinics.Migrator\dry-run-report.md
```

Optional: pass `--sqlserver "<ConnectionString>"` in Dry Run to perform a read-only comparison against target `MawaidiDB` row counts.

### Verified Dry Run Snapshot (`2026-12-06 21:49:00Z`)

- `CityAreas`: `122` rows
- `Specialties`: `4` rows
- `Clinics`: `5` rows
- `ClinicUsers`: `12` rows
- `Doctors`: `10` rows
- `DoctorSchedules`: `70` rows
- `DoctorTimeOffs`: `1` row
- `Appointments`: `27` rows
- `AppointmentStatusHistories`: `25` rows
- `BlockedPatients`: `0` rows
- `WebhookDeliveryLogs`: `22` rows
- `PatientAccounts`: `2` rows
- `PatientFavorites`: `1` row
- `PatientNotifications`: `28` rows
- `ClinicReviews`: `0` rows
- `ClinicTreatments`: `0` rows
- **Orphans Found:** `0` | **Unique Collisions:** `0`

---

## 4. Running Execute Mode (Actual Data Transfer to `MawaidiDB`)

1. Ensure `MawaidiDB` schema is created first:
   ```powershell
   dotnet ef database update --project MawaidiClinics.Api
   ```
2. Run Migrator in `execute` mode:
   ```powershell
   dotnet run --project MawaidiClinics.Migrator -- --execute --sqlserver "Server=localhost,1433;Database=MawaidiDB;User Id=sa;Password=<PASSWORD>;TrustServerCertificate=True;MultipleActiveResultSets=True;" --report MawaidiClinics.Migrator\execute-report.md
   ```
3. Inspect `execute-report.md` to confirm `Source Rows == Target Total After` across all 16 tables and `OrphanCount == 0`.
4. Re-running `--execute` safely skips existing primary keys (`Inserted = 0`) without duplicating records.
