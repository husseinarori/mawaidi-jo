using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.IdentityModel.Tokens;

namespace MawaidiClinics.Api.Services;

public sealed record IssuedTokenPair(
    string AccessToken,
    string RefreshToken,
    Guid SessionId,
    DateTime AccessExpiresAtUtc,
    DateTime RefreshExpiresAtUtc);

public sealed record RefreshTokenResult(
    bool Success,
    int HttpStatusCode,
    string? ErrorCode,
    string? ErrorMessageAr,
    IssuedTokenPair? Tokens,
    AuthSession? Session);

public sealed record ActiveSessionDto(
    Guid SessionId,
    string ActorType,
    string Role,
    int? ClinicId,
    string? DeviceInfo,
    string? IpAddress,
    string Status,
    DateTime CreatedAtUtc,
    DateTime LastUsedAtUtc,
    DateTime ExpiresAtUtc,
    DateTime? RevokedAtUtc,
    bool IsCurrent);

public interface ITokenAndSessionService
{
    Task<IssuedTokenPair> CreateClinicSessionAsync(
        ClinicUser user,
        Clinic clinic,
        string? deviceInfo,
        string? ipAddress,
        CancellationToken ct = default);

    Task<IssuedTokenPair> CreatePatientSessionAsync(
        PatientAccount account,
        string? deviceInfo,
        string? ipAddress,
        CancellationToken ct = default);

    Task<IssuedTokenPair> CreateSuperAdminSessionAsync(
        SuperAdminAccount admin,
        string? deviceInfo,
        string? ipAddress,
        CancellationToken ct = default);

    Task<RefreshTokenResult> RefreshSessionAsync(
        string rawRefreshToken,
        string? deviceInfo,
        string? ipAddress,
        CancellationToken ct = default);

    Task<bool> IsAccessTokenSessionValidAsync(
        Guid sessionId,
        string actorType,
        int actorId,
        DateTime? issuedAtUtc,
        string? requestPath = null,
        CancellationToken ct = default);

    Task<bool> RevokeSessionByIdAsync(
        Guid sessionId,
        string actorType,
        int actorId,
        string reason,
        bool isSuperAdminOverride = false,
        CancellationToken ct = default);

    Task<int> RevokeAllSessionsForActorAsync(
        string actorType,
        int actorId,
        string reason,
        Guid? exceptSessionId = null,
        CancellationToken ct = default);

    Task<int> RevokeAllSessionsForClinicAsync(
        int clinicId,
        string reason,
        CancellationToken ct = default);

    Task<List<ActiveSessionDto>> GetActorSessionsAsync(
        string actorType,
        int actorId,
        Guid? currentSessionId,
        CancellationToken ct = default);
}

public sealed class TokenAndSessionService : ITokenAndSessionService
{
    public const string Issuer = "MawaidiClinics.Api";
    public const string ClinicPortalAudience = "MawaidiClinicPortal";
    public const string PatientAudience = "MawaidiPatientApp";
    public const string SuperAdminAudience = "MawaidiSuperAdmin";

    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly IJordanTimeProvider _timeProvider;
    private readonly IAuditLogService _audit;

    public TokenAndSessionService(
        AppDbContext db,
        IConfiguration config,
        IJordanTimeProvider timeProvider,
        IAuditLogService audit)
    {
        _db = db;
        _config = config;
        _timeProvider = timeProvider;
        _audit = audit;
    }

    public Task<IssuedTokenPair> CreateClinicSessionAsync(
        ClinicUser user,
        Clinic clinic,
        string? deviceInfo,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var claims = BuildClinicClaims(user, clinic);
        return CreateSessionCoreAsync(
            SecurityActorTypes.ClinicUser,
            user.Id,
            clinic.Id,
            user.Role,
            ClinicPortalAudience,
            claims,
            GetAccessLifetimeMinutes("Jwt:ClinicAccessMinutes", 15),
            GetRefreshLifetimeHours("Jwt:ClinicRefreshHours", 24 * 7),
            deviceInfo,
            ipAddress,
            ct);
    }

