using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Services;

public record ReviewOperationResult<T>(
    bool Succeeded,
    int StatusCode,
    string? ErrorMessageAr,
    T? Data,
    bool IsCreated = false);

public interface IReviewService
{
    Task<ClinicReviewsSummaryDto> BuildSummaryAsync(
        IQueryable<ClinicReview> query,
        string? callerPhone,
        CancellationToken ct = default);

    Task<ReviewOperationResult<(ClinicReviewDto Review, double ClinicRating)>> UpsertReviewAsync(
        int clinicId,
        UpsertReviewRequest request,
        string patientPhone,
        int? patientAccountId,
        string? fallbackName,
        CancellationToken ct = default);

    Task<ReviewOperationResult<int>> DeleteReviewAsync(
        int reviewId,
        string patientPhone,
        CancellationToken ct = default);
}

public sealed class ReviewService : IReviewService
{
    private readonly AppDbContext _db;
    private readonly IJordanTimeProvider _timeProvider;

    public ReviewService(AppDbContext db, IJordanTimeProvider timeProvider)
    {
        _db = db;
        _timeProvider = timeProvider;
    }

    public async Task<ClinicReviewsSummaryDto> BuildSummaryAsync(
        IQueryable<ClinicReview> query,
        string? callerPhone,
        CancellationToken ct = default)
    {
        var rows = await query
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Select(r => new
            {
                r.Id,
                r.ClinicId,
                r.DoctorId,
                DoctorNameAr = r.Doctor != null ? r.Doctor.FullNameAr : null,
                r.ReviewerName,
                r.PatientPhone,
                r.Rating,
                r.Comment,
                r.CreatedAt
            })
            .ToListAsync(ct);

        var total = rows.Count;
        var avg = total == 0 ? 0.0 : Math.Round(rows.Average(r => (double)r.Rating), 1);
        var dist = new Dictionary<int, int>
        {
            [5] = rows.Count(r => r.Rating == 5),
            [4] = rows.Count(r => r.Rating == 4),
            [3] = rows.Count(r => r.Rating == 3),
            [2] = rows.Count(r => r.Rating == 2),
            [1] = rows.Count(r => r.Rating == 1)
        };

        var reviews = rows.Select(r => new ClinicReviewDto(
            r.Id,
            r.ClinicId,
            r.DoctorId,
            r.DoctorNameAr,
            r.ReviewerName,
            r.Rating,
            r.Comment,
            r.CreatedAt,
            !string.IsNullOrEmpty(callerPhone) && r.PatientPhone == callerPhone)).ToList();

        return new ClinicReviewsSummaryDto(avg, total, dist, reviews);
    }

    public async Task<ReviewOperationResult<(ClinicReviewDto Review, double ClinicRating)>> UpsertReviewAsync(
        int clinicId,
        UpsertReviewRequest request,
        string patientPhone,
        int? patientAccountId,
        string? fallbackName,
        CancellationToken ct = default)
    {
        if (request.Rating is < 1 or > 5)
            return new(false, StatusCodes.Status400BadRequest, "التقييم يجب أن يكون بين 1 و 5 نجوم", default);

        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == clinicId && c.IsActive, ct);
        if (clinic == null)
            return new(false, StatusCodes.Status404NotFound, "العيادة غير موجودة", default);

        Doctor? targetDoctor = null;
        if (request.DoctorId.HasValue)
        {
            targetDoctor = await _db.Doctors
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == request.DoctorId.Value && d.ClinicId == clinicId && d.IsActive, ct);
            if (targetDoctor == null)
                return new(false, StatusCodes.Status400BadRequest, "الطبيب المحدد غير تابع لهذه العيادة", default);
        }

        var reviewerName = fallbackName?.Trim();
        if (patientAccountId.HasValue)
        {
            var account = await _db.PatientAccounts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == patientAccountId.Value, ct);
            if (account != null && !string.IsNullOrWhiteSpace(account.FullName))
                reviewerName = account.FullName.Trim();
        }
        if (string.IsNullOrWhiteSpace(reviewerName))
            reviewerName = "مراجع";

        var cleanComment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();
        if (cleanComment != null && cleanComment.Length > 1000)
            cleanComment = cleanComment[..1000];

        var existing = await _db.ClinicReviews.FirstOrDefaultAsync(
            r => r.ClinicId == clinicId && r.DoctorId == request.DoctorId && r.PatientPhone == patientPhone,
            ct);

        var isNew = existing == null;
        var utcNow = _timeProvider.UtcNow;
        if (existing == null)
        {
            existing = new ClinicReview
            {
                ClinicId = clinicId,
                DoctorId = request.DoctorId,
                PatientAccountId = patientAccountId,
                ReviewerName = reviewerName,
                PatientPhone = patientPhone,
                Rating = request.Rating,
                Comment = cleanComment,
                CreatedAt = utcNow
            };
            _db.ClinicReviews.Add(existing);
        }
        else
        {
            existing.ReviewerName = reviewerName;
            existing.PatientAccountId ??= patientAccountId;
            existing.Rating = request.Rating;
            existing.Comment = cleanComment;
            existing.UpdatedAt = utcNow;
        }

        await _db.SaveChangesAsync(ct);
        await RecalculateClinicRatingAsync(clinic, ct);

        var dto = new ClinicReviewDto(
            existing.Id,
            existing.ClinicId,
            existing.DoctorId,
            targetDoctor?.FullNameAr,
            existing.ReviewerName,
            existing.Rating,
            existing.Comment,
            existing.CreatedAt,
            IsOwnedByCaller: true);

        return new(
            true,
            isNew ? StatusCodes.Status201Created : StatusCodes.Status200OK,
            null,
            (dto, clinic.Rating),
            IsCreated: isNew);
    }

    public async Task<ReviewOperationResult<int>> DeleteReviewAsync(
        int reviewId,
        string patientPhone,
        CancellationToken ct = default)
    {
        var review = await _db.ClinicReviews.FirstOrDefaultAsync(r => r.Id == reviewId, ct);
        if (review == null)
            return new(false, StatusCodes.Status404NotFound, "التقييم غير موجود", 0);

        if (review.PatientPhone != patientPhone)
            return new(false, StatusCodes.Status403Forbidden, null, 0);

        var clinicId = review.ClinicId;
        _db.ClinicReviews.Remove(review);
        await _db.SaveChangesAsync(ct);

        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == clinicId, ct);
        if (clinic != null)
            await RecalculateClinicRatingAsync(clinic, ct);

        return new(true, StatusCodes.Status200OK, null, reviewId);
    }

    private async Task RecalculateClinicRatingAsync(Clinic clinic, CancellationToken ct)
    {
        var ratings = await _db.ClinicReviews
            .AsNoTracking()
            .Where(r => r.ClinicId == clinic.Id)
            .Select(r => r.Rating)
            .ToListAsync(ct);

        if (ratings.Count > 0)
        {
            clinic.Rating = Math.Round(ratings.Average(r => (double)r), 1);
            await _db.SaveChangesAsync(ct);
        }
    }
}
