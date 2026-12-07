# Mawaidi — Authentication, Refresh Tokens & Session Management

## 1. Identity Separation & Short-Lived Access Tokens

Mawaidi issues strictly scoped JWT Bearer Access Tokens signed with HMAC-SHA256 (`Jwt:Key`) via `TokenAndSessionService`:

| Actor Type (`actorType`) | Audience | Access TTL | Refresh TTL | Essential Claims |
|---|---|---|---|---|
| `ClinicUser` (`ClinicOwner`, `Receptionist`) | `MawaidiClinicPortal` | 15 min | 7 days | `sub`, `jti`, `iat`, `sid`, `actorType`, `clinicId`, `clinicUserId`, `clinicCode`, `role`, `fullName` |
| `SuperAdmin` | `MawaidiClinicPortal` | 15 min | 12 hours | `sub`, `jti`, `iat`, `sid`, `actorType`, `superAdminId`, `role` (`SuperAdmin`) |
| `Patient` | `MawaidiPatientApp` | 30 min | 30 days | `sub`, `jti`, `iat`, `sid`, `actorType`, `patientId`, `patientPhone`, `role` (`Patient`) |

*ClockSkew* is tightened to **30 seconds**, and `JwtBearerEvents.OnTokenValidated` verifies active `AuthSession` status, user `IsActive`, clinic `IsActive`, and `PasswordChangedAtUtc` on every authenticated request.

---

## 2. Database Schema (`AuthSessions` & `AuthRefreshTokens`)

- **`AuthSessions`**: Tracks `Id` (`Guid` SessionId), `ActorType`, `ActorId`, `ClinicId`, `Role`, `TokenFamilyId`, `CurrentTokenHash` (SHA-256 hex), `DeviceInfo`, `IpAddress`, `Status` (`Active`, `Revoked`, `Expired`, `Compromised`), `CreatedAtUtc`, `ExpiresAtUtc`, `LastUsedAtUtc`, `RevokedAtUtc`, `RevocationReason`.
- **`AuthRefreshTokens`**: Stores each rotated 256-bit random token as a unique `TokenHash` (`SHA-256`) linked via `SessionId`, with `UsedAtUtc`, `RevokedAtUtc`, `ReplacedByTokenId`, and `ExpiresAtUtc`. Plaintext refresh tokens are **never stored**.

---

## 3. Refresh Rotation, Reuse Detection & Concurrency Safety

When `POST /api/v1/auth/refresh` (or `/api/v1/patient/auth/refresh`) is called:
1. Acquires SQL Server transaction-scoped `sp_getapplock` on `mawaidi:session:{sessionId}` inside `CreateExecutionStrategy()` so simultaneous refresh calls serialize safely.
2. **Reuse Detection**: If the presented `TokenHash` already has `UsedAtUtc != null` or `RevokedAtUtc != null`:
   - Marks `AuthSession.Status = Compromised`, revokes **all** tokens in that session, logs `RefreshTokenReuseDetected` in `AuditLogs`, and returns `401 Unauthorized` (`REFRESH_TOKEN_REUSED`).
3. Verifies active session, unexpired timestamp, active user/clinic, and unchanged password.
4. Marks old token `UsedAtUtc`, generates a fresh 256-bit refresh token + new SHA-256 hash (`ReplacedByTokenId`), and returns a fresh short-lived Access Token + new Refresh Token.

---

## 4. Session Lifecycle & Endpoints

- `POST /api/v1/auth/clinic-login` & `POST /api/v1/portal/login`: Authenticate clinic staff (`ClinicUsers`), upgrade legacy BCrypt cost `< 12`, issue session + tokens.
- `POST /api/v1/auth/admin-login`: Authenticates against `SuperAdminAccounts` (one-time safe bootstrap from external config only if table is empty). Legacy `X-Admin-Key` header authentication has been **removed**.
- `POST /api/v1/patient/auth/login` & `/register`: Issue patient session + tokens.
- `POST /api/v1/auth/logout`: Revokes the caller's current session (`sid`).
- `POST /api/v1/auth/logout-all`: Revokes **all** active sessions for the authenticated user across devices.
- `GET /api/v1/auth/sessions` & `DELETE /api/v1/auth/sessions/{sessionId}`: Lists/revokes caller's own sessions (`403` on cross-user session ID).
- `POST /api/v1/auth/change-password`: Validates password policy, updates BCrypt hash, clears `MustChangePassword`, and revokes all active sessions.
- Automatic global/actor session revocation also fires when disabling a `Clinic`, `ClinicUser`, or `SuperAdminAccount`, or resetting clinic credentials.
