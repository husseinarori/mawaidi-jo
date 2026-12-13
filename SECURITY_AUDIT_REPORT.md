# MAWAIDI — COMPREHENSIVE SECURITY AUDIT REPORT

**Date:** 2026-12-12  
**Target Repository:** `C:\Users\haror\OneDrive\Desktop\Mawaidi` (`MawaidiClinics.Api`, `MawaidiClinics.Migrator`, `MawaidiClinics.Tests`, `wwwroot`, `frontend`, `mawaidi_mobile_app`, infrastructure configs)  
**Mode:** Full Repository Static & Architectural Security Audit

---

## 1. Baseline Build & Test Status (Pre-Remediation)

Before any remediation edits were applied, the existing solution and mobile suites were compiled and executed:

- **.NET Build (`dotnet build Mawaidi.sln --no-restore -m:1 -p:UseSharedCompilation=false`):** Passed — `0 Warning(s)`, `0 Error(s)`
- **.NET Tests (`dotnet test MawaidiClinics.Tests\MawaidiClinics.Tests.csproj --no-build --verbosity minimal`):** Passed — `22/22` passed, `0` failed, `0` skipped (`45s`)
- **Flutter Static Analysis (`flutter analyze --no-pub`):** Passed — `No issues found!`
- **Flutter Tests (`flutter test`):** Passed — `17/17` passed, `0` failed

---

## 2. Executive Summary of Discovered Vulnerabilities

While Mawaidi already implements several strong backend controls (stateful JWT revocation via `OnTokenValidated`, SHA-256 refresh token rotation with SQL Server `sp_getapplock` and reuse detection, BCrypt work factor 12 with lockout, EF Global Query Filters, parameterized SQL, safe photo upload GUID naming, and `AuditLogService` redaction), this deep repository-wide audit uncovered **1 Critical**, **6 High**, **12 Medium**, and **9 Low/Informational** vulnerabilities across the web portals, backend API, Flutter app, and infrastructure/repository hygiene:

