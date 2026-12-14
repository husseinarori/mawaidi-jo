using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Services;

public record ClinicAuthAttemptResult(
    ClinicUser? User,
    Clinic? Clinic,
    int StatusCode,
    string? ErrorMessage);

public interface IClinicAuthService
{
    Task<ClinicAuthAttemptResult> AuthenticateAsync(
        string? identifier,
        string password,
        string? ipAddress,
        CancellationToken ct = default);
}

public sealed class ClinicAuthService : IClinicAuthService
{
    private readonly AppDbContext _db;
    private readonly IPasswordSecurityService _passwords;
    private readonly IAuditLogService _audit;
    private readonly IJordanTimeProvider _timeProvider;

    public ClinicAuthService(
        AppDbContext db,
        IPasswordSecurityService passwords,
        IAuditLogService audit,
        IJordanTimeProvider timeProvider)
    {
        _db = db;
        _passwords = passwords;
        _audit = audit;
        _timeProvider = timeProvider;
    }

    public async Task<ClinicAuthAttemptResult> AuthenticateAsync(
        string? identifier,
        string password,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var key = (identifier ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(password))
        {
            return new ClinicAuthAttemptResult(
                null,
                null,
                StatusCodes.Status400BadRequest,
                "يرجى إدخال اسم المستخدم أو رمز العيادة وكلمة المرور");
        }

        var utcNow = _timeProvider.UtcNow;
        var lower = key.ToLowerInvariant();
        var user = await _db.ClinicUsers
            .IgnoreQueryFilters()
            .Include(u => u.Clinic)
            .FirstOrDefaultAsync(u => u.UsernameOrEmail.ToLower() == lower, ct);

        if (user == null)
        {
            var maskedId = TokenAndSessionService.ComputeSha256Hex(key)[..12];
            await _audit.LogAsync(
                SecurityActorTypes.Anonymous, $"anon_{maskedId}", null,
                "ClinicLoginFailed", "ClinicUser", $"hash_{maskedId}", "Failed",
                new { reason = "InvalidCredentials", ipAddress }, ct);
            return new ClinicAuthAttemptResult(
                null,
                null,
                StatusCodes.Status401Unauthorized,
                "اسم المستخدم أو كلمة المرور غير صحيحة");
        }

        if (!user.IsActive)
        {
            await _audit.LogAsync(
                SecurityActorTypes.ClinicUser, user.Id.ToString(), user.ClinicId,
                "ClinicLoginFailed", "ClinicUser", user.Id.ToString(), "Denied",
                new { reason = "AccountDisabled", ipAddress }, ct);
            return new ClinicAuthAttemptResult(
                null,
                null,
                StatusCodes.Status403Forbidden,
                "تم إيقاف هذا الحساب، يرجى مراجعة مدير العيادة");
        }

        if (user.Clinic == null || !user.Clinic.IsActive)
        {
            await _audit.LogAsync(
                SecurityActorTypes.ClinicUser, user.Id.ToString(), user.ClinicId,
                "ClinicLoginFailed", "ClinicUser", user.Id.ToString(), "Denied",
                new { reason = "ClinicDisabled", ipAddress }, ct);
            return new ClinicAuthAttemptResult(
                null,
                null,
                StatusCodes.Status403Forbidden,
                "العيادة غير مفعلة حالياً");
        }

        if (_passwords.IsLockedOut(user.LockoutEndUtc, utcNow))
        {
            await _audit.LogAsync(
                SecurityActorTypes.ClinicUser, user.Id.ToString(), user.ClinicId,
                "ClinicLoginLockedOut", "ClinicUser", user.Id.ToString(), "LockedOut",
                new { lockoutEndUtc = user.LockoutEndUtc, ipAddress }, ct);
            return new ClinicAuthAttemptResult(
                null,
                null,
                StatusCodes.Status423Locked,
                "تم قفل الحساب مؤقتاً بسبب تكرار محاولات الدخول الفاشلة. يرجى المحاولة لاحقاً");
        }

        if (!_passwords.VerifyAndNeedsRehash(password, user.PasswordHash, out var upgradedHash))
        {
            var failed = user.FailedLoginCount;
            var lockoutEnd = user.LockoutEndUtc;
            var lockedNow = _passwords.RecordFailedAttempt(ref failed, ref lockoutEnd, utcNow);
            user.FailedLoginCount = failed;
            user.LockoutEndUtc = lockoutEnd;
            await _db.SaveChangesAsync(ct);

            await _audit.LogAsync(
                SecurityActorTypes.ClinicUser, user.Id.ToString(), user.ClinicId,
                lockedNow ? "AccountLockedOut" : "ClinicLoginFailed",
                "ClinicUser", user.Id.ToString(),
                lockedNow ? "LockedOut" : "Failed",
                new { failedCount = failed, ipAddress }, ct);

            return lockedNow
                ? new ClinicAuthAttemptResult(
                    null,
                    null,
                    StatusCodes.Status423Locked,
                    "تم قفل الحساب مؤقتاً بسبب تكرار محاولات الدخول الفاشلة")
                : new ClinicAuthAttemptResult(
                    null,
                    null,
                    StatusCodes.Status401Unauthorized,
                    "اسم المستخدم أو كلمة المرور غير صحيحة");
        }

        var f = user.FailedLoginCount;
        var l = user.LockoutEndUtc;
        _passwords.ResetLockout(ref f, ref l);
        user.FailedLoginCount = f;
        user.LockoutEndUtc = l;
        user.LastLoginAtUtc = utcNow;
        if (upgradedHash != null)
            user.PasswordHash = upgradedHash;

        await _db.SaveChangesAsync(ct);
        return new ClinicAuthAttemptResult(user, user.Clinic, StatusCodes.Status200OK, null);
    }
}
