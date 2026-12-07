# Mawaidi — Automated & Security Testing Guide (Phase 1 – Phase 4)

## 1. Prerequisites

- .NET 8 SDK
- Microsoft SQL Server (`.\SQLEXPRESS` or override via `MAWAIDI_TEST_SQLSERVER_CONNECTION`) with Windows Authentication
- Original SQLite dataset intact at `MawaidiClinics.Api/mawaidi_clinics.db`

---

## 2. Running .NET Build & All 20 Integration, Concurrency, Security & Outbox Tests

From the solution root (`C:\Users\haror\OneDrive\Desktop\Mawaidi`):

```powershell
dotnet restore Mawaidi.sln
dotnet build Mawaidi.sln --no-restore -m:1 -p:UseSharedCompilation=false
dotnet test MawaidiClinics.Tests\MawaidiClinics.Tests.csproj --no-build --verbosity normal
```

### Test Suites Executed Against Live SQL Server (`MawaidiDB_Test`)

1. **`SqlServerMigrationAndIntegrationTests`** (5 tests):
   - EF Core pending model diff validation, precision & cascade path enforcement, SQLite migrator dry-run & idempotent live SQL Server transfer.
2. **`BookingConcurrencyAndLifecycleTests`** (6 tests):
   - `Asia/Amman` timezone conversion, `SlotEngineService` boundaries/breaks/leaves/overlaps, appointment lifecycle rules, and multi-threaded real SQL Server concurrency stress tests (`10` parallel bookings, overlapping partial intervals, cancel vs. complete race).
3. **`SecurityAuthRbacAndMultiTenantTests`** (4 HTTP `WebApplicationFactory<Program>` + SQL Server integration suites):
   - **Authentication & Sessions (`Auth_PasswordLockout_JwtValidation_RefreshRotation_ReuseDetection_And_SessionRevocation_Work`)**: BCrypt hashing in DB, 5-attempt lockout (`423`), forged/expired JWT rejection (`401`), SHA-256 Refresh Token storage, Refresh Rotation, Reuse Detection family compromise, Logout, Logout-All, immediate disabled-account revocation, expired Refresh Token rejection.
   - **RBAC & Multi-Tenant IDOR (`Rbac_EnforcesPolicies_PreventsPrivilegeEscalation_And_MultiTenantIsolation_BlocksAllIdors`)**: `ClinicOwner` vs. `Receptionist` policies, `SuperAdmin` role escalation block, cross-clinic IDOR checks (`Clinic A` vs. `Clinic B` across appointments, manual bookings, doctors, staff, treatments, `BlockedPatients`), and patient-to-patient IDOR isolation (`Patient A` vs. `Patient B`).
   - **Super Admin & Audit (`SuperAdmin_LegacyXAdminKeyRejected_DisabledAdminDenied_And_AuditLogsRecordedWithoutSecrets`)**: Removal of legacy `X-Admin-Key` header bypass, disabled admin denial (`403`), expired admin token rejection, secondary admin creation, immutable `AuditLogs` query with zero secret leakage.
   - **Rate Limiting (`RateLimiting_EnforcesThresholds_OnLogin_Refresh_And_Booking`)**: Enforces `429 Too Many Requests` when exceeding configured `Login`, `Refresh`, and `Booking` thresholds.

4. **`OutboxRemindersAndRegressionTests`** (5 suites covering Outbox, Reminders & All-Role E2E Regression):
   - Atomic `OutboxMessages` creation & rollback with bookings, external notification failure isolation + exponential backoff (`30s -> 60s`) + `Failed` + Admin `Retry`, stale `Processing` crash recovery + concurrent `sp_getapplock` + `READPAST` claiming, Jordan (`Asia/Amman`) reminder scheduling + duplicate/cancelled/rescheduled exclusions, `X-Idempotency-Key` duplicate booking prevention, and full E2E Patient / Receptionist / ClinicOwner / SuperAdmin API flows.

---

## 3. Running Flutter Analyze, 14 Automated Tests & Web Build

From `C:\Users\haror\OneDrive\Desktop\Mawaidi\mawaidi_mobile_app`:

```powershell
flutter pub get
flutter analyze --no-pub
flutter test --reporter expanded
flutter build web --release
```

Note: `flutter build apk --release` requires Android SDK (`ANDROID_HOME`) configured on the build machine.