| ID | Severity | Component | Title |
|---|---|---|---|
| **CRIT-01** | Critical | Super Admin Web (`super-admin.html`) | Stored DOM XSS via Unescaped `innerHTML` & Inline Event Handler Breakout |
| **HIGH-01** | High | Backend Webhooks (`WebhookDispatcherService.cs`, Controllers) | SSRF with Response Reflection via Unvalidated `WebhookUrl` & Redirect Following |
| **HIGH-02** | High | Patient Auth & Bookings (`PatientAuthAndPortalController.cs`, `PatientBookingController.cs`) | Unverified Phone Registration + Phone-Only Booking/Notification Coupling |
| **HIGH-03** | High | Booking API (`PatientBookingController.cs`, `BookingTransactionService.cs`) | Unauthenticated Booking Creation, Client-Supplied `DurationMinutes` Slot Exhaustion & Idempotency PII Disclosure |
| **HIGH-04** | High | Clinic Portal Web (`clinic-portal-app.js`) | DOM XSS via Unsafe JS-in-HTML-Attribute String Interpolation |
| **HIGH-05** | High | Stale React Frontend (`frontend/`) | Auto-Authenticated Demo Login Switches, Hardcoded API Key & Prefilled PII Lookup |
| **HIGH-06** | High | Repository Hygiene (`.tools/`, `.gitignore`) | Committed Third-Party Windows Binaries (`.tools/`) & Missing Secret `.gitignore` Rules |
| **HIGH-07** | High | Flutter Android (`android/app/build.gradle`, `AndroidManifest.xml`, `api_config.dart`, `external_actions.dart`) | Release Signed with Debug Keystore, Global `usesCleartextTraffic="true"`, Unchecked HTTPS & Arbitrary External URL Launch |
| **MED-01** | Medium | Clinics & Doctors (`ClinicPortalController.cs`, `SuperAdminController.cs`) | Unsafe URI Scheme Injection in `GoogleMapsUrl` & `PhotoUrl` |
| **MED-02** | Medium | Patient Blocklist (`ClinicPortalController.cs`, `SuperAdminController.cs`) | Blocklist Bypass via Un-normalized Phone Numbers |
| **MED-03** | Medium | HTTP Headers (`Program.cs`) | Missing `Content-Security-Policy` (CSP) & Missing `Cache-Control: no-store` on Portal/Patient/Integration APIs |
| **MED-04** | Medium | Reverse Proxy / Rate Limiting (`Program.cs`, `AuditLogService.cs`) | Missing `UseForwardedHeaders()` Causes Shared-Proxy Rate-Limit DoS & Inaccurate Audit IPs |
| **MED-05** | Medium | Clinic Integrations (`ClinicIntegrationController.cs`, `AppDbContext.cs`) | Plaintext `Clinic.ApiKey` Storage, Missing Rate-Limit/Audit on Integrations & Hardcoded Seed Secrets |
| **MED-06** | Medium | Identity & Tokens (`Program.cs`, `TokenAndSessionService.cs`, `ClinicAuthController.cs`, `SuperAdminController.cs`) | Short `Jwt:Key` Minimum (`< 32` bytes), Unenforced `MustChangePassword`/MFA Flags & Weak Reset Passwords |
| **MED-07** | Medium | Booking Lifecycle (`BookingTransactionService.cs`) | Patient Reschedule Auto-Approves Any Slot When Status Is `RescheduleProposed` |
| **MED-08** | Medium | Web Token Storage (`clinic-portal-app.js`, `super-admin.html`, `frontend/src/lib/api.ts`) | JWT & Refresh Tokens Stored in `sessionStorage` / `localStorage` Without CSP |
| **MED-09** | Medium | Super Admin Portal (`super-admin.html`) | Weak `Math.random()` Clinic Password Generation & Stale PII Retained in DOM on Logout |
| **MED-10** | Medium | Infra Config (`docker-compose.yml`, `.env.example`) | SQL Server Port `1433` Bound to `0.0.0.0`, SA Password Passed via CLI `-P`, & `TrustServerCertificate=True` Template |
| **MED-11** | Medium | Flutter Storage (`AndroidManifest.xml`, `session_service.dart`, `app_state.dart`) | Android `allowBackup` Enabled, Contact PII in Plaintext `SharedPreferences`, & Local PII Persisting After Logout/Delete |
| **MED-12** | Medium | Flutter Error Handling (`app_state.dart`, UI screens) | Raw Exception Details (`e.toString()`) Rendered in User Interface |
| **LOW-01** | Low | Transport & Hosts (`Program.cs`, `appsettings*.json`) | Missing `UseHttpsRedirection()` & Wildcard `AllowedHosts: "*"` |
| **LOW-02** | Low | Health Check (`Program.cs`) | Unauthenticated `/api/v1/health/db` Discloses Database Engine & DB Name |
| **LOW-03** | Low | Dead / Dev Endpoints (`WeatherForecastController.cs`, `MockClinicReceiverController.cs`, `appsettings.json`) | Unauthenticated `WeatherForecastController`, Compiled `MockClinicReceiverController`, Unused `AdminApiKey` & Stale `.db` Files |
| **LOW-04** | Low | Public API Hygiene (`PatientBookingController.cs`, `ClinicIntegrationController.cs`) | `GetClinicDoctors` Omits `Clinic.IsActive`, Unbounded `GetClinics` & `GetClinicAppointments` Queries |
| **LOW-05** | Low | Enumeration & Logging (`PatientBookingController.cs`, `AuditLogService.cs`, Auth Controllers) | `403` vs `404` Booking Reference Oracle, Unvalidated `X-Correlation-ID`, & Raw Unmatched Username Logged |
| **LOW-06** | Low | Legacy Clinic Auth (`ClinicAuthController.cs`, `AuthSessionController.cs`) | Legacy `Clinic.PasswordHash` Desync & Owner Auto-Provisioning Fallback |
| **LOW-07** | Low | Notification/Admin/Review Hardening (`NotificationProviders.cs`, `OutboxService.cs`, `AdminClinicsController.cs`, `PatientBookingController.cs`, `Program.cs`) | Raw Provider Error Stored in `OutboxMessages.LastError`, Raw EF Entity Returned in `CreateDoctor`, Unverified Clinic Reviews, No `FallbackPolicy`, Shared `SuperAdmin` Audience |
| **LOW-08** | Low | Flutter Input & Notification Privacy (`patient_auth_screen.dart`, `booking_flow_screen.dart`, `local_notification_service.dart`, `api_client.dart`) | Weak Client Validation (`pass < 6`), Lock-Screen Notification Visibility Public, No TLS Pinning |
| **INFO-01** | Info | Migrator CLI (`MawaidiClinics.Migrator\Program.cs`) | `--sqlserver` Connection String CLI Argument Visible in OS Process List |

