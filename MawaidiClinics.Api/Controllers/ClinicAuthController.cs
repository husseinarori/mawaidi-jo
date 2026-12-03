using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace MawaidiClinics.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public class ClinicAuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;

    public ClinicAuthController(AppDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    [HttpPost("clinic-login")]
    public async Task<IActionResult> ClinicLogin([FromBody] ClinicLoginRequest req, CancellationToken ct)
    {
        var code = req.ClinicCode.Trim().ToUpperInvariant();
        var clinic = await _db.Clinics
            .FirstOrDefaultAsync(c => c.ClinicCode.ToUpper() == code && c.IsActive, ct);

        if (clinic == null || !BCrypt.Net.BCrypt.Verify(req.Password, clinic.PasswordHash))
        {
            return Unauthorized(new { message = "الرقم الخاص بالعيادة أو كلمة المرور غير صحيحة" });
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, clinic.Id.ToString()),
            new Claim("clinicId", clinic.Id.ToString()),
            new Claim("clinicCode", clinic.ClinicCode),
            new Claim("clinicNameAr", clinic.NameAr),
            new Claim(ClaimTypes.Role, "ClinicAdmin")
        };

        var tokenString = GenerateJwt(claims);

        return Ok(new ClinicLoginResponse(
            Token: tokenString,
            ClinicId: clinic.Id,
            ClinicCode: clinic.ClinicCode,
            NameAr: clinic.NameAr,
            AutoApproveBookings: clinic.AutoApproveBookings
        ));
    }

    [HttpPost("admin-login")]
    public IActionResult AdminLogin([FromBody] SuperAdminLoginRequest req)
    {
        var expectedUser = _config["SuperAdmin:Username"] ?? "admin";
        var expectedPass = _config["SuperAdmin:Password"] ?? "Mawaidi@SuperAdmin2026";

        if (!string.Equals(req.Username.Trim(), expectedUser, StringComparison.OrdinalIgnoreCase) ||
            req.Password != expectedPass)
        {
            return Unauthorized(new { message = "اسم المستخدم أو كلمة مرور المدير العام غير صحيحة" });
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.Name, expectedUser),
            new Claim(ClaimTypes.Role, "SuperAdmin")
        };

        var tokenString = GenerateJwt(claims);

        return Ok(new SuperAdminLoginResponse(
            Token: tokenString,
            Username: expectedUser,
            Role: "SuperAdmin"
        ));
    }

    private string GenerateJwt(IEnumerable<Claim> claims)
    {
        var jwtKey = _config["Jwt:Key"] ?? "MawaidiJordan_SuperSecret_SigningKey_2026_ChangeInProd!";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: "MawaidiClinics.Api",
            audience: "MawaidiClinicPortal",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(12),
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
