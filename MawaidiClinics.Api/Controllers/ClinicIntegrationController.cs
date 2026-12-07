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
    private readonly IBookingLifecycleService _lifecycle;

    public ClinicIntegrationController(AppDbContext db, IWebhookQueue webhookQueue, IBookingLifecycleService lifecycle)
    {
        _db = db;
        _webhookQueue = webhookQueue;
        _lifecycle = lifecycle;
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

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.BookingReference == bookingReference && a.ClinicId == clinic.Id, ct);

        if (appt == null)
            return NotFound(new { message = "الموعد غير موجود لهذه العيادة" });

        if (!_lifecycle.CanTransition(appt.Status, request.NewStatus, StatusActorRole.ExternalClinic))
            return BadRequest(new { message = "انتقال الحالة غير مسموح من النظام الخارجي" });

        if (!string.IsNullOrWhiteSpace(request.ExternalClinicAppointmentId))
            appt.ExternalClinicAppointmentId = request.ExternalClinicAppointmentId.Trim();

        _lifecycle.RecordTransition(appt, request.NewStatus, StatusActorRole.ExternalClinic, $"ExternalClinic:{clinic.ClinicCode}", "ExternalSystemStatusUpdate", request.ExternalClinicAppointmentId);
        await _db.SaveChangesAsync(ct);

        if (request.NewStatus == AppointmentStatus.CancelledByClinic)
        {
            await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.cancelled"), ct);
        }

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

        await _webhookQueue.EnqueueAsync(new WebhookJob(log.AppointmentId, log.EventType), ct);
        return Ok(new { message = "تمت إعادة جدولة إرسال الـ Webhook في الطابور الخلفي" });
    }
}