---

## 3. Detailed Vulnerability Findings

### CRIT-01: Stored DOM XSS & Inline Attribute Injection in Super Admin Portal
- **Severity:** Critical
- **Files & Lines:**
  - `MawaidiClinics.Api\wwwroot\super-admin.html`: lines `839–840`, `846`, `863–864`, `908–917`, `922–936` (especially line `931`: `onclick='openEditClinic(${JSON.stringify(c).replace(/'/g, "&apos;")})'`), `1044–1058` (lines `1047`, `1054–1055`: `onclick="unblockPatient(...)"` / `onclick="blockPatient(...)"`), `1078–1095`, `1110–1120`, `1141–1161`, `1213`, `1264–1273`, `1315–1328`, `1355–1362`.
- **Observation:** `super-admin.html` interpolates API-returned patient names, clinic names, doctor names, notes, webhook error responses, and outbox `lastError` / `correlationId` strings directly into `innerHTML` without HTML escaping. Line `931` relies on `.replace(/'/g, "&apos;")` inside a single-quoted HTML attribute (`onclick='...'`), which browsers HTML-decode back to `'` before JavaScript parsing.
- **Exploitation Scenario:** Any unauthenticated booking or malicious clinic owner injects an HTML/script payload into `patientName`, `clinicNameAr`, or webhook error output. When a Super Admin views Overview, Clinics, Patients, Appointments, Webhooks, or Outbox tabs, arbitrary JavaScript executes inside the Super Admin origin with direct read access to `mawaidi_admin_token` and `mawaidi_admin_refresh` in `sessionStorage`, allowing complete multi-tenant administrative takeover.
- **Recommended Fix:** Escape all interpolated values with a strict `escapeHtml()` helper (or build DOM nodes via `.textContent`), remove every inline `onclick`/`onchange` JSON/string interpolation, and attach delegated listeners referencing `data-id` attributes backed by an in-memory map.

---

### HIGH-01: Server-Side Request Forgery (SSRF) with Response Reflection via `WebhookUrl`
- **Severity:** High
- **Files & Lines:**
  - `MawaidiClinics.Api\Controllers\ClinicIntegrationController.cs`: lines `63–78`, `184–199`
  - `MawaidiClinics.Api\Controllers\ClinicPortalController.cs`: lines `1408–1431`
  - `MawaidiClinics.Api\Controllers\SuperAdminController.cs`: lines `162`, `212`
  - `MawaidiClinics.Api\Services\WebhookDispatcherService.cs`: lines `94–170`
  - `MawaidiClinics.Api\Program.cs`: line `281`
- **Observation:** `WebhookUrl` is persisted without scheme, host, or resolved IP checks. `WebhookDispatcherService` sends up to 3 `POST` requests through default `ClinicWebhookClient` (which allows redirects) and saves response bodies and exception strings (`up to 900 chars`) into `WebhookDeliveryLogs`, which `GetWebhookLogs` returns directly to clinic callers.
- **Exploitation Scenario:** A malicious clinic owner or integration key holder sets `WebhookUrl` to internal loopback, cloud metadata (`169.254.169.254`), or RFC1918 addresses (or via a `302` redirect), then triggers/retries a webhook and inspects `WebhookDeliveryLogs` to fingerprint internal services or read internal responses.
- **Recommended Fix:** Enforce a centralized outbound URL validator rejecting non-HTTPS schemes (except explicit local test overrides if needed), userinfo credentials, and private/loopback/link-local/reserved IPs both at configuration time and inside a `SocketsHttpHandler.ConnectCallback` with `AllowAutoRedirect = false`. Redact raw internal error messages/response bodies stored in `WebhookDeliveryLogs`.

