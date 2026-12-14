using MawaidiClinics.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MawaidiClinics.Api.Controllers.Admin;

[ApiController]
[Route("api/v1/admin")]
[Authorize(Policy = MawaidiPolicies.SuperAdminOnly)]
[EnableRateLimiting(MawaidiRateLimitPolicies.AdminApi)]
public abstract class AdminControllerBase : ControllerBase
{
}
