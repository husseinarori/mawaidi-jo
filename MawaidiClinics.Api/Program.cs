using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using MawaidiClinics.Api.Controllers;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter());
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "MawaidiClinics.Api", Version = "v1" });
    c.CustomSchemaIds(type => type.FullName?.Replace("+", "."));
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();

var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException(
        "Jwt:Key is missing or too short (minimum 32 UTF-8 bytes / 256 bits). Configure it via User Secrets (`dotnet user-secrets set \"Jwt:Key\" \"...\"`), environment variable `Jwt__Key`, or appsettings.<Environment>.json.");
}

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 2;
    var extraProxies = builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>();
    if (extraProxies != null)
    {
        foreach (var rawProxy in extraProxies)
        {
            if (IPAddress.TryParse(rawProxy?.Trim(), out var proxyIp))
                options.KnownProxies.Add(proxyIp);
        }
    }
});

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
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

builder.Services.AddAuthorization(options =>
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

var loginLimit = Math.Max(1, builder.Configuration.GetValue<int?>("RateLimiting:LoginPermitLimit") ?? 8);
var refreshLimit = Math.Max(1, builder.Configuration.GetValue<int?>("RateLimiting:RefreshPermitLimit") ?? 20);
var registerLimit = Math.Max(1, builder.Configuration.GetValue<int?>("RateLimiting:RegisterPermitLimit") ?? 5);
var bookingLimit = Math.Max(1, builder.Configuration.GetValue<int?>("RateLimiting:BookingPermitLimit") ?? 15);
var slotsLimit = Math.Max(1, builder.Configuration.GetValue<int?>("RateLimiting:SlotsPermitLimit") ?? 60);
var adminLimit = Math.Max(1, builder.Configuration.GetValue<int?>("RateLimiting:AdminPermitLimit") ?? 60);

builder.Services.AddRateLimiter(options =>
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

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection is not configured. Configure a valid SQL Server connection string targeting MawaidiDB via User Secrets, environment variable `ConnectionStrings__DefaultConnection`, or environment-specific appsettings.");
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(connectionString, sql =>
    {
        sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
        sql.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(10),
            errorNumbersToAdd: null);
        sql.CommandTimeout(30);
    }));

builder.Services.Configure<OutboxOptions>(builder.Configuration.GetSection("Outbox"));
builder.Services.Configure<ReminderOptions>(builder.Configuration.GetSection("Reminders"));
builder.Services.Configure<NotificationProvidersOptions>(builder.Configuration.GetSection("Notifications"));

builder.Services.AddHttpClient("ClinicWebhookClient")
    .ConfigurePrimaryHttpMessageHandler(() =>
        UrlSecurityValidator.CreateSsrfSafeHandler(allowHttpLocalhost: builder.Environment.IsDevelopment()));