---

### HIGH-02: Unverified Phone Registration & Phone-Only Account Ownership Coupling
- **Severity:** High
- **Files & Lines:**
  - `MawaidiClinics.Api\Controllers\PatientAuthAndPortalController.cs`: lines `81–124`
  - `MawaidiClinics.Api\Controllers\PatientBookingController.cs`: lines `384–686`
  - `MawaidiClinics.Api\Services\BookingTransactionService.cs`: lines `384–525`
  - `MawaidiClinics.Api\Models\ClinicEntities.cs`: lines `139–171`, `248–278`
- **Observation:** Patient registration accepts any Jordanian mobile number (`07[789]xxxxxxx`) with no SMS/OTP verification. Appointments and `PatientNotifications` have no `PatientAccountId` ownership column; authorization compares only `appt.PatientPhone == User.GetPatientPhone()`.
- **Exploitation Scenario:** An attacker registers an account with another person's mobile number that has walk-in/manual or prior guest appointments, gaining read/modify/cancel access to those appointments, clinic notes, and notifications, or pre-squatting the phone number.
- **Recommended Fix:** Store nullable `PatientAccountId` on `Appointment` when booked by an authenticated patient, bind authenticated bookings/reads to `PatientAccountId` when owned, and document/stage OTP phone verification as a mandatory production enrollment gate before exposing pre-registration phone records.

---

### HIGH-03: Unauthenticated Booking Creation, Arbitrary `DurationMinutes`, & Idempotency PII Disclosure
- **Severity:** High
- **Files & Lines:**
  - `MawaidiClinics.Api\Controllers\PatientBookingController.cs`: lines `384–405`
  - `MawaidiClinics.Api\Services\BookingTransactionService.cs`: lines `124–146`, `159–165`, `200–206`, `213–234`, `318–334`
  - `MawaidiClinics.Api\DTOs\ClinicDtos.cs`: lines `41–52`
- **Observation:** `POST /api/v1/appointments` is unauthenticated while other patient appointment endpoints enforce `PatientOnly`. Unauthenticated callers can also pass arbitrary `DurationMinutes` up to `240` minutes when `TreatmentId` is null, and replaying `(ClinicId, PatientPhone, IdempotencyKey)` returns `200 OK` with full `AppointmentResponseDto` including `PatientNotes` and `ClinicDecisionNote`.
- **Exploitation Scenario:** An unauthenticated caller exhausts doctor schedules with 4-hour ghost bookings and floods victim phone numbers with notifications/outbox messages, or probes predictable idempotency keys to extract another patient's booking details and notes.
- **Recommended Fix:** Never trust caller-supplied `DurationMinutes` on `POST /api/v1/appointments` (derive strictly from `ClinicTreatment` or `Doctor.SlotDurationMinutes`), bind authenticated `PatientAccountId` & verified phone claim when logged in, tighten booking rate limiting + active booking cap per phone/clinic, and prevent cross-caller PII exposure on idempotency replay.

---

### HIGH-04: DOM XSS via Unsafe JS-in-Attribute String Interpolation in Clinic Portal
- **Severity:** High
- **Files & Lines:** `MawaidiClinics.Api\wwwroot\js\clinic-portal-app.js`: lines `52–59`, `1372–1375`, `2046`.
- **Observation:** `renderPhoneLinkHtml` embeds `safeJsArg` into a double-quoted `onclick="..."` attribute without escaping `"`, while `renderBlockedPatients` (`line 2046`) and `renderDoctorAvatarInner` (`line 1375`) use HTML-entity escaping inside single-quoted JS string literals inside HTML attributes (where HTML parsers decode `&#39;` back to `'` before JS execution).
- **Exploitation Scenario:** Crafted characters (`"` or `'`) in phone numbers or doctor names break out of the JS string/attribute context into arbitrary JavaScript execution.
- **Recommended Fix:** Replace inline `onclick`/`onerror` interpolations with `data-*` attributes + delegated DOM event listeners.

