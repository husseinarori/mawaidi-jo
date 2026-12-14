using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.HttpOverrides;

namespace MawaidiClinics.Api.Configuration;

public static class RateLimitingAndCorsExtensions
{
    public static IServiceCollection AddMawaidiForwardedHeaders(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 2;
            var extraProxies = configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>();
            if (extraProxies != null)
            {
                foreach (var rawProxy in extraProxies)
                {
                    if (IPAddress.TryParse(rawProxy?.Trim(), out var proxyIp))
                        options.KnownProxies.Add(proxyIp);
                }
            }
        });

        return services;
    }

    public static IServiceCollection AddMawaidiRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var loginLimit = Math.Max(1, configuration.GetValue<int?>("RateLimiting:LoginPermitLimit") ?? 8);
        var refreshLimit = Math.Max(1, configuration.GetValue<int?>("RateLimiting:RefreshPermitLimit") ?? 20);
        var registerLimit = Math.Max(1, configuration.GetValue<int?>("RateLimiting:RegisterPermitLimit") ?? 5);
        var bookingLimit = Math.Max(1, configuration.GetValue<int?>("RateLimiting:BookingPermitLimit") ?? 15);
        var slotsLimit = Math.Max(1, configuration.GetValue<int?>("RateLimiting:SlotsPermitLimit") ?? 60);
        var adminLimit = Math.Max(1, configuration.GetValue<int?>("RateLimiting:AdminPermitLimit") ?? 60);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
            {
                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.HttpContext.Response.ContentType = "application/json; charset=utf-8";

                var audit = context.HttpContext.RequestServices.GetService<IAuditLogService>();
                if (audit != null)
                {
                    await audit.LogHttpActorAsync(
                        "RateLimitExceeded",
                        "Endpoint",
                        context.HttpContext.Request.Path.Value ?? "/",
                        "RateLimited",
                        details: new { method = context.HttpContext.Request.Method },
                        ct: ct);
                }

                await context.HttpContext.Response.WriteAsJsonAsync(new
                {
                    error = "RATE_LIMIT_EXCEEDED",
                    message = "تم تجاوز الحد المسموح من الطلبات. يرجى الانتظار قليلاً والمحاولة مجدداً."
                }, ct);
            };

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "global";
                var sid = context.User.FindFirst("sid")?.Value;
                var key = string.IsNullOrWhiteSpace(sid) ? $"ip:{ip}" : $"sid:{sid}";
                return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 180,
                    Window = TimeSpan.FromMinutes(1),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            options.AddPolicy(MawaidiRateLimitPolicies.AuthLogin, context =>
            {
                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter($"login:{ip}", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = loginLimit,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                });
            });

            options.AddPolicy(MawaidiRateLimitPolicies.AuthRefresh, context =>
            {
                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter($"refresh:{ip}", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = refreshLimit,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                });
            });

            options.AddPolicy(MawaidiRateLimitPolicies.AuthRegister, context =>
            {
                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter($"register:{ip}", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = registerLimit,
                    Window = TimeSpan.FromMinutes(5),
                    QueueLimit = 0
                });
            });

            options.AddPolicy(MawaidiRateLimitPolicies.BookingWrite, context =>
            {
                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                var actor = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? ip;
                return RateLimitPartition.GetFixedWindowLimiter($"booking:{ip}:{actor}", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = bookingLimit,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                });
            });

            options.AddPolicy(MawaidiRateLimitPolicies.SlotsRead, context =>
            {
                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter($"slots:{ip}", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = slotsLimit,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                });
            });

            options.AddPolicy(MawaidiRateLimitPolicies.AdminApi, context =>
            {
                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                var adminId = context.User.FindFirst("superAdminId")?.Value ?? ip;
                return RateLimitPartition.GetFixedWindowLimiter($"admin:{adminId}:{ip}", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = adminLimit,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                });
            });
        });

        return services;
    }

    public static IServiceCollection AddMawaidiCors(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
        services.AddCors(options =>
        {
            options.AddPolicy("MawaidiCors", policy =>
            {
                if (allowedOrigins != null && allowedOrigins.Length > 0)
                {
                    policy.WithOrigins(allowedOrigins)
                          .AllowAnyHeader()
                          .AllowAnyMethod();
                }
                else if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
                {
                    policy.SetIsOriginAllowed(origin =>
                        {
                            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
                                return false;
                            return uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                                || uri.Host.Equals("127.0.0.1", StringComparison.Ordinal);
                        })
                        .AllowAnyHeader()
                        .AllowAnyMethod();
                }
                else
                {
                    // Deny cross-origin browser access in production unless Cors:AllowedOrigins is explicitly configured
                    policy.SetIsOriginAllowed(_ => false);
                }
            });
        });

        return services;
    }
}
