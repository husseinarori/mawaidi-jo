# Mawaidi — Security Audit Report (Phase 3 Pre-Remediation Baseline)

**Audit Date:** 2026-12-07  
**Target:** `MawaidiClinics.Api` (.NET 8 + Microsoft SQL Server), `wwwroot/super-admin.html`, `wwwroot/js/clinic-portal-app.js`, and `mawaidi_mobile_app` API client integration.

---

## 1. Executive Summary

Prior to Phase 3 remediation, the application used basic BCrypt password hashing for `Clinic`, `ClinicUser`, and `PatientAccount`, along with role attributes on several controllers. However, critical architectural weaknesses existed across Super Admin authentication, session lifecycle/revocation, multi-tenant data isolation (`BlockedPatients`), patient appointment privacy/IDOR boundaries, rate limiting, audit logging, and API hardening.

---

## 2. Actual Vulnerabilities & Findings Discovered

### 2.1 Critical & High Findings

| ID | Category | Location | Finding & Risk |
|---|---|---|---|
| **SEC-01** | **Broken Super Admin Auth / Static Shared Key** | [`AdminClinicsController.cs`](MawaidiClinics.Api/Controllers/AdminClinicsController.cs), [`super-admin.html`](MawaidiClinics.Api/wwwroot/super-admin.html#L386) | `/api/v1/admin/doctors*` accepted a shared `X-Admin-Key` header compared with non-constant-time `string.Equals` instead of authenticated JWT + RBAC. Furthermore, `super-admin.html` embedded a hardcoded literal (`value="mawaidi_admin_secret_2026"`) directly in HTML. |
| **SEC-02** | **Plaintext Config Super Admin Login & No Account Governance** | [`ClinicAuthController.cs`](MawaidiClinics.Api/Controllers/ClinicAuthController.cs#L134-L176) | `POST /api/v1/auth/admin-login` compared `req.Password != expectedPass` in plaintext against `SuperAdmin:Password` config without DB-backed `SuperAdminAccounts`, BCrypt password hashing, account disablement, brute-force lockout, MFA support, or session tracking. |
| **SEC-03** | **Long-Lived Non-Revocable JWTs & Missing Refresh/Session System** | `ClinicAuthController.cs` (12h), `PatientAuthAndPortalController.cs` (14d), `Program.cs` | Access tokens had excessive lifetimes (`12 hours` / `14 days`), carried no session ID (`sid`/`jti`), had no Refresh Token rotation or reuse detection, and could not be revoked on logout, logout-all, password change, or account disablement. `TokenValidationParameters` relied on the default 5-minute `ClockSkew`. |
| **SEC-04** | **Cross-Tenant Data Leak & IDOR on `BlockedPatients`** | [`ClinicEntities.cs`](MawaidiClinics.Api/Models/ClinicEntities.cs#L169-L177), [`ClinicPortalController.cs`](MawaidiClinics.Api/Controllers/ClinicPortalController.cs#L814-L859) | `BlockedPatients` lacked a `ClinicId` column and tenant filtering. Any authenticated clinic (`ClinicOwner` or `Receptionist`) could enumerate all blocked phones platform-wide, block phones globally affecting other clinics, and unblock phones blocked by another clinic. |
| **SEC-05** | **Unauthenticated Patient Appointment Enumeration / IDOR** | [`PatientBookingController.cs`](MawaidiClinics.Api/Controllers/PatientBookingController.cs) | `GET /api/v1/appointments/by-phone`, `GET /appointments/{reference}`, `/details`, `PATCH /reschedule`, and `PATCH /cancel` were anonymous (`[AllowAnonymous]`) or unchecked against authenticated identity, allowing enumeration of patient names, phones, medical notes, and references, or cross-patient cancellation/rescheduling. |
| **SEC-06** | **Privilege Escalation / Weak Role Policy Separation** | `ClinicPortalController.cs` (`CreateStaff`, `blocked-patients`), `Program.cs` | Authorization relied on inline `[Authorize(Roles = ...)]` strings rather than centralized Policies. Receptionists could access/modify `blocked-patients`, and clinic staff endpoints lacked centralized tenant + role policy separation and session revocation when deactivated. |

### 2.2 Medium & Operational Security Findings

| ID | Category | Location | Finding & Risk |
|---|---|---|---|
| **SEC-07** | **Inadequate Rate Limiting & Zero Login Lockout** | `Program.cs`, Auth Controllers | Only a single global IP limiter (`120 req/min`) existed; no dedicated per-account/per-IP throttling on login, refresh, register, booking, slot lookup, or admin APIs, and zero failed-login lockout protection. |
| **SEC-08** | **No Centralized Security Audit Logging** | System-wide | Security events (logins, failed logins, token refreshes/reuses, session revocations, role/staff changes, blocked/disabled accounts, unauthorized access attempts, admin overrides) were not persisted in a tamper-resistant `AuditLogs` store. |
| **SEC-09** | **API Hardening Gaps (CORS, Headers, Uploads, Errors)** | `Program.cs`, `ClinicPortalController.UploadDoctorPhoto`, `PatientBookingController.GetByPhone`, `MockClinicReceiverController` | Permissive `AllowAll` CORS policy; missing security response headers (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, HSTS, `Cache-Control: no-store` on auth/admin); image uploads validated only extension/Content-Type without magic-byte verification; raw `ex.Message` leaked in `GetByPhone`; `MockClinicReceiverController` exposed outside Development and logged raw payloads. |

---

## 3. Remediation Scope & Modified Files (Updated Post-Implementation)

All findings (`SEC-01` through `SEC-09`) are targeted directly in Phase 3:
- **Schema & Entities:** `Models/ClinicEntities.cs`, `Data/AppDbContext.cs`, `Data/Configurations/*`, `Migrations/*Phase3Security*` (`SuperAdminAccounts`, `AuthSessions`, `AuthRefreshTokens`, `AuditLogs`, `BlockedPatients.ClinicId`, lockout/account fields).
- **Security Services:** `Services/PasswordSecurityService.cs`, `Services/TokenAndSessionService.cs`, `Services/AuditLogService.cs`, `Security/MawaidiAuthorization.cs`.
- **Controllers & Middleware:** `Program.cs`, `Controllers/ClinicAuthController.cs`, `Controllers/AuthSessionController.cs`, `Controllers/AdminClinicsController.cs`, `Controllers/SuperAdminController.cs`, `Controllers/ClinicPortalController.cs`, `Controllers/PatientAuthAndPortalController.cs`, `Controllers/PatientBookingController.cs`, `Controllers/MockClinicReceiverController.cs`.
- **Portals & Client Integration:** `wwwroot/super-admin.html`, `wwwroot/js/clinic-portal-app.js`, `mawaidi_mobile_app/lib/data/services/api_client.dart`, `mawaidi_mobile_app/lib/data/repositories/mawaidi_repository.dart`, `mawaidi_mobile_app/lib/state/app_state.dart`.
- **Automated Security Tests:** `MawaidiClinics.Tests/SecurityAuthRbacAndMultiTenantTests.cs`.
