using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Services;

public record WebhookEventPayload(
    string EventType,
    DateTime OccurredAtUtc,
    string BookingReference,
    int ClinicId,
    string ClinicNameAr,
    int DoctorId,
    string DoctorNameAr,
    string? ExternalClinicDoctorId,
    string PatientName,
    string PatientPhone,
    string VisitType,
    string? PatientNotes,
    string? ClinicDecisionNote,
    string AppointmentDate,
    string StartTime,
    string EndTime,
    string Status,
    string? ExternalClinicAppointmentId
);

public interface IWebhookDispatcherService
{
    Task DispatchAppointmentEventAsync(int appointmentId, string eventType, CancellationToken ct = default);
    Task<bool> DispatchAppointmentEventWithResultAsync(int appointmentId, string eventType, string? idempotencyKey = null, CancellationToken ct = default);
}

public class WebhookDispatcherService : IWebhookDispatcherService
{
    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WebhookDispatcherService> _logger;
    private readonly IHostEnvironment? _env;

    public WebhookDispatcherService(
        AppDbContext db,
        IHttpClientFactory httpClientFactory,
        ILogger<WebhookDispatcherService> logger,
        IHostEnvironment? env = null)
    {
        _db = db;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _env = env;
    }

    public async Task DispatchAppointmentEventAsync(int appointmentId, string eventType, CancellationToken ct = default)
        => await DispatchAppointmentEventWithResultAsync(appointmentId, eventType, null, ct);

    public async Task<bool> DispatchAppointmentEventWithResultAsync(int appointmentId, string eventType, string? idempotencyKey = null, CancellationToken ct = default)
    {
        var appt = await _db.Appointments
            .Include(a => a.Clinic)
            .Include(a => a.Doctor)
            .FirstOrDefaultAsync(a => a.Id == appointmentId, ct);

        if (appt == null || appt.Clinic == null || string.IsNullOrWhiteSpace(appt.Clinic.WebhookUrl))
            return true;

        var urlValidation = UrlSecurityValidator.ValidateWebhookUrl(
            appt.Clinic.WebhookUrl,
            allowHttpLocalhost: _env?.IsDevelopment() == true);
        if (!urlValidation.IsValid || string.IsNullOrWhiteSpace(urlValidation.NormalizedUrl))
        {
            _logger.LogWarning("Blocked webhook dispatch for clinic {ClinicId}: {Reason}", appt.ClinicId, urlValidation.ErrorMessageAr);
            _db.WebhookDeliveryLogs.Add(new WebhookDeliveryLog
            {
                ClinicId = appt.ClinicId,
                AppointmentId = appt.Id,
                EventType = eventType,
                PayloadJson = "{}",
                ResponseStatusCode = null,
                ResponseBody = "Blocked by SSRF URL security policy",
                IsSuccess = false,
                AttemptCount = 0,
                SentAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);
            return false;
        }

        var validatedWebhookUrl = urlValidation.NormalizedUrl;

        var payload = new WebhookEventPayload(
            EventType: eventType,
            OccurredAtUtc: DateTime.UtcNow,
            BookingReference: appt.BookingReference,
            ClinicId: appt.ClinicId,
            ClinicNameAr: appt.Clinic.NameAr,
            DoctorId: appt.DoctorId,
            DoctorNameAr: appt.Doctor?.FullNameAr ?? "",
            ExternalClinicDoctorId: appt.Doctor?.ExternalClinicDoctorId,
            PatientName: appt.PatientName,
            PatientPhone: appt.PatientPhone,
            VisitType: appt.VisitType == VisitType.FollowUp ? "FollowUp" : "NewVisit",
            PatientNotes: appt.PatientNotes,
            ClinicDecisionNote: appt.ClinicDecisionNote,
            AppointmentDate: appt.AppointmentDate.ToString("yyyy-MM-dd"),
            StartTime: appt.StartTime.ToString(@"hh\:mm"),
            EndTime: appt.EndTime.ToString(@"hh\:mm"),
            Status: appt.Status.ToString(),
            ExternalClinicAppointmentId: appt.ExternalClinicAppointmentId
        );

        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        var signature = ComputeHmacSha256Hex(json, appt.Clinic.WebhookSecret);
        var client = _httpClientFactory.CreateClient("ClinicWebhookClient");
        client.Timeout = TimeSpan.FromSeconds(10);

        int maxAttempts = 3;
        int attempt = 0;
        bool success = false;
        int? lastStatus = null;
        string? lastBody = null;

        while (attempt < maxAttempts && !success)
        {
            attempt++;
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, validatedWebhookUrl);
                req.Content = new StringContent(json, Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
                req.Headers.Add("X-Mawaidi-Event", eventType);
                req.Headers.Add("X-Mawaidi-Signature-256", $"sha256={signature}");
                req.Headers.Add("X-Mawaidi-Attempt", attempt.ToString());
                if (!string.IsNullOrWhiteSpace(idempotencyKey))
                    req.Headers.Add("X-Mawaidi-Idempotency-Key", idempotencyKey);

                using var res = await client.SendAsync(req, ct);
                lastStatus = (int)res.StatusCode;
                var rawResBody = await res.Content.ReadAsStringAsync(ct);

                if (res.IsSuccessStatusCode)
                {
                    success = true;
                    lastBody = rawResBody.Length > 300 ? rawResBody[..300] : rawResBody;
                    try
                    {
                        using var doc = JsonDocument.Parse(rawResBody);
                        if (doc.RootElement.TryGetProperty("externalAppointmentId", out var extIdProp) &&
                            extIdProp.ValueKind == JsonValueKind.String)
                        {
                            var extId = extIdProp.GetString();
                            if (!string.IsNullOrWhiteSpace(extId))
                            {
                                appt.ExternalClinicAppointmentId = extId;
                                if (appt.Status == AppointmentStatus.Confirmed)
                                    appt.Status = AppointmentStatus.SyncedWithClinic;
                                appt.UpdatedAt = DateTime.UtcNow;
                            }
                        }
                    }
                    catch { }
                }
                else
                {
                    lastBody = $"HTTP {lastStatus} response redacted for security";
                    if (attempt < maxAttempts)
                        await Task.Delay(TimeSpan.FromSeconds(attempt * 2), ct);
                }
            }
            catch (Exception ex)
            {
                lastBody = $"Delivery failed cleanly ({ex.GetType().Name})";
                _logger.LogWarning(ex, "Webhook attempt {Attempt} failed for appointment {Ref}", attempt, appt.BookingReference);
                if (attempt < maxAttempts)
                {
                    await Task.Delay(TimeSpan.FromSeconds(attempt * 2), ct);
                }
            }
        }

        _db.WebhookDeliveryLogs.Add(new WebhookDeliveryLog
        {
            ClinicId = appt.ClinicId,
            AppointmentId = appt.Id,
            EventType = eventType,
            PayloadJson = json,
            ResponseStatusCode = lastStatus,
            ResponseBody = lastBody,
            IsSuccess = success,
            AttemptCount = attempt,
            SentAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        return success;
    }

    public static string ComputeHmacSha256Hex(string payload, string secret)
    {
        var keyBytes = Encoding.UTF8.GetBytes(secret);
        var msgBytes = Encoding.UTF8.GetBytes(payload);
        using var hmac = new HMACSHA256(keyBytes);
        var hash = hmac.ComputeHash(msgBytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
