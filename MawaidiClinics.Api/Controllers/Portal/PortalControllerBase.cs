using System.Security.Claims;
using MawaidiClinics.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MawaidiClinics.Api.Controllers.Portal;

[ApiController]
[Route("api/v1/portal")]
[Authorize(Policy = MawaidiPolicies.ClinicPortalAccess)]
public abstract class PortalControllerBase : ControllerBase
{
    protected int? GetClinicId()
    {
        var claim = User.FindFirst("clinicId")?.Value;
        return int.TryParse(claim, out var id) ? id : null;
    }

    protected int? GetClinicUserId()
    {
        var claim = User.FindFirst("clinicUserId")?.Value;
        return int.TryParse(claim, out var id) ? id : null;
    }

    protected string GetCurrentRole()
    {
        var role = User.FindFirst(ClaimTypes.Role)?.Value ?? "ClinicOwner";
        return role == "ClinicAdmin" ? "ClinicOwner" : role;
    }

    protected string GetCurrentFullName()
    {
        return User.FindFirst("fullName")?.Value
            ?? User.Identity?.Name
            ?? User.FindFirst("clinicNameAr")?.Value
            ?? "Clinic User";
    }

    protected string GetActingUserLabel() => $"{GetCurrentRole()}: {GetCurrentFullName()}";
}
