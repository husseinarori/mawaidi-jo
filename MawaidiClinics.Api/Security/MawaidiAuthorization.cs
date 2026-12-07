using System.Security.Claims;
using MawaidiClinics.Api.Models;

namespace MawaidiClinics.Api.Security;

public static class MawaidiPolicies
{
    public const string ClinicPortalAccess = "ClinicPortalAccess";
    public const string ClinicOwnerOnly = "ClinicOwnerOnly";
    public const string ClinicAppointmentsManage = "ClinicAppointmentsManage";
    public const string PatientOnly = "PatientOnly";
    public const string SuperAdminOnly = "SuperAdminOnly";
}

public static class MawaidiRateLimitPolicies
{
    public const string AuthLogin = "auth-login";
    public const string AuthRefresh = "auth-refresh";
    public const string AuthRegister = "auth-register";
    public const string BookingWrite = "booking-write";
    public const string SlotsRead = "slots-read";
    public const string AdminApi = "admin-api";
}

public interface ITenantContext
{
    int? ScopedClinicId { get; }
}

public sealed class HttpTenantContext : ITenantContext
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpTenantContext(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public int? ScopedClinicId
    {
        get
        {
            var user = _httpContextAccessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
                return null;

            var actorType = user.FindFirst("actorType")?.Value;
            if (!string.Equals(actorType, SecurityActorTypes.ClinicUser, StringComparison.Ordinal))
                return null;

            var claim = user.FindFirst("clinicId")?.Value;
            return int.TryParse(claim, out var id) && id > 0 ? id : null;
        }
    }
}

public static class ClaimsPrincipalExtensions
{
    public static string? GetActorType(this ClaimsPrincipal user)
        => user.FindFirst("actorType")?.Value;

    public static int? GetClinicId(this ClaimsPrincipal user)
    {
        if (!string.Equals(user.GetActorType(), SecurityActorTypes.ClinicUser, StringComparison.Ordinal) &&
            !user.HasClaim(c => c.Type == "clinicId"))
            return null;

        var raw = user.FindFirst("clinicId")?.Value;
        return int.TryParse(raw, out var id) && id > 0 ? id : null;
    }

    public static int? GetClinicUserId(this ClaimsPrincipal user)
    {
        var raw = user.FindFirst("clinicUserId")?.Value;
        return int.TryParse(raw, out var id) && id > 0 ? id : null;
    }

    public static int? GetPatientId(this ClaimsPrincipal user)
    {
        var raw = user.FindFirst("patientId")?.Value;
        return int.TryParse(raw, out var id) && id > 0 ? id : null;
    }

    public static string? GetPatientPhone(this ClaimsPrincipal user)
        => user.FindFirst("patientPhone")?.Value?.Trim();

    public static Guid? GetSessionId(this ClaimsPrincipal user)
    {
        var raw = user.FindFirst("sid")?.Value;
        return Guid.TryParse(raw, out var sid) ? sid : null;
    }

    public static int? GetActorNumericId(this ClaimsPrincipal user)
    {
        var raw = user.FindFirst(ClaimTypes.NameIdentifier)?.Value
               ?? user.FindFirst("sub")?.Value;
        return int.TryParse(raw, out var id) && id > 0 ? id : null;
    }
}
