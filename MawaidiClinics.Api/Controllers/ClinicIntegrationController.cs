using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers;

[ApiController]
[Route("api/v1/integration")]
public class ClinicIntegrationController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IWebhookQueue _webhookQueue;
    private readonly IBookingTransactionService _bookingTx;
    private readonly IOutboxService? _outbox;

    public ClinicIntegrationController(
        AppDbContext db,
        IWebhookQueue webhookQueue,
        IBookingTransactionService bookingTx,
        IOutboxService? outbox = null)
    {
        _db = db;
        _webhookQueue = webhookQueue;
        _bookingTx = bookingTx;
        _outbox = outbox;
    }

    private async Task<Clinic?> AuthenticateClinicAsync(CancellationToken ct)
    {
        var apiKey = Request.Headers["X-API-Key"].ToString().Trim();
        if (string.IsNullOrEmpty(apiKey))
            return null;

        return await _db.Clinics
            .Include(c => c.CityArea)
            .FirstOrDefaultAsync(c => c.ApiKey == apiKey && c.IsActive, ct);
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

        clinic.WebhookUrl = string.IsNullOrWhiteSpace(request.WebhookUrl) ? null : request.WebhookUrl.Trim();
        await _db.SaveChangesAsync(ct);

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

        clinic.WebhookSecret = $"whsec_{Guid.NewGuid():N}";
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            message = "تم تجديد سر التوقيع بنجاح — احفظه في نظام العيادة للتحقق من HMAC-SHA256",
            webhookSecret = clinic.WebhookSecret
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
