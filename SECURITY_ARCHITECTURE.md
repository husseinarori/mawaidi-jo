# Mawaidi — Security Architecture (Phase 3)

## 1. Defense-in-Depth Layers

Mawaidi (`MawaidiClinics.Api` on .NET 8 + Microsoft SQL Server) enforces security across six coordinated backend layers:

1. **Transport & HTTP Hardening (`Program.cs`)**:
   - Strict response security headers on every response: `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin`, `Permissions-Policy: camera=(), microphone=(), geolocation=()`, `X-Permitted-Cross-Domain-Policies: none`, `HSTS` in non-Development environments, and `Cache-Control: no-store` on `/api/v1/auth/*` and `/api/v1/admin/*`.
   - Configurable CORS (`Cors:AllowedOrigins`) restricting production cross-origin browser access.
   - Safe non-Development global exception handler returning `correlationId` without internal exception messages or stack traces.
   - `MockClinicReceiverController` disabled outside Development (`404 NotFound`) with payload logging removed.
   - File upload validation (`ClinicPortalController.UploadDoctorPhoto`) verifying both extension whitelist and image magic-byte signatures (`JPG`, `PNG`, `GIF`, `WEBP`).

2. **Rate Limiting & Brute-Force Lockout (`Program.cs`, `PasswordSecurityService`)**:
   - Named ASP.NET Core Rate Limiter policies: `auth-login`, `auth-refresh`, `auth-register`, `booking-write`, `slots-read`, `admin-api`, plus global session/IP fallback returning `429 Too Many Requests` (`RATE_LIMIT_EXCEEDED`) and logging `AuditLog`.
   - Persistent per-account login lockout (`FailedLoginCount >= 5` -> 15-minute `LockoutEndUtc` -> `423 Locked`) across `ClinicUsers`, `PatientAccounts`, and `SuperAdminAccounts`.

3. **Password Hashing & Policy (`PasswordSecurityService.cs`)**:
   - All passwords (`Clinic`, `ClinicUser`, `PatientAccount`, `SuperAdminAccount`) hashed via **BCrypt (`workFactor: 12`)** with automatic transparent upgrade on login (`VerifyAndNeedsRehash`) and zero plaintext storage or API leakage.
   - Strength enforcement (`ValidatePasswordStrength`): 8–128 chars, letter + digit requirement, control character rejection.

4. **Short-Lived JWT + Stateful Session & Refresh Rotation (`TokenAndSessionService.cs`)**:
   - `JwtBearerEvents.OnTokenValidated` validates active `AuthSessions` row, non-revoked status, `PasswordChangedAtUtc`, and user/clinic `IsActive` on every authenticated call (`ClockSkew = 30s`).
   - Rotating Refresh Tokens stored solely as SHA-256 hashes in `AuthRefreshTokens` with SQL Server `sp_getapplock` concurrency safety and automatic family compromise revocation on token reuse.

5. **RBAC Policies & Multi-Tenant Isolation (`MawaidiAuthorization.cs`, `AppDbContext`)**:
   - Strict policy separation: `ClinicPortalAccess`, `ClinicOwnerOnly`, `ClinicAppointmentsManage`, `PatientOnly`, `SuperAdminOnly`.
   - `ClinicId` derived solely from signed `clinicId` JWT claims.
   - Defense-in-depth EF Core Global Query Filters keyed by `HttpTenantContext` combined with explicit ownership verification helpers and `BlockedPatients.ClinicId` tenant scoping.

6. **Central Immutable Audit Log (`AuditLogs` / `AuditLogService.cs`)**:
   - Records authentication, failures, lockouts, refresh/reuse detection, revocations, staff/role/clinic/doctor/appointment mutations, rate limit hits, and blocked IDOR/escalation attempts with strict secret/PII redaction.