builder.Services.AddHttpClient("NotificationChannelClient", c => c.Timeout = TimeSpan.FromSeconds(12));
builder.Services.AddSingleton<IJordanTimeProvider, JordanTimeService>();
builder.Services.AddSingleton<IPasswordSecurityService, PasswordSecurityService>();
builder.Services.AddSingleton<IWebhookQueue, InMemoryWebhookQueue>();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<ITokenAndSessionService, TokenAndSessionService>();
builder.Services.AddScoped<ISlotEngineService, SlotEngineService>();
builder.Services.AddScoped<IBookingLifecycleService, BookingLifecycleService>();
builder.Services.AddScoped<IWebhookDispatcherService, WebhookDispatcherService>();
builder.Services.AddScoped<IFcmNotificationProvider, FcmNotificationProvider>();
builder.Services.AddScoped<ISmsNotificationProvider, SmsNotificationProvider>();
builder.Services.AddScoped<IWhatsappNotificationProvider, WhatsappNotificationProvider>();
builder.Services.AddScoped<IEmailNotificationProvider, EmailNotificationProvider>();
builder.Services.AddScoped<INotificationChannelRouter, NotificationChannelRouter>();
builder.Services.AddScoped<IOutboxService, OutboxService>();
builder.Services.AddScoped<IPatientNotificationService, PatientNotificationService>();
builder.Services.AddScoped<IBookingTransactionService, BookingTransactionService>();
builder.Services.AddHostedService<OutboxProcessorWorker>();
builder.Services.AddHostedService<AppointmentReminderWorker>();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
builder.Services.AddCors(options =>
{
    options.AddPolicy("MawaidiCors", policy =>
    {
        if (allowedOrigins != null && allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod();
        }
        else if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing"))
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

var app = builder.Build();

var autoMigrate = app.Configuration.GetValue<bool>("Database:AutoMigrateOnStartup", app.Environment.IsDevelopment());
var seedOnStartup = app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Database:SeedOnStartup", true);

if (autoMigrate || seedOnStartup)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

    if (autoMigrate)
    {
        await db.Database.MigrateAsync();
    }

    if (seedOnStartup)
    {
        await AppDbContext.SeedAsync(db);

        var clinicsList = await db.Clinics.AsNoTracking().ToListAsync();
        var existingOwnerClinics = (await db.ClinicUsers
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(u => u.Role == "ClinicOwner")
            .Select(u => u.ClinicId)
            .ToListAsync())
            .ToHashSet();

        var existingUsernames = (await db.ClinicUsers
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Select(u => u.UsernameOrEmail.ToUpper())
            .ToListAsync())
            .ToHashSet();

        var addedOwner = false;
        foreach (var clinic in clinicsList)
        {
            if (!existingOwnerClinics.Contains(clinic.Id))
            {
                var uname = clinic.ClinicCode.Trim().ToUpperInvariant();
                if (!existingUsernames.Contains(uname))
                {
                    db.ClinicUsers.Add(new ClinicUser
                    {
                        ClinicId = clinic.Id,
                        FullName = clinic.NameAr,
                        UsernameOrEmail = uname,
                        PasswordHash = clinic.PasswordHash,
                        Role = "ClinicOwner",
                        IsActive = true,
                        CreatedAt = DateTime.UtcNow
                    });
                    existingUsernames.Add(uname);
                    addedOwner = true;
                }
            }
        }
        if (addedOwner)
            await db.SaveChangesAsync();

        var passwordSvc = scope.ServiceProvider.GetRequiredService<IPasswordSecurityService>();
        var auditSvc = scope.ServiceProvider.GetRequiredService<IAuditLogService>();
        var timeSvc = scope.ServiceProvider.GetRequiredService<IJordanTimeProvider>();
        var tokensSvc = scope.ServiceProvider.GetRequiredService<ITokenAndSessionService>();
        var authHelper = new ClinicAuthController(db, app.Configuration, passwordSvc, tokensSvc, auditSvc, timeSvc);
        await authHelper.EnsureSuperAdminBootstrappedIfEmptyAsync(CancellationToken.None);
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(errApp =>
    {
        errApp.Run(async ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            await ctx.Response.WriteAsJsonAsync(new
            {
                error = "INTERNAL_ERROR",
                message = "حدث خطأ غير متوقع في الخادم",
                correlationId = ctx.TraceIdentifier
            });
        });
    });
    app.UseHsts();
}

if (app.Environment.IsProduction())
{
    app.UseHttpsRedirection();
}

app.UseForwardedHeaders();

// Security Headers Middleware
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    ctx.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    ctx.Response.Headers["X-Permitted-Cross-Domain-Policies"] = "none";
    ctx.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data: https:; connect-src 'self'; font-src 'self' data:; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";

    var path = ctx.Request.Path.Value ?? string.Empty;
    if (path.StartsWith("/api/v1/auth", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/api/v1/admin", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/api/v1/portal", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/api/v1/patient", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/api/v1/integration", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/api/v1/appointments", StringComparison.OrdinalIgnoreCase))
    {
        ctx.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
        ctx.Response.Headers["Pragma"] = "no-cache";
    }

    await next();
});

app.MapGet("/api/v1/health/db", async (AppDbContext db, CancellationToken ct) =>
{
    var canConnect = await db.Database.CanConnectAsync(ct);
    return canConnect
        ? Results.Ok(new { status = "healthy" })
        : Results.Json(new { status = "unhealthy" }, statusCode: StatusCodes.Status503ServiceUnavailable);
}).AllowAnonymous();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRateLimiter();
app.UseCors("MawaidiCors");
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var ext = Path.GetExtension(ctx.File.Name);
        if (ext.Equals(".html", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".js", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".css", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
            ctx.Context.Response.Headers["Pragma"] = "no-cache";
            ctx.Context.Response.Headers["Expires"] = "0";
        }
    }
});
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program
{
}

internal sealed class UtcDateTimeJsonConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var dt = reader.GetDateTime();
        return dt.Kind == DateTimeKind.Utc ? dt : dt.ToUniversalTime();
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        var utc = value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime();
        writer.WriteStringValue(utc.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"));
    }
}
