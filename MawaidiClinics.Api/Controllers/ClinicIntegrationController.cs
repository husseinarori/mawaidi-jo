using System.Security.Cryptography;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers;

[ApiController]
[AllowAnonymous]
[EnableRateLimiting(MawaidiRateLimitPolicies.AdminApi)]
[Route("api/v1/integration")]
public class ClinicIntegrationController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IWebhookQueue _webhookQueue;
    private readonly IBookingTransactionService _bookingTx;
    private readonly IOutboxService? _outbox;
    private readonly IAuditLogService? _audit;
    private readonly IHostEnvironment? _env;

    public ClinicIntegrationController(
        AppDbContext db,
        IWebhookQueue webhookQueue,
        IBookingTransactionService bookingTx,
        IOutboxService? outbox = null,
        IAuditLogService? audit = null,
        IHostEnvironment? env = null)
    {
        _db = db;
        _webhookQueue = webhookQueue;
        _bookingTx = bookingTx;
        _outbox = outbox;
        _audit = audit;
        _env = env;
    }

    private async Task<Clinic?> AuthenticateClinicAsync(CancellationToken ct)
    {
        var apiKey = Request.Headers["X-API-Key"].ToString().Trim();
        if (string.IsNullOrEmpty(apiKey))
            return null;

        var hash = TokenAndSessionService.ComputeSha256Hex(apiKey);
        var clinic = await _db.Clinics
            .Include(c => c.CityArea)
            .FirstOrDefaultAsync(c => c.ApiKeyHash == hash && c.IsActive, ct);

        if (clinic != null)
            return clinic;

        // Safe transparent one-time upgrade for legacy plaintext rows
        var legacyClinic = await _db.Clinics
            .Include(c => c.CityArea)
            .FirstOrDefaultAsync(c => c.ApiKeyHash == null && c.ApiKey == apiKey && c.IsActive, ct);

        if (legacyClinic != null)
        {
            legacyClinic.ApiKeyHash = hash;
            var prefix = apiKey.Length >= 8 ? apiKey[..8] : "legacy";
            legacyClinic.ApiKey = $"hashed_{legacyClinic.Id}_{prefix}";
            await _db.SaveChangesAsync(ct);
            return legacyClinic;
        }

        if (_audit != null)
        {
            await _audit.LogHttpActorAsync(
                "IntegrationAuthFailed",
                "ClinicApiKey",
                TokenAndSessionService.ComputeSha256Hex(apiKey)[..12],
                "Denied",
                ct: ct);
        }

        return null;
    }

    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile(CancellationToken ct)
    {
        var clinic = await AuthenticateClinicAsync(ct);
        if (clinic == null)
            return Unauthorized(new { message = "مفتاح API غير صالح أو العيادة غير مفعّلة" });

        return Ok(new
        {
            clinic.Id,
            clinic.NameAr,
            clinic.NameEn,
            governorateAr = clinic.CityArea?.GovernorateAr,
            areaAr = clinic.CityArea?.AreaAr,
            clinic.WebhookUrl,
            hasWebhookSecret = !string.IsNullOrWhiteSpace(clinic.WebhookSecret),
            signatureHeader = "X-Mawaidi-Signature-256",
            signatureAlgorithm = "HMAC-SHA256"
        });
    }

    [HttpPut("webhook")]
    public async Task<IActionResult> UpdateWebhookUrl([FromBody] ClinicWebhookConfigRequest request, CancellationToken ct)
    {
        var clinic = await AuthenticateClinicAsync(ct);
        if (clinic == null)
            return Unauthorized(new { message = "مفتاح API غير صالح" });

        var validation = UrlSecurityValidator.ValidateWebhookUrl(
            request.WebhookUrl,
            allowHttpLocalhost: _env?.IsDevelopment() == true);
        if (!validation.IsValid)
            return BadRequest(new { message = validation.ErrorMessageAr });

        clinic.WebhookUrl = validation.NormalizedUrl;
        await _db.SaveChangesAsync(ct);

        if (_audit != null)
        {
            await _audit.LogAsync(
                SecurityActorTypes.ExternalClinic, clinic.Id.ToString(), clinic.Id,
                "WebhookUrlUpdated", "Clinic", clinic.Id.ToString(), "Success", null, ct);
        }

        return Ok(new
        {
            message = "تم تحديث رابط الـ Webhook بنجاح",
            clinic.WebhookUrl
        });
    }

    [HttpPost("rotate-secret")]
    public async Task<IActionResult> RotateWebhookSecret(CancellationToken ct)
    {
        var clinic = await AuthenticateClinicAsync(ct);
        if (clinic == null)
            return Unauthorized(new { message = "مفتاح API غير صالح" });

        var secretBytes = RandomNumberGenerator.GetBytes(24);
        clinic.WebhookSecret = $"whsec_{Convert.ToHexString(secretBytes).ToLowerInvariant()}";
        await _db.SaveChangesAsync(ct);

        if (_audit != null)
        {
            await _audit.LogAsync(
                SecurityActorTypes.ExternalClinic, clinic.Id.ToString(), clinic.Id,
                "WebhookSecretRotated", "Clinic", clinic.Id.ToString(), "Success", null, ct);
        }

        return Ok(new
        {
            message = "تم تجديد سر التوقيع بنجاح — احفظه في نظام العيادة للتحقق من HMAC-SHA256",
            webhookSecret = clinic.WebhookSecret
        });
    }

    [HttpPost("rotate-api-key")]
    public async Task<IActionResult> RotateApiKey(CancellationToken ct)
    {
        var clinic = await AuthenticateClinicAsync(ct);
        if (clinic == null)
            return Unauthorized(new { message = "مفتاح API غير صالح" });

        var rawKey = $"mawaidi_live_{Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant()}";
        clinic.ApiKeyHash = TokenAndSessionService.ComputeSha256Hex(rawKey);
        clinic.ApiKey = $"hashed_{clinic.Id}_{rawKey[..16]}";
        await _db.SaveChangesAsync(ct);

        if (_audit != null)
        {
            await _audit.LogAsync(
                SecurityActorTypes.ExternalClinic, clinic.Id.ToString(), clinic.Id,
                "ClinicApiKeyRotated", "Clinic", clinic.Id.ToString(), "Success", null, ct);
        }

        return Ok(new
        {
            message = "تم تجديد مفتاح API بنجاح — احفظ المفتاح الجديد فوراً فلن يُعرض مجدداً",
            apiKey = rawKey
        });
    }

    [HttpGet("appointments")]
    public async Task<IActionResult> GetClinicAppointments([FromQuery] DateOnly? date, CancellationToken ct)
    {
        var clinic = await AuthenticateClinicAsync(ct);
        if (clinic == null)
            return Unauthorized(new { message = "مفتاح API غير صالح" });

        var query = _db.Appointments
            .AsNoTracking()
            .Include(a => a.Doctor)
            .Where(a => a.ClinicId == clinic.Id);

        if (date.HasValue)
            query = query.Where(a => a.AppointmentDate == date.Value);

        var items = await query
            .OrderBy(a => a.AppointmentDate)
            .ThenBy(a => a.StartTime)
            .Take(500)
            .Select(a => new
            {
                a.Id,
                a.BookingReference,
                a.DoctorId,
                doctorNameAr = a.Doctor != null ? a.Doctor.FullNameAr : "",
                externalClinicDoctorId = a.Doctor != null ? a.Doctor.ExternalClinicDoctorId : null,
                a.PatientName,
                a.PatientPhone,
                a.PatientNotes,
                a.AppointmentDate,
                startTime = a.StartTime.ToString(@"hh\:mm"),
                endTime = a.EndTime.ToString(@"hh\:mm"),
                a.Status,
                a.ExternalClinicAppointmentId,
                a.CreatedAt,
                a.UpdatedAt
            })
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpPatch("appointments/{bookingReference}/status")]
    public async Task<IActionResult> UpdateAppointmentStatus(
        string bookingReference,
        [FromBody] ExternalAppointmentStatusUpdateRequest request,
        CancellationToken ct)
    {
        var clinic = await AuthenticateClinicAsync(ct);
        if (clinic == null)
            return Unauthorized(new { message = "مفتاح API غير صالح" });

        var res = await _bookingTx.TransitionStatusAsync(
            appointmentId: null,
            bookingReference: bookingReference,
            scopedClinicId: clinic.Id,
            targetStatus: request.NewStatus,
            actorRole: StatusActorRole.ExternalClinic,
            changedBy: $"ExternalClinic:{clinic.ClinicCode}",
            source: "ExternalClinic",
            reason: "ExternalSystemStatusUpdate",
            notes: request.ExternalClinicAppointmentId,
            clinicDecisionNote: null,
            externalClinicAppointmentId: request.ExternalClinicAppointmentId,
            webhookEventType: request.NewStatus == AppointmentStatus.CancelledByClinic ? "appointment.cancelled" : null,
            ct: ct);

        if (!res.Success)
        {
            return StatusCode(res.HttpStatusCode, new
            {
                error = res.ErrorCode,
                message = res.HttpStatusCode == StatusCodes.Status404NotFound
                    ? "الموعد غير موجود لهذه العيادة"
                    : "انتقال الحالة غير مسموح من النظام الخارجي"
            });
        }

        var appt = res.Data!;
        return Ok(new
        {
            message = "تم تحديث حالة الموعد بنجاح",
            appt.BookingReference,
            appt.Status,
            appt.ExternalClinicAppointmentId
        });
    }

    [HttpGet("webhook-logs")]
    public async Task<IActionResult> GetWebhookLogs(CancellationToken ct)
    {
        var clinic = await AuthenticateClinicAsync(ct);
        if (clinic == null)
            return Unauthorized(new { message = "مفتاح API غير صالح" });

        var logs = await _db.WebhookDeliveryLogs
            .AsNoTracking()
            .Where(l => l.ClinicId == clinic.Id)
            .OrderByDescending(l => l.Id)
            .Take(50)
            .ToListAsync(ct);

        return Ok(logs);
    }

    [HttpPost("webhook-logs/{logId:int}/retry")]
    public async Task<IActionResult> RetryWebhook(int logId, CancellationToken ct)
    {
        var clinic = await AuthenticateClinicAsync(ct);
        if (clinic == null)
            return Unauthorized(new { message = "مفتاح API غير صالح" });

        var log = await _db.WebhookDeliveryLogs
            .FirstOrDefaultAsync(l => l.Id == logId && l.ClinicId == clinic.Id, ct);

        if (log == null)
            return NotFound(new { message = "سجل الـ Webhook غير موجود" });

        if (_outbox != null)
        {
            var appt = await _db.Appointments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == log.AppointmentId, ct);
            if (appt != null)
            {
                _outbox.QueueAppointmentEvent(
                    OutboxEventTypes.AppointmentConfirmed,
                    appt,
                    webhookEventType: log.EventType,
                    correlationId: appt.BookingReference,
                    idempotencyKey: $"webhook-retry:{log.Id}:{Guid.NewGuid():N}");
                await _db.SaveChangesAsync(ct);
            }
        }
        else
        {
            await _webhookQueue.EnqueueAsync(new WebhookJob(log.AppointmentId, log.EventType), ct);
        }

        return Ok(new { message = "تمت إعادة جدولة إرسال الـ Webhook في الطابور الخلفي" });
    }
}
