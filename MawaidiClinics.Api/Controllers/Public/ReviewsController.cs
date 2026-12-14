using System.Security.Claims;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers.Public;

[ApiController]
[Route("api/v1")]
public class ReviewsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IReviewService _reviews;

    public ReviewsController(AppDbContext db, IReviewService reviews)
    {
        _db = db;
        _reviews = reviews;
    }

    [AllowAnonymous]
    [HttpGet("clinics/{clinicId:int}/reviews")]
    public async Task<ActionResult<ClinicReviewsSummaryDto>> GetClinicReviews(int clinicId, CancellationToken ct)
    {
        if (!await _db.Clinics.AsNoTracking().AnyAsync(c => c.Id == clinicId && c.IsActive, ct))
            return NotFound(new { message = "العيادة غير موجودة" });

        var callerPhone = User.IsInRole("Patient") ? User.GetPatientPhone() : null;
        var summary = await _reviews.BuildSummaryAsync(
            _db.ClinicReviews.AsNoTracking().Include(r => r.Doctor).Where(r => r.ClinicId == clinicId),
            callerPhone,
            ct);
        return Ok(summary);
    }

    [AllowAnonymous]
    [HttpGet("doctors/{doctorId:int}/reviews")]
    public async Task<ActionResult<ClinicReviewsSummaryDto>> GetDoctorReviews(int doctorId, CancellationToken ct)
    {
        if (!await _db.Doctors.AsNoTracking().AnyAsync(d => d.Id == doctorId && d.IsActive, ct))
            return NotFound(new { message = "الطبيب غير موجود" });

        var callerPhone = User.IsInRole("Patient") ? User.GetPatientPhone() : null;
        var summary = await _reviews.BuildSummaryAsync(
            _db.ClinicReviews.AsNoTracking().Include(r => r.Doctor).Where(r => r.DoctorId == doctorId),
            callerPhone,
            ct);
        return Ok(summary);
    }

    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    [HttpPost("clinics/{clinicId:int}/reviews")]
    public async Task<IActionResult> UpsertClinicReview(
        int clinicId,
        [FromBody] UpsertReviewRequest request,
        CancellationToken ct)
    {
        var patientPhone = User.GetPatientPhone();
        if (string.IsNullOrWhiteSpace(patientPhone))
            return Unauthorized(new { message = "يرجى تسجيل الدخول بحساب مريض لإضافة تقييم" });

        var res = await _reviews.UpsertReviewAsync(
            clinicId,
            request,
            patientPhone,
            User.GetPatientId(),
            User.FindFirst(ClaimTypes.Name)?.Value,
            ct);

        if (!res.Succeeded)
            return StatusCode(res.StatusCode, new { message = res.ErrorMessageAr });

        var body = new { review = res.Data.Review, clinicRating = res.Data.ClinicRating };
        return res.IsCreated
            ? CreatedAtAction(nameof(GetClinicReviews), new { clinicId }, body)
            : Ok(body);
    }

    [Authorize(Policy = MawaidiPolicies.PatientOnly)]
    [HttpDelete("reviews/{reviewId:int}")]
    public async Task<IActionResult> DeleteReview(int reviewId, CancellationToken ct)
    {
        var patientPhone = User.GetPatientPhone();
        if (string.IsNullOrWhiteSpace(patientPhone))
            return Unauthorized();

        var res = await _reviews.DeleteReviewAsync(reviewId, patientPhone, ct);
        if (!res.Succeeded)
        {
            return res.StatusCode == StatusCodes.Status403Forbidden
                ? Forbid()
                : StatusCode(res.StatusCode, new { message = res.ErrorMessageAr });
        }

        return Ok(new { message = "تم حذف التقييم بنجاح", reviewId = res.Data });
    }
}
