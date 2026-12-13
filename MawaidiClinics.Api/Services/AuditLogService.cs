using System.Security.Claims;
using System.Text.Json;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;

namespace MawaidiClinics.Api.Services;

public interface IAuditLogService
{
    void EnqueueAuditEntry(
        string actorType,
        string actorId,
        int? clinicId,
        string action,
        string entityType,
        string entityId,
        string result = "Success",
        object? details = null);

    Task LogAsync(
        string actorType,
        string actorId,
        int? clinicId,
        string action,
        string entityType,
        string entityId,
        string result = "Success",
        object? details = null,
        CancellationToken ct = default);

    Task LogHttpActorAsync(
        string action,
        string entityType,
        string entityId,
        string result = "Success",
        int? overrideClinicId = null,
        object? details = null,
        CancellationToken ct = default);
}

public sealed class AuditLogService : IAuditLogService
{
    private static readonly string[] SensitiveKeyMarkers =
    {
        "password", "token", "secret", "apikey", "api_key", "authorization", "cookie", "hash", "mfa"
    };

    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IJordanTimeProvider _timeProvider;
    private readonly ILogger<AuditLogService> _logger;

    public AuditLogService(
        AppDbContext db,
        IHttpContextAccessor httpContextAccessor,
        IJordanTimeProvider timeProvider,
        ILogger<AuditLogService> logger)
    {
        _db = db;
        _httpContextAccessor = httpContextAccessor;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public void EnqueueAuditEntry(
        string actorType,
        string actorId,
        int? clinicId,
        string action,
        string entityType,
        string entityId,
        string result = "Success",
        object? details = null)
    {
        var entry = BuildAuditEntry(actorType, actorId, clinicId, action, entityType, entityId, result, details);
        _db.AuditLogs.Add(entry);
    }

    public async Task LogAsync(
        string actorType,
        string actorId,
        int? clinicId,
        string action,
        string entityType,
        string entityId,
        string result = "Success",
        object? details = null,
        CancellationToken ct = default)
    {
        try
        {
            var entry = BuildAuditEntry(actorType, actorId, clinicId, action, entityType, entityId, result, details);
            _db.AuditLogs.Add(entry);
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Audit log persistence failed for Action={Action} EntityType={EntityType} Result={Result}", action, entityType, result);
        }
    }

    public Task LogHttpActorAsync(
        string action,
        string entityType,
        string entityId,
        string result = "Success",
        int? overrideClinicId = null,
        object? details = null,
        CancellationToken ct = default)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var actorType = user?.GetActorType()
            ?? (user?.Identity?.IsAuthenticated == true ? user.FindFirst(ClaimTypes.Role)?.Value : null)
            ?? SecurityActorTypes.Anonymous;
        var actorId = user?.GetActorNumericId()?.ToString()
            ?? user?.FindFirst(ClaimTypes.Name)?.Value
            ?? "0";
        var clinicId = overrideClinicId ?? user?.GetClinicId();

        return LogAsync(actorType, actorId, clinicId, action, entityType, entityId, result, details, ct);
    }

    private AuditLog BuildAuditEntry(
        string actorType,
        string actorId,
        int? clinicId,
        string action,
        string entityType,
        string entityId,
        string result,
        object? details)
    {
        var http = _httpContextAccessor.HttpContext;
        var correlationId = http?.TraceIdentifier
            ?? ActivityIdFallback();
        if (http?.Request.Headers.TryGetValue("X-Correlation-ID", out var headerCid) == true)
        {
            var candidateCid = headerCid.ToString().Trim();
            if (System.Text.RegularExpressions.Regex.IsMatch(candidateCid, @"^[A-Za-z0-9\-_.:]{1,64}$"))
                correlationId = candidateCid;
        }

        var ip = http?.Connection.RemoteIpAddress?.ToString();

        return new AuditLog
        {
            ActorType = Truncate(string.IsNullOrWhiteSpace(actorType) ? SecurityActorTypes.System : actorType.Trim(), 40),
            ActorId = Truncate(string.IsNullOrWhiteSpace(actorId) ? "0" : actorId.Trim(), 80),
            ClinicId = clinicId,
            Action = Truncate(action.Trim(), 100),
            EntityType = Truncate(entityType.Trim(), 80),
            EntityId = Truncate(entityId.Trim(), 80),
            TimestampUtc = _timeProvider.UtcNow,
            Result = Truncate(result.Trim(), 40),
            CorrelationId = Truncate(correlationId, 80),
            IpAddress = ip == null ? null : Truncate(ip, 64),
            DetailsJson = SerializeRedactedDetails(details)
        };
    }

    public static string? SerializeRedactedDetails(object? details)
    {
        if (details == null)
            return null;

        try
        {
            var rawJson = JsonSerializer.Serialize(details);
            using var doc = JsonDocument.Parse(rawJson);
            var sanitized = SanitizeElement(doc.RootElement);
            var cleanJson = JsonSerializer.Serialize(sanitized);
            return cleanJson.Length <= 1000 ? cleanJson : cleanJson[..997] + "...";
        }
        catch
        {
            return null;
        }
    }

    private static object? SanitizeElement(JsonElement el)
    {
        switch (el.ValueKind)
        {
            case JsonValueKind.Object:
                var dict = new Dictionary<string, object?>();
                foreach (var prop in el.EnumerateObject())
                {
                    var key = prop.Name;
                    if (SensitiveKeyMarkers.Any(m => key.Contains(m, StringComparison.OrdinalIgnoreCase)))
                    {
                        dict[key] = "***REDACTED***";
                    }
                    else
                    {
                        dict[key] = SanitizeElement(prop.Value);
                    }
                }
                return dict;
            case JsonValueKind.Array:
                return el.EnumerateArray().Select(SanitizeElement).ToList();
            case JsonValueKind.String:
                return el.GetString();
            case JsonValueKind.Number:
                return el.TryGetInt64(out var l) ? l : el.GetDouble();
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            default:
                return null;
        }
    }

    private static string Truncate(string val, int maxLen)
        => val.Length <= maxLen ? val : val[..maxLen];

    private static string ActivityIdFallback()
        => Guid.NewGuid().ToString("N")[..16];
}