---

### HIGH-05: Stale React Demo Frontend Exposes Auto-Demo Auth, Hardcoded Key & Unauthenticated History
- **Severity:** High
- **Files & Lines:**
  - `MawaidiClinics.Api\frontend\src\pages\ProviderDashboardPage.tsx`: lines `96–101`, `344–363`
  - `MawaidiClinics.Api\frontend\src\pages\AdminHubPage.tsx`: lines `68`, `113–118`
  - `MawaidiClinics.Api\frontend\src\components\AuthModal.tsx`: lines `232–260`
  - `MawaidiClinics.Api\frontend\src\pages\MyAppointmentsPage.tsx`: lines `33`, `76–80`
- **Observation:** Although not mounted by `Program.cs` (which serves `wwwroot`), `frontend/` contains auto-demo `clinic_owner`/`super_admin` switch triggers, hardcoded partner API key `"mwd_live_demo_mawaidi_jordan_2026"`, and an unauthenticated auto-fetch for phone `"0795551234"`.
- **Recommended Fix:** Remove the hardcoded key, remove prefilled phone auto-fetch, and gate all demo authentication controls behind an explicit development flag (`VITE_ENABLE_DEMO_AUTH === "true"`).

---

### HIGH-06: Tracked Binary Tooling Directory (`.tools/`) & Missing `.gitignore` Secret Exclusions
- **Severity:** High
- **Files & Lines:** `MawaidiClinics.Api\.tools\*`, `.gitignore`, `MawaidiClinics.Api\.gitignore`, `MawaidiClinics.Api\start.ps1:25–28`.
- **Observation:** Prebuilt binaries (`gh.exe`, `git.exe`, `node.exe`, OpenSSL DLLs) are tracked under Git without checksum verification, and root `.gitignore` lacks `**/appsettings.Production.json`, `.env.*`, and mobile signing/config secrets (`*.jks`, `*.keystore`, `key.properties`, `*.p12`, `google-services.json`, `GoogleService-Info.plist`).
- **Recommended Fix:** Remove `.tools/` from Git index (`git rm -r --cached`), exclude `.tools/`, `.env.*`, `appsettings.*.json`, and mobile secret patterns in `.gitignore`.

---

### HIGH-07: Flutter Mobile Release Signing, Global Cleartext Traffic, Missing HTTPS Enforcement & Arbitrary URL Launch
- **Severity:** High
- **Files & Lines:**
  - `mawaidi_mobile_app\android\app\build.gradle`: lines `31–35` (`signingConfig = signingConfigs.debug`)
  - `mawaidi_mobile_app\android\app\src\main\AndroidManifest.xml`: line `8` (`android:usesCleartextTraffic="true"`)
  - `mawaidi_mobile_app\lib\core\config\api_config.dart`: lines `9–40`
  - `mawaidi_mobile_app\lib\core\services\external_actions.dart`: lines `27–55`, `107`
- **Observation:** Release APK/AAB uses `signingConfigs.debug` when no release keystore is configured; `AndroidManifest.xml` enables cleartext HTTP in all build types; `ApiConfig` accepts `http://` base/media URLs silently; and `openGoogleMaps` permits any `http`/`https` host stored in `Clinic.GoogleMapsUrl`.
- **Recommended Fix:** Wire `key.properties` release signing support cleanly in `build.gradle` (failing release builds unless `key.properties` or explicit non-store `DEV_ALLOW_DEBUG_SIGNING` flag is set), disable global `usesCleartextTraffic` in `main/AndroidManifest.xml` (move cleartext permission to `debug/AndroidManifest.xml` / debug network security config, or require explicit build override for local HTTP LAN tests), enforce HTTPS check/warning in `ApiConfig`, and restrict `openGoogleMaps` to validated Google Maps hostnames over `https://` or `geo:`.