    public Task<IssuedTokenPair> CreatePatientSessionAsync(
        PatientAccount account,
        string? deviceInfo,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var claims = BuildPatientClaims(account);
        return CreateSessionCoreAsync(
            SecurityActorTypes.Patient,
            account.Id,
            null,
            "Patient",
            PatientAudience,
            claims,
            GetAccessLifetimeMinutes("Jwt:PatientAccessMinutes", 30),
            GetRefreshLifetimeHours("Jwt:PatientRefreshHours", 24 * 30),
            deviceInfo,
            ipAddress,
            ct);
    }

    public Task<IssuedTokenPair> CreateSuperAdminSessionAsync(
        SuperAdminAccount admin,
        string? deviceInfo,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var claims = BuildSuperAdminClaims(admin);
        return CreateSessionCoreAsync(
            SecurityActorTypes.SuperAdmin,
            admin.Id,
            null,
            "SuperAdmin",
            SuperAdminAudience,
            claims,
            GetAccessLifetimeMinutes("Jwt:AdminAccessMinutes", 15),
            GetRefreshLifetimeHours("Jwt:AdminRefreshHours", 12),
            deviceInfo,
            ipAddress,
            ct);
    }

    public async Task<RefreshTokenResult> RefreshSessionAsync(
        string rawRefreshToken,
        string? deviceInfo,
        string? ipAddress,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            return new RefreshTokenResult(
                false, StatusCodes.Status401Unauthorized, "INVALID_REFRESH_TOKEN", "رمز التحديث غير صالح", null, null);
        }

        var tokenHash = ComputeSha256Hex(rawRefreshToken.Trim());
        var preLookup = await _db.AuthRefreshTokens
            .AsNoTracking()
            .Where(t => t.TokenHash == tokenHash)
            .Select(t => new { t.Id, t.SessionId })
            .FirstOrDefaultAsync(ct);

        if (preLookup == null)
        {
            await _audit.LogAsync(
                SecurityActorTypes.Anonymous, "0", null,
                "TokenRefresh", "AuthRefreshToken", "Unknown",
                "Failed", new { reason = "TokenNotFound", ipAddress }, ct);
            return new RefreshTokenResult(
                false, StatusCodes.Status401Unauthorized, "INVALID_REFRESH_TOKEN", "رمز التحديث غير صالح أو منتهي", null, null);
        }

        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();

            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await AcquireSessionLockAsync(preLookup.SessionId, ct);

            var utcNow = _timeProvider.UtcNow;
            var tokenEntity = await _db.AuthRefreshTokens
                .Include(t => t.Session)
                .FirstOrDefaultAsync(t => t.Id == preLookup.Id, ct);

            if (tokenEntity?.Session == null)
            {
                await tx.RollbackAsync(ct);
                return new RefreshTokenResult(
                    false, StatusCodes.Status401Unauthorized, "INVALID_REFRESH_TOKEN", "الجلسة غير موجودة", null, null);
            }

            var session = tokenEntity.Session;

            // REUSE DETECTION: If this token was already used or explicitly revoked, compromise entire session
            if (tokenEntity.UsedAtUtc != null || tokenEntity.RevokedAtUtc != null)
            {
                session.Status = SessionStatus.Compromised;
                session.RevokedAtUtc = utcNow;
                session.RevocationReason = "RefreshTokenReuseDetected";

                var familyTokens = await _db.AuthRefreshTokens
                    .Where(t => t.SessionId == session.Id && t.RevokedAtUtc == null)
                    .ToListAsync(ct);
                foreach (var ft in familyTokens)
                    ft.RevokedAtUtc = utcNow;

                _audit.EnqueueAuditEntry(
                    session.ActorType,
                    session.ActorId.ToString(),
                    session.ClinicId,
                    "RefreshTokenReuseDetected",
                    "AuthSession",
                    session.Id.ToString(),
                    "Denied",
                    new { compromisedTokenId = tokenEntity.Id, ipAddress });

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                return new RefreshTokenResult(
                    false,
                    StatusCodes.Status401Unauthorized,
                    "REFRESH_TOKEN_REUSED",
                    "تم اكتشاف محاولة إعادة استخدام رمز تحديث سابق؛ تم إغلاق الجلسة لحماية حسابك",
                    null,
                    session);
            }

