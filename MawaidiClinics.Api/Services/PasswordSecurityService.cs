using System.Text.RegularExpressions;

namespace MawaidiClinics.Api.Services;

public record PasswordPolicyResult(bool IsValid, string? ErrorMessageAr)
{
    public static PasswordPolicyResult Valid() => new(true, null);
    public static PasswordPolicyResult Fail(string messageAr) => new(false, messageAr);
}

public interface IPasswordSecurityService
{
    int WorkFactor { get; }
    string HashPassword(string password);
    bool VerifyAndNeedsRehash(string password, string? storedHash, out string? upgradedHash);
    PasswordPolicyResult ValidatePasswordStrength(string? password);
    bool IsLockedOut(DateTime? lockoutEndUtc, DateTime utcNow);
    bool RecordFailedAttempt(ref int failedCount, ref DateTime? lockoutEndUtc, DateTime utcNow);
    void ResetLockout(ref int failedCount, ref DateTime? lockoutEndUtc);
}

public sealed class PasswordSecurityService : IPasswordSecurityService
{
    public const int DefaultWorkFactor = 12;
    public const int MaxFailedLoginAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public int WorkFactor => DefaultWorkFactor;

    public string HashPassword(string password)
    {
        if (string.IsNullOrEmpty(password))
            throw new ArgumentException("Password cannot be empty.", nameof(password));

        return BCrypt.Net.BCrypt.HashPassword(password, workFactor: WorkFactor);
    }

    public bool VerifyAndNeedsRehash(string password, string? storedHash, out string? upgradedHash)
    {
        upgradedHash = null;
        if (string.IsNullOrEmpty(password) || string.IsNullOrWhiteSpace(storedHash))
            return false;

        try
        {
            var verified = BCrypt.Net.BCrypt.Verify(password, storedHash);
            if (!verified)
                return false;

            if (BCrypt.Net.BCrypt.PasswordNeedsRehash(storedHash, WorkFactor))
            {
                upgradedHash = HashPassword(password);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    public PasswordPolicyResult ValidatePasswordStrength(string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
            return PasswordPolicyResult.Fail("كلمة المرور مطلوبة");

        if (password.Length < 8 || password.Length > 128)
            return PasswordPolicyResult.Fail("يجب أن تكون كلمة المرور بين 8 و128 حرفاً");

        if (!Regex.IsMatch(password, @"[A-Za-z\u0600-\u06FF]"))
            return PasswordPolicyResult.Fail("يجب أن تحتوي كلمة المرور على حرف واحد على الأقل");

        if (!Regex.IsMatch(password, @"\d"))
            return PasswordPolicyResult.Fail("يجب أن تحتوي كلمة المرور على رقم واحد على الأقل");

        if (password.Any(char.IsControl))
            return PasswordPolicyResult.Fail("كلمة المرور تحتوي على أحرف غير صالحة");

        return PasswordPolicyResult.Valid();
    }

    public bool IsLockedOut(DateTime? lockoutEndUtc, DateTime utcNow)
        => lockoutEndUtc.HasValue && lockoutEndUtc.Value > utcNow;

    public bool RecordFailedAttempt(ref int failedCount, ref DateTime? lockoutEndUtc, DateTime utcNow)
    {
        failedCount++;
        if (failedCount >= MaxFailedLoginAttempts)
        {
            lockoutEndUtc = utcNow.Add(LockoutDuration);
            return true;
        }
        return false;
    }

    public void ResetLockout(ref int failedCount, ref DateTime? lockoutEndUtc)
    {
        failedCount = 0;
        lockoutEndUtc = null;
    }
}
