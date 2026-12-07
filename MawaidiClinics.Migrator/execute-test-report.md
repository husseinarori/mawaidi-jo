# SQLite -> SQL Server Migration Report (Execute)

- **Executed At (UTC):** `2026-12-07 00:17:49Z`
- **Mode:** `Execute`
- **SQLite Source:** `C:\Users\haror\OneDrive\Desktop\Mawaidi\MawaidiClinics.Api\mawaidi_clinics.db`
- **Target SQL Server Database:** `MawaidiDB_Test`
- **Status:** `SUCCESS`
- **Referential Integrity Orphans Found:** `0`
- **Unique Key Collisions Found:** `0`

## Table Summary

| Table | Source Rows | Existing in Target | Inserted | Target Total After | Warnings |
| :--- | ---: | ---: | ---: | ---: | :--- |
| `CityAreas` | 122 | 0 | 122 | 122 | None |
| `Specialties` | 4 | 0 | 4 | 4 | None |
| `Clinics` | 5 | 0 | 5 | 5 | None |
| `ClinicUsers` | 12 | 0 | 12 | 12 | None |
| `Doctors` | 10 | 0 | 10 | 10 | None |
| `DoctorSchedules` | 70 | 0 | 70 | 70 | None |
| `DoctorTimeOffs` | 1 | 0 | 1 | 1 | None |
| `Appointments` | 27 | 0 | 27 | 27 | None |
| `AppointmentStatusHistories` | 25 | 0 | 25 | 25 | None |
| `BlockedPatients` | 0 | 0 | 0 | 0 | None |
| `WebhookDeliveryLogs` | 22 | 0 | 22 | 22 | None |
| `PatientAccounts` | 2 | 0 | 2 | 2 | None |
| `PatientFavorites` | 1 | 0 | 1 | 1 | None |
| `PatientNotifications` | 28 | 0 | 28 | 28 | None |
| `ClinicReviews` | 0 | 0 | 0 | 0 | None |
| `ClinicTreatments` | 0 | 0 | 0 | 0 | None |

## Diagnostics & Execution Notes
- Successfully migrated and committed all 16 tables to SQL Server database `MawaidiDB_Test`.
- Post-migration SQL Server FK integrity check: 0 orphan rows detected.