            if (session.Status != SessionStatus.Active || session.RevokedAtUtc != null ||
                session.ExpiresAtUtc <= utcNow || tokenEntity.ExpiresAtUtc <= utcNow)
            {
                if (session.Status == SessionStatus.Active && (session.ExpiresAtUtc <= utcNow || tokenEntity.ExpiresAtUtc <= utcNow))
                    session.Status = SessionStatus.Expired;

                _audit.EnqueueAuditEntry(
                    session.ActorType,
                    session.ActorId.ToString(),
                    session.ClinicId,
                    "TokenRefreshRejected",
                    "AuthSession",
                    session.Id.ToString(),
                    "Failed",
                    new { status = session.Status.ToString(), ipAddress });

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                return new RefreshTokenResult(
                    false,
                    StatusCodes.Status401Unauthorized,
                    "SESSION_EXPIRED_OR_REVOKED",
                    "انتهت صلاحية الجلسة أو تم إبطالها، يرجى تسجيل الدخول مجدداً",
                    null,
                    session);
            }

            // Re-validate actor account state & rebuild fresh claims
            var (actorActive, audience, freshClaims, resolvedRole, resolvedClinicId, passwordChangedAtUtc) =
                await ResolveActorClaimsForRefreshAsync(session, ct);

            if (!actorActive || (passwordChangedAtUtc.HasValue && passwordChangedAtUtc.Value > tokenEntity.CreatedAtUtc.AddSeconds(1)))
            {
                session.Status = SessionStatus.Revoked;
                session.RevokedAtUtc = utcNow;
                session.RevocationReason = !actorActive ? "AccountDisabled" : "PasswordChanged";
                tokenEntity.RevokedAtUtc = utcNow;

                _audit.EnqueueAuditEntry(
                    session.ActorType,
                    session.ActorId.ToString(),
                    session.ClinicId,
                    "TokenRefreshRejected",
                    "AuthSession",
                    session.Id.ToString(),
                    "Denied",
                    new { reason = session.RevocationReason, ipAddress });

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                return new RefreshTokenResult(
                    false,
                    StatusCodes.Status401Unauthorized,
                    "ACCOUNT_DISABLED_OR_CHANGED",
                    "الحساب معطل أو تم تغيير كلمة المرور، يرجى تسجيل الدخول مجدداً",
                    null,
                    session);
            }

            var accessMinutes = session.ActorType switch
            {
                SecurityActorTypes.SuperAdmin => GetAccessLifetimeMinutes("Jwt:AdminAccessMinutes", 15),
                SecurityActorTypes.Patient => GetAccessLifetimeMinutes("Jwt:PatientAccessMinutes", 30),
                _ => GetAccessLifetimeMinutes("Jwt:ClinicAccessMinutes", 15)
            };
            var refreshHours = session.ActorType switch
            {
                SecurityActorTypes.SuperAdmin => GetRefreshLifetimeHours("Jwt:AdminRefreshHours", 12),
                SecurityActorTypes.Patient => GetRefreshLifetimeHours("Jwt:PatientRefreshHours", 24 * 30),
                _ => GetRefreshLifetimeHours("Jwt:ClinicRefreshHours", 24 * 7)
            };

            var newRawRefresh = GenerateSecureToken();
            var newTokenHash = ComputeSha256Hex(newRawRefresh);
            var refreshExpiresAt = utcNow.AddHours(refreshHours);
            var accessExpiresAt = utcNow.AddMinutes(accessMinutes);

            var nextToken = new AuthRefreshToken
            {
                Id = Guid.NewGuid(),
                SessionId = session.Id,
                TokenHash = newTokenHash,
                CreatedAtUtc = utcNow,
                ExpiresAtUtc = refreshExpiresAt
            };

            tokenEntity.UsedAtUtc = utcNow;
            tokenEntity.ReplacedByTokenId = nextToken.Id;

