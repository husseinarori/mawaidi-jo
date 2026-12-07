# SQLite -> SQL Server Migration Report (DryRun)

- **Executed At (UTC):** `2026-12-06 22:10:05Z`
- **Mode:** `DryRun`
- **SQLite Source:** `C:\Users\haror\OneDrive\Desktop\Mawaidi\MawaidiClinics.Api\mawaidi_clinics.db`
- **Status:** `SUCCESS`
- **Referential Integrity Orphans Found:** `0`
- **Unique Key Collisions Found:** `0`

## Table Summary

| Table | Source Rows | Existing in Target | Inserted | Target Total After | Warnings |
| :--- | ---: | ---: | ---: | ---: | :--- |
| `CityAreas` | 122 | 0 | 0 | 0 | None |
| `Specialties` | 4 | 0 | 0 | 0 | None |
| `Clinics` | 5 | 0 | 0 | 0 | None |
| `ClinicUsers` | 12 | 0 | 0 | 0 | None |
| `Doctors` | 10 | 0 | 0 | 0 | None |
| `DoctorSchedules` | 70 | 0 | 0 | 0 | None |
| `DoctorTimeOffs` | 1 | 0 | 0 | 0 | None |
| `Appointments` | 27 | 0 | 0 | 0 | None |
| `AppointmentStatusHistories` | 25 | 0 | 0 | 0 | None |
| `BlockedPatients` | 0 | 0 | 0 | 0 | None |
| `WebhookDeliveryLogs` | 22 | 0 | 0 | 0 | None |
| `PatientAccounts` | 2 | 0 | 0 | 0 | None |
| `PatientFavorites` | 1 | 0 | 0 | 0 | None |
| `PatientNotifications` | 28 | 0 | 0 | 0 | None |
| `ClinicReviews` | 0 | 0 | 0 | 0 | None |
| `ClinicTreatments` | 0 | 0 | 0 | 0 | None |

## Diagnostics & Execution Notes
- No SQL Server connection string supplied for Dry Run; ran full SQLite extraction, type conversion, and integrity verification only.
