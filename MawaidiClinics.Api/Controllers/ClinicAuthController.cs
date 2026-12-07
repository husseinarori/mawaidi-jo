using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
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

    internal static async Task<(ClinicUser? User, Clinic? Clinic, string? ErrorMessage)> AuthenticateClinicUserAsync(
        AppDbContext db,
        string? identifier,
        string password,
        CancellationToken ct)
    {
        var key = (identifier ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(password))
            return (null, null, "يرجى إدخال اسم المستخدم أو رمز العيادة وكلمة المرور");

        var lower = key.ToLowerInvariant();
        var user = await db.ClinicUsers
            .Include(u => u.Clinic)
            .FirstOrDefaultAsync(u => u.UsernameOrEmail.ToLower() == lower, ct);

        if (user == null)
        {
            // Backward-compatible fallback: match ClinicCode directly and auto-provision ClinicOwner if verified
            var upper = key.ToUpperInvariant();
            var clinicFallback = await db.Clinics
                .FirstOrDefaultAsync(c => c.ClinicCode.ToUpper() == upper && c.IsActive, ct);

            if (clinicFallback == null || !BCrypt.Net.BCrypt.Verify(password, clinicFallback.PasswordHash))
                return (null, null, "بيانات الدخول غير صحيحة");

            user = new ClinicUser
            {
                ClinicId = clinicFallback.Id,
                Clinic = clinicFallback,
                FullName = clinicFallback.NameAr,
                UsernameOrEmail = clinicFallback.ClinicCode,
                PasswordHash = clinicFallback.PasswordHash,
                Role = "ClinicOwner",
                IsActive = true
            };
            db.ClinicUsers.Add(user);
            await db.SaveChangesAsync(ct);
        }
        else
        {
            if (!user.IsActive)
                return (null, null, "تم إيقاف هذا الحساب، يرجى مراجعة مدير العيادة");

            if (user.Clinic == null || !user.Clinic.IsActive)
                return (null, null, "العيادة غير مفعلة حالياً");

            if (!BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
                return (null, null, "اسم المستخدم أو كلمة المرور غير صحيحة");
        }

        return (user, user.Clinic, null);
    }

    internal static string GeneratePortalJwt(IConfiguration config, ClinicUser user, Clinic clinic)
    {
        var jwtKey = config["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 16)
            throw new InvalidOperationException("Jwt:Key is not configured.");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim("clinicId", clinic.Id.ToString()),
            new Claim("clinicCode", clinic.ClinicCode),
            new Claim("clinicNameAr", clinic.NameAr),
            new Claim("clinicUserId", user.Id.ToString()),
            new Claim("fullName", user.FullName),
            new Claim(ClaimTypes.Name, user.FullName),
            new Claim(ClaimTypes.Role, user.Role)
        };

        var token = new JwtSecurityToken(
            issuer: "MawaidiClinics.Api",
            audience: "MawaidiClinicPortal",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(12),
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    [HttpPost("clinic-login")]
    public async Task<IActionResult> ClinicLogin([FromBody] PortalLoginRequest req, CancellationToken ct)
    {
        var identifier = !string.IsNullOrWhiteSpace(req.UsernameOrEmail) ? req.UsernameOrEmail : req.ClinicCode;
        var (user, clinic, error) = await AuthenticateClinicUserAsync(_db, identifier, req.Password, ct);
        if (user == null || clinic == null)
            return Unauthorized(new { message = error ?? "بيانات الدخول غير صحيحة" });

        var tokenString = GeneratePortalJwt(_config, user, clinic);

        return Ok(new
        {
            token = tokenString,
            clinicId = clinic.Id,
            clinicCode = clinic.ClinicCode,
            nameAr = clinic.NameAr,
            autoApproveBookings = clinic.AutoApproveBookings,
            clinicUserId = user.Id,
            fullName = user.FullName,
            usernameOrEmail = user.UsernameOrEmail,
            role = user.Role
        });
    }

    [HttpPost("admin-login")]
    public IActionResult AdminLogin([FromBody] SuperAdminLoginRequest req)
    {
        var expectedUser = _config["SuperAdmin:Username"];
        var expectedPass = _config["SuperAdmin:Password"];
        if (string.IsNullOrWhiteSpace(expectedUser) || string.IsNullOrWhiteSpace(expectedPass))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "إعدادات حساب المدير العام غير مهيأة في الخادم" });
        }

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

        var jwtKey = _config["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 16)
            throw new InvalidOperationException("Jwt:Key is not configured.");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: "MawaidiClinics.Api",
            audience: "MawaidiClinicPortal",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(12),
            signingCredentials: creds
        );

        return Ok(new SuperAdminLoginResponse(
            Token: new JwtSecurityTokenHandler().WriteToken(token),
            Username: expectedUser,
            Role: "SuperAdmin"
        ));
    }
}