            session.CurrentTokenHash = newTokenHash;
            session.Role = resolvedRole;
            session.ClinicId = resolvedClinicId;
            session.LastUsedAtUtc = utcNow;
            session.ExpiresAtUtc = refreshExpiresAt;
            if (!string.IsNullOrWhiteSpace(deviceInfo))
                session.DeviceInfo = Truncate(deviceInfo.Trim(), 200);
            if (!string.IsNullOrWhiteSpace(ipAddress))
                session.IpAddress = Truncate(ipAddress.Trim(), 64);

            _db.AuthRefreshTokens.Add(nextToken);
            _audit.EnqueueAuditEntry(
                session.ActorType,
                session.ActorId.ToString(),
                session.ClinicId,
                "TokenRefreshed",
                "AuthSession",
                session.Id.ToString(),
                "Success",
                new { tokenId = nextToken.Id });

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            var accessToken = WriteJwt(session.Id, session.ActorType, session.ActorId, audience, freshClaims, utcNow, accessExpiresAt);
            return new RefreshTokenResult(
                true,
                StatusCodes.Status200OK,
                null,
                null,
                new IssuedTokenPair(accessToken, newRawRefresh, session.Id, accessExpiresAt, refreshExpiresAt),
                session);
        });
    }

    public async Task<bool> IsAccessTokenSessionValidAsync(
        Guid sessionId,
        string actorType,
        int actorId,
        DateTime? issuedAtUtc,
        string? requestPath = null,
        CancellationToken ct = default)
    {
        var utcNow = _timeProvider.UtcNow;
        var session = await _db.AuthSessions
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.ActorType == actorType && s.ActorId == actorId, ct);

        if (session == null || session.Status != SessionStatus.Active ||
            session.RevokedAtUtc != null || session.ExpiresAtUtc <= utcNow)
        {
            return false;
        }

        switch (actorType)
        {
            case SecurityActorTypes.ClinicUser:
            {
                var u = await _db.ClinicUsers
                    .AsNoTracking()
                    .IgnoreQueryFilters()
                    .Include(x => x.Clinic)
                    .FirstOrDefaultAsync(x => x.Id == actorId, ct);
                if (u == null || !u.IsActive || u.Clinic == null || !u.Clinic.IsActive)
                    return false;
                if (u.PasswordChangedAtUtc.HasValue && issuedAtUtc.HasValue &&
                    u.PasswordChangedAtUtc.Value > issuedAtUtc.Value.AddSeconds(2))
                    return false;
                return true;
            }
            case SecurityActorTypes.Patient:
            {
                var p = await _db.PatientAccounts
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == actorId, ct);
                if (p == null || !p.IsActive)
                    return false;
                if (p.PasswordChangedAtUtc.HasValue && issuedAtUtc.HasValue &&
                    p.PasswordChangedAtUtc.Value > issuedAtUtc.Value.AddSeconds(2))
                    return false;
                return true;
            }
            case SecurityActorTypes.SuperAdmin:
            {
                var a = await _db.SuperAdminAccounts
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == actorId, ct);
                if (a == null || !a.IsActive)
                    return false;
                if (a.PasswordChangedAtUtc.HasValue && issuedAtUtc.HasValue &&
                    a.PasswordChangedAtUtc.Value > issuedAtUtc.Value.AddSeconds(2))
                    return false;
                if (a.MustChangePassword && !string.IsNullOrWhiteSpace(requestPath))
                {
                    var allowed = requestPath.Equals("/api/v1/auth/change-password", StringComparison.OrdinalIgnoreCase)
                               || requestPath.Equals("/api/v1/auth/logout", StringComparison.OrdinalIgnoreCase)
                               || requestPath.Equals("/api/v1/auth/logout-all", StringComparison.OrdinalIgnoreCase)
                               || requestPath.Equals("/api/v1/auth/refresh", StringComparison.OrdinalIgnoreCase);
                    if (!allowed)
                        return false;
                }
                return true;
            }
            default:
                return false;
        }
    }

    public async Task<bool> RevokeSessionByIdAsync(
        Guid sessionId,
        string actorType,
        int actorId,
        string reason,
        bool isSuperAdminOverride = false,
        CancellationToken ct = default)
    {
        var session = await _db.AuthSessions
            .Include(s => s.RefreshTokens)
            .FirstOrDefaultAsync(s => s.Id == sessionId, ct);

        if (session == null)
            return false;

        if (!isSuperAdminOverride &&
            (!string.Equals(session.ActorType, actorType, StringComparison.Ordinal) || session.ActorId != actorId))
        {
            return false;
        }

        var utcNow = _timeProvider.UtcNow;
        if (session.Status == SessionStatus.Active)
        {
            session.Status = SessionStatus.Revoked;
            session.RevokedAtUtc = utcNow;
            session.RevocationReason = Truncate(reason, 200);
        }

        foreach (var rt in session.RefreshTokens.Where(t => t.RevokedAtUtc == null))
            rt.RevokedAtUtc = utcNow;

        _audit.EnqueueAuditEntry(
            isSuperAdminOverride ? SecurityActorTypes.SuperAdmin : actorType,
            actorId.ToString(),
            session.ClinicId,
            "SessionRevoked",
            "AuthSession",
            session.Id.ToString(),
            "Success",
            new { reason, targetActorType = session.ActorType, targetActorId = session.ActorId });

        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<int> RevokeAllSessionsForActorAsync(
        string actorType,
        int actorId,
        string reason,
        Guid? exceptSessionId = null,
        CancellationToken ct = default)
    {
        var utcNow = _timeProvider.UtcNow;
        var sessions = await _db.AuthSessions
            .Include(s => s.RefreshTokens)
            .Where(s => s.ActorType == actorType && s.ActorId == actorId && s.Status == SessionStatus.Active)
            .ToListAsync(ct);

        if (exceptSessionId.HasValue)
            sessions = sessions.Where(s => s.Id != exceptSessionId.Value).ToList();

        foreach (var session in sessions)
        {
            session.Status = SessionStatus.Revoked;
            session.RevokedAtUtc = utcNow;
            session.RevocationReason = Truncate(reason, 200);
            foreach (var rt in session.RefreshTokens.Where(t => t.RevokedAtUtc == null))
                rt.RevokedAtUtc = utcNow;
        }

        if (sessions.Count > 0)
        {
            _audit.EnqueueAuditEntry(
                actorType,
                actorId.ToString(),
                sessions[0].ClinicId,
                "AllSessionsRevoked",
                actorType,
                actorId.ToString(),
                "Success",
                new { count = sessions.Count, reason });
            await _db.SaveChangesAsync(ct);
        }

        return sessions.Count;
    }

    public async Task<int> RevokeAllSessionsForClinicAsync(
        int clinicId,
        string reason,
        CancellationToken ct = default)
    {
        var utcNow = _timeProvider.UtcNow;
        var sessions = await _db.AuthSessions
            .Include(s => s.RefreshTokens)
            .Where(s => s.ActorType == SecurityActorTypes.ClinicUser && s.ClinicId == clinicId && s.Status == SessionStatus.Active)
            .ToListAsync(ct);

        foreach (var s in sessions)
        {
            s.Status = SessionStatus.Revoked;
            s.RevokedAtUtc = utcNow;
            s.RevocationReason = Truncate(reason, 200);
            foreach (var rt in s.RefreshTokens.Where(t => t.RevokedAtUtc == null))
                rt.RevokedAtUtc = utcNow;
        }

        if (sessions.Count > 0)
            await _db.SaveChangesAsync(ct);

        return sessions.Count;
    }

    public async Task<List<ActiveSessionDto>> GetActorSessionsAsync(
        string actorType,
        int actorId,
        Guid? currentSessionId,
        CancellationToken ct = default)
    {
        var items = await _db.AuthSessions
            .AsNoTracking()
            .Where(s => s.ActorType == actorType && s.ActorId == actorId)
            .OrderByDescending(s => s.LastUsedAtUtc)
            .Take(25)
            .ToListAsync(ct);

        return items.Select(s => new ActiveSessionDto(
            s.Id,
            s.ActorType,
            s.Role,
            s.ClinicId,
            s.DeviceInfo,
            s.IpAddress,
            s.Status.ToString(),
            s.CreatedAtUtc,
            s.LastUsedAtUtc,
            s.ExpiresAtUtc,
            s.RevokedAtUtc,
            currentSessionId.HasValue && s.Id == currentSessionId.Value)).ToList();
    }

    public static string ComputeSha256Hex(string raw)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private async Task<IssuedTokenPair> CreateSessionCoreAsync(
        string actorType,
        int actorId,
        int? clinicId,
        string role,
        string audience,
        List<Claim> baseClaims,
        int accessMinutes,
        int refreshHours,
        string? deviceInfo,
        string? ipAddress,
        CancellationToken ct)
    {
        var utcNow = _timeProvider.UtcNow;
        var sessionId = Guid.NewGuid();
        var rawRefresh = GenerateSecureToken();
        var tokenHash = ComputeSha256Hex(rawRefresh);
        var refreshExpiresAt = utcNow.AddHours(refreshHours);
        var accessExpiresAt = utcNow.AddMinutes(accessMinutes);

        var session = new AuthSession
        {
            Id = sessionId,
            ActorType = actorType,
            ActorId = actorId,
            ClinicId = clinicId,
            Role = role,
            TokenFamilyId = Guid.NewGuid(),
            CurrentTokenHash = tokenHash,
            DeviceInfo = string.IsNullOrWhiteSpace(deviceInfo) ? null : Truncate(deviceInfo.Trim(), 200),
            IpAddress = string.IsNullOrWhiteSpace(ipAddress) ? null : Truncate(ipAddress.Trim(), 64),
            Status = SessionStatus.Active,
            CreatedAtUtc = utcNow,
            ExpiresAtUtc = refreshExpiresAt,
            LastUsedAtUtc = utcNow
        };

        var refreshToken = new AuthRefreshToken
        {
            Id = Guid.NewGuid(),
            SessionId = sessionId,
            TokenHash = tokenHash,
            CreatedAtUtc = utcNow,
            ExpiresAtUtc = refreshExpiresAt
        };

        _db.AuthSessions.Add(session);
        _db.AuthRefreshTokens.Add(refreshToken);
        await _db.SaveChangesAsync(ct);

        var accessToken = WriteJwt(sessionId, actorType, actorId, audience, baseClaims, utcNow, accessExpiresAt);
        return new IssuedTokenPair(accessToken, rawRefresh, sessionId, accessExpiresAt, refreshExpiresAt);
    }

    private string WriteJwt(
        Guid sessionId,
        string actorType,
        int actorId,
        string audience,
        List<Claim> baseClaims,
        DateTime utcNow,
        DateTime expiresAtUtc)
    {
        var jwtKey = _config["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
            throw new InvalidOperationException("Jwt:Key is not configured or shorter than 32 bytes.");

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>(baseClaims)
        {
            new(JwtRegisteredClaimNames.Sub, actorId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(JwtRegisteredClaimNames.Iat, new DateTimeOffset(utcNow).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
            new("sid", sessionId.ToString()),
            new("actorType", actorType)
        };

        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: audience,
            claims: claims,
            notBefore: utcNow.AddSeconds(-5),
            expires: expiresAtUtc,
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private async Task<(bool IsActive, string Audience, List<Claim> Claims, string Role, int? ClinicId, DateTime? PasswordChangedAtUtc)>
        ResolveActorClaimsForRefreshAsync(AuthSession session, CancellationToken ct)
    {
        switch (session.ActorType)
        {
            case SecurityActorTypes.ClinicUser:
            {
                var u = await _db.ClinicUsers
                    .AsNoTracking()
                    .IgnoreQueryFilters()
                    .Include(x => x.Clinic)
                    .FirstOrDefaultAsync(x => x.Id == session.ActorId, ct);
                if (u == null || !u.IsActive || u.Clinic == null || !u.Clinic.IsActive)
                    return (false, ClinicPortalAudience, new List<Claim>(), session.Role, session.ClinicId, null);

                return (true, ClinicPortalAudience, BuildClinicClaims(u, u.Clinic), u.Role, u.ClinicId, u.PasswordChangedAtUtc);
            }
            case SecurityActorTypes.Patient:
            {
                var p = await _db.PatientAccounts
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == session.ActorId, ct);
                if (p == null || !p.IsActive)
                    return (false, PatientAudience, new List<Claim>(), "Patient", null, null);

                return (true, PatientAudience, BuildPatientClaims(p), "Patient", null, p.PasswordChangedAtUtc);
            }
            case SecurityActorTypes.SuperAdmin:
            {
                var a = await _db.SuperAdminAccounts
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == session.ActorId, ct);
                if (a == null || !a.IsActive)
                    return (false, SuperAdminAudience, new List<Claim>(), "SuperAdmin", null, null);

                return (true, SuperAdminAudience, BuildSuperAdminClaims(a), "SuperAdmin", null, a.PasswordChangedAtUtc);
            }
            default:
                return (false, ClinicPortalAudience, new List<Claim>(), session.Role, session.ClinicId, null);
        }
    }

    private static List<Claim> BuildClinicClaims(ClinicUser user, Clinic clinic) =>
    [
        new(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new("clinicId", clinic.Id.ToString()),
        new("clinicCode", clinic.ClinicCode),
        new("clinicNameAr", clinic.NameAr),
        new("clinicUserId", user.Id.ToString()),
        new("fullName", user.FullName),
        new(ClaimTypes.Name, user.FullName),
        new(ClaimTypes.Role, user.Role)
    ];

    private static List<Claim> BuildPatientClaims(PatientAccount acc) =>
    [
        new(ClaimTypes.NameIdentifier, acc.Id.ToString()),
        new("patientId", acc.Id.ToString()),
        new("patientPhone", acc.Phone),
        new(ClaimTypes.Name, acc.FullName),
        new(ClaimTypes.Role, "Patient")
    ];

    private static List<Claim> BuildSuperAdminClaims(SuperAdminAccount admin) =>
    [
        new(ClaimTypes.NameIdentifier, admin.Id.ToString()),
        new("superAdminId", admin.Id.ToString()),
        new("fullName", admin.FullName),
        new(ClaimTypes.Name, admin.Username),
        new(ClaimTypes.Role, "SuperAdmin")
    ];

    private async Task AcquireSessionLockAsync(Guid sessionId, CancellationToken ct)
    {
        if (!_db.Database.IsSqlServer())
            return;

        var conn = _db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
            await conn.OpenAsync(ct);

        var currentTx = _db.Database.CurrentTransaction?.GetDbTransaction();
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = currentTx;
        cmd.CommandText = "EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;";

        var resParam = cmd.CreateParameter();
        resParam.ParameterName = "@result";
        resParam.DbType = DbType.Int32;
        resParam.Direction = ParameterDirection.Output;
        cmd.Parameters.Add(resParam);

        var nameParam = cmd.CreateParameter();
        nameParam.ParameterName = "@resource";
        nameParam.DbType = DbType.String;
        nameParam.Size = 255;
        nameParam.Value = $"mawaidi:session:{sessionId:N}";
        cmd.Parameters.Add(nameParam);

        await cmd.ExecuteNonQueryAsync(ct);
        var lockResult = resParam.Value is int i ? i : Convert.ToInt32(resParam.Value);
        if (lockResult < 0)
            throw new TimeoutException($"Unable to acquire session refresh lock (sp_getapplock={lockResult}).");
    }

    private int GetAccessLifetimeMinutes(string key, int defaultValue)
        => Math.Clamp(_config.GetValue<int?>(key) ?? defaultValue, 1, 240);

    private int GetRefreshLifetimeHours(string key, int defaultValue)
        => Math.Clamp(_config.GetValue<int?>(key) ?? defaultValue, 1, 24 * 90);

    private static string GenerateSecureToken()
        => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    private static string Truncate(string val, int maxLen)
        => val.Length <= maxLen ? val : val[..maxLen];
}
