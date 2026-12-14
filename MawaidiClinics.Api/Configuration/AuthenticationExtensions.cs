using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace MawaidiClinics.Api.Configuration;

public static class AuthenticationExtensions
{
    public static IServiceCollection AddMawaidiAuthenticationAndAuthorization(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var jwtKey = configuration["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
        {
            throw new InvalidOperationException(
                "Jwt:Key is missing or too short (minimum 32 UTF-8 bytes / 256 bits). Configure it via User Secrets (`dotnet user-secrets set \"Jwt:Key\" \"...\"`), environment variable `Jwt__Key`, or appsettings.<Environment>.json.");
        }

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = TokenAndSessionService.Issuer,
                    ValidAudiences = new[]
                    {
                        TokenAndSessionService.ClinicPortalAudience,
                        TokenAndSessionService.PatientAudience,
                        TokenAndSessionService.SuperAdminAudience
                    },
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
                    ClockSkew = TimeSpan.FromSeconds(30)
                };

                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var principal = context.Principal;
                        if (principal == null)
                        {
                            context.Fail("Missing principal.");
                            return;
                        }

                        var sidRaw = principal.FindFirst("sid")?.Value;
                        var actorType = principal.FindFirst("actorType")?.Value;
                        var subRaw = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
                                  ?? principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;

                        if (!Guid.TryParse(sidRaw, out var sessionId) ||
                            string.IsNullOrWhiteSpace(actorType) ||
                            !int.TryParse(subRaw, out var actorId) ||
                            actorId <= 0)
                        {
                            context.Fail("Token is missing required session claims.");
                            return;
                        }

                        DateTime? iatUtc = null;
                        var iatClaim = principal.FindFirst(JwtRegisteredClaimNames.Iat)?.Value;
                        if (long.TryParse(iatClaim, out var iatSeconds))
                            iatUtc = DateTimeOffset.FromUnixTimeSeconds(iatSeconds).UtcDateTime;

                        var tokenService = context.HttpContext.RequestServices.GetRequiredService<ITokenAndSessionService>();
                        var isValid = await tokenService.IsAccessTokenSessionValidAsync(
                            sessionId,
                            actorType,
                            actorId,
                            iatUtc,
                            context.HttpContext.Request.Path.Value,
                            context.HttpContext.RequestAborted);

                        if (!isValid)
                        {
                            context.Fail("Session has been revoked, expired, requires password rotation, or account is disabled.");
                        }
                    }
                };
            });

        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();

            options.AddPolicy(MawaidiPolicies.ClinicPortalAccess, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireClaim("actorType", SecurityActorTypes.ClinicUser);
                policy.RequireClaim("clinicId");
                policy.RequireRole("ClinicOwner", "Receptionist", "ClinicAdmin");
            });

            options.AddPolicy(MawaidiPolicies.ClinicOwnerOnly, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireClaim("actorType", SecurityActorTypes.ClinicUser);
                policy.RequireClaim("clinicId");
                policy.RequireRole("ClinicOwner", "ClinicAdmin");
            });

            options.AddPolicy(MawaidiPolicies.ClinicAppointmentsManage, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireClaim("actorType", SecurityActorTypes.ClinicUser);
                policy.RequireClaim("clinicId");
                policy.RequireRole("ClinicOwner", "Receptionist", "ClinicAdmin");
            });

            options.AddPolicy(MawaidiPolicies.PatientOnly, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireClaim("actorType", SecurityActorTypes.Patient);
                policy.RequireClaim("patientId");
                policy.RequireClaim("patientPhone");
                policy.RequireRole("Patient");
            });

            options.AddPolicy(MawaidiPolicies.SuperAdminOnly, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireClaim("actorType", SecurityActorTypes.SuperAdmin);
                policy.RequireRole("SuperAdmin");
            });
        });

        return services;
    }
}
