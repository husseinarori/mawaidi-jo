using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers.Portal;

public class PortalSettingsAndTreatmentsController : PortalControllerBase
{
    private readonly AppDbContext _db;
    private readonly IAuditLogService _audit;
    private readonly IWebHostEnvironment _env;
    private readonly IJordanTimeProvider _timeProvider;

    public PortalSettingsAndTreatmentsController(
        AppDbContext db,
        IAuditLogService audit,
        IWebHostEnvironment env,
        IJordanTimeProvider timeProvider)
    {
        _db = db;
        _audit = audit;
        _env = env;
        _timeProvider = timeProvider;
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpPut("settings")]
    public async Task<IActionResult> UpdateSettings([FromBody] UpdateClinicSettingsRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);
        if (clinic == null) return NotFound();

        var mapsCheck = UrlSecurityValidator.ValidateGoogleMapsUrl(req.GoogleMapsUrl);
        if (!mapsCheck.IsValid)
            return BadRequest(new { message = mapsCheck.ErrorMessageAr });

        var webhookCheck = UrlSecurityValidator.ValidateWebhookUrl(req.WebhookUrl, allowHttpLocalhost: _env.IsDevelopment());
        if (!webhookCheck.IsValid)
            return BadRequest(new { message = webhookCheck.ErrorMessageAr });

        clinic.AutoApproveBookings = req.AutoApproveBookings;
        if (req.MaxPatientsPerHour.HasValue)
            clinic.MaxPatientsPerHour = Math.Clamp(req.MaxPatientsPerHour.Value, 1, 12);
        clinic.GoogleMapsUrl = mapsCheck.NormalizedUrl;
        clinic.WebhookUrl = webhookCheck.NormalizedUrl;

        await _db.SaveChangesAsync(ct);
        await _audit.LogHttpActorAsync("ClinicSettingsUpdated", "Clinic", clinic.Id.ToString(), "Success", clinicId,
            new { clinic.AutoApproveBookings, clinic.MaxPatientsPerHour }, ct);
        return Ok(new
        {
            message = "تم تحديث إعدادات العيادة بنجاح",
            clinic.AutoApproveBookings,
            clinic.MaxPatientsPerHour,
            clinic.GoogleMapsUrl,
            clinic.WebhookUrl
        });
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpGet("treatments")]
    public async Task<IActionResult> GetPortalTreatments(CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var items = await _db.ClinicTreatments
            .AsNoTracking()
            .Where(t => t.ClinicId == clinicId.Value)
            .OrderBy(t => t.CategoryAr ?? "")
            .ThenBy(t => t.Id)
            .Select(t => ToTreatmentDto(t))
            .ToListAsync(ct);

        return Ok(items);
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpPost("treatments")]
    public async Task<IActionResult> CreatePortalTreatment([FromBody] PortalUpsertTreatmentRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        if (string.IsNullOrWhiteSpace(req.NameAr))
            return BadRequest(new { message = "اسم الخدمة أو العلاج بالعربية مطلوب" });

        var entity = new ClinicTreatment
        {
            ClinicId = clinicId.Value,
            NameAr = req.NameAr.Trim(),
            NameEn = string.IsNullOrWhiteSpace(req.NameEn) ? null : req.NameEn.Trim(),
            CategoryAr = string.IsNullOrWhiteSpace(req.CategoryAr) ? null : req.CategoryAr.Trim(),
            CategoryEn = string.IsNullOrWhiteSpace(req.CategoryEn) ? null : req.CategoryEn.Trim(),
            DescriptionAr = string.IsNullOrWhiteSpace(req.DescriptionAr) ? null : req.DescriptionAr.Trim(),
            DescriptionEn = string.IsNullOrWhiteSpace(req.DescriptionEn) ? null : req.DescriptionEn.Trim(),
            PriceJod = req.PriceJod.HasValue && req.PriceJod.Value >= 0 ? req.PriceJod.Value : null,
            DurationMinutes = req.DurationMinutes.HasValue && req.DurationMinutes.Value > 0 ? req.DurationMinutes.Value : null,
            IsAvailable = req.IsAvailable,
            CreatedAt = _timeProvider.UtcNow
        };

        _db.ClinicTreatments.Add(entity);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetPortalTreatments), new { id = entity.Id }, new
        {
            message = "تمت إضافة الخدمة العلاجية بنجاح",
            treatment = ToTreatmentDto(entity)
        });
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpPut("treatments/{treatmentId:int}")]
    public async Task<IActionResult> UpdatePortalTreatment(
        int treatmentId,
        [FromBody] PortalUpsertTreatmentRequest req,
        CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var entity = await _db.ClinicTreatments.FirstOrDefaultAsync(t => t.Id == treatmentId, ct);
        if (entity == null) return NotFound(new { message = "الخدمة غير موجودة" });
        if (entity.ClinicId != clinicId.Value) return Forbid();

        if (string.IsNullOrWhiteSpace(req.NameAr))
            return BadRequest(new { message = "اسم الخدمة أو العلاج بالعربية مطلوب" });

        entity.NameAr = req.NameAr.Trim();
        entity.NameEn = string.IsNullOrWhiteSpace(req.NameEn) ? null : req.NameEn.Trim();
        entity.CategoryAr = string.IsNullOrWhiteSpace(req.CategoryAr) ? null : req.CategoryAr.Trim();
        entity.CategoryEn = string.IsNullOrWhiteSpace(req.CategoryEn) ? null : req.CategoryEn.Trim();
        entity.DescriptionAr = string.IsNullOrWhiteSpace(req.DescriptionAr) ? null : req.DescriptionAr.Trim();
        entity.DescriptionEn = string.IsNullOrWhiteSpace(req.DescriptionEn) ? null : req.DescriptionEn.Trim();
        entity.PriceJod = req.PriceJod.HasValue && req.PriceJod.Value >= 0 ? req.PriceJod.Value : null;
        entity.DurationMinutes = req.DurationMinutes.HasValue && req.DurationMinutes.Value > 0 ? req.DurationMinutes.Value : null;
        entity.IsAvailable = req.IsAvailable;

        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            message = "تم تحديث الخدمة العلاجية بنجاح",
            treatment = ToTreatmentDto(entity)
        });
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpDelete("treatments/{treatmentId:int}")]
    public async Task<IActionResult> DeletePortalTreatment(int treatmentId, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var entity = await _db.ClinicTreatments.FirstOrDefaultAsync(t => t.Id == treatmentId, ct);
        if (entity == null) return NotFound(new { message = "الخدمة غير موجودة" });
        if (entity.ClinicId != clinicId.Value) return Forbid();

        _db.ClinicTreatments.Remove(entity);
        await _db.SaveChangesAsync(ct);
        return Ok(new { message = "تم حذف الخدمة العلاجية بنجاح", treatmentId });
    }

    private static ClinicTreatmentDto ToTreatmentDto(ClinicTreatment t) => new(
        t.Id, t.ClinicId, t.NameAr, t.NameEn, t.CategoryAr, t.CategoryEn,
        t.DescriptionAr, t.DescriptionEn, t.PriceJod, t.DurationMinutes, t.IsAvailable);
}