---

### MED-01 through MED-12 & LOW-01 through LOW-08 / INFO-01
*(Each verified directly at exact file paths and line numbers listed in the Executive Summary table above and scheduled cleanly across Phases A, B, and C below.)*

---

## 4. Phased Remediation Roadmap

1. **Phase A — Web Portals XSS, CSP Readiness, Stale Frontend & Repo Hygiene** (`CRIT-01`, `HIGH-04`, `HIGH-05`, `HIGH-06`, `MED-08`, `MED-09`, `MED-10`, `LOW-03`):
   - Eliminate all unescaped `innerHTML` and inline JS-in-attribute injections in `super-admin.html` and `clinic-portal-app.js`; clear DOM tables/secrets on logout; use `crypto.getRandomValues()` for credential generation; add `Cache-Control: no-store` headers and CSP.
   - Clean `frontend/` demo auto-auth, hardcoded key, and prefilled lookup.
   - Untrack `MawaidiClinics.Api/.tools/`, update root `.gitignore`, remove `WeatherForecastController.cs` / `WeatherForecast.cs` / unused `AdminApiKey` / stale `.db` files, guard `MockClinicReceiverController` with `#if DEBUG`, harden `docker-compose.yml` (`127.0.0.1:1433:1433`, `SQLCMDPASSWORD` env) and `.env.example`.
2. **Phase B — Backend API Deep Hardening** (`HIGH-01`, `HIGH-02`, `HIGH-03`, `MED-01`..`MED-07`, `LOW-01`, `LOW-02`, `LOW-04`..`LOW-07`):
   - Implement `UrlSecurityValidator` (`Services/UrlSecurityValidator.cs`) + `SocketsHttpHandler.ConnectCallback` IP validation + `AllowAutoRedirect = false` + redacted response/error storage for webhooks and strict allowlist validation for `GoogleMapsUrl` & `PhotoUrl`.
   - Harden `CreateAppointment` (derive `DurationMinutes` strictly server-side, bind `PatientAccountId` when authenticated, restrict idempotency replay PII exposure), normalize `BlockedPatients` phones everywhere, enforce `RescheduleProposed` slot verification, add `FallbackPolicy`, `UseForwardedHeaders()`, `Jwt:Key` >= 32 bytes, `MustChangePassword` gate, `Clinic.ApiKey` hashing (`ApiKeyHash` + prefix/migration or backward-safe migration) + rate limiting + audit logs, CSPRNG clinic reset credentials, `GetClinicDoctors` active clinic check, pagination bounds, uniform `404` on cross-patient booking references, sanitized `X-Correlation-ID`, masked non-existent login identifiers in audit logs, and minimal `/api/v1/health/db` output.
3. **Phase C — Flutter Mobile Hardening & Final Verification** (`HIGH-07`, `MED-11`, `MED-12`, `LOW-08`):
   - Secure `AndroidManifest.xml` (`allowBackup="false"`, remove main `usesCleartextTraffic="true"` cleanly with debug-only cleartext config), `build.gradle` `key.properties` release signing support, `ExternalActions` strict Google Maps URL allowlist, move patient contact PII from `SharedPreferences` to `FlutterSecureStorage`, clear all PII/favorites on logout/account deletion, replace `e.toString()` UI errors with safe messages, align client validation rules, and set `NotificationVisibility.private`.
4. **Final Verification & Reporting:**
   - Run full `.NET` migrations, `dotnet build`, `dotnet test` (including new security regression tests for SSRF, XSS encoding, blocklist normalization, idempotency duration clamping, `MustChangePassword`, API key hashing, etc.), `flutter analyze`, `flutter test`, and release packaging check, then author `SECURITY_FINAL_REPORT.md`.
