using System.Security.Claims;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers;

[ApiController]
[Route("api/v1/portal")]
[Authorize(Roles = "ClinicOwner,Receptionist,ClinicAdmin")]
public class ClinicPortalController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ISlotEngineService _slotEngine;
    private readonly IWebhookQueue _webhookQueue;
    private readonly IBookingLifecycleService _lifecycle;
    private readonly IPatientNotificationService _notifications;
    private readonly IConfiguration _config;
    private readonly IWebHostEnvironment _env;

    public ClinicPortalController(
        AppDbContext db,
        ISlotEngineService slotEngine,
        IWebhookQueue webhookQueue,
        IBookingLifecycleService lifecycle,
        IPatientNotificationService notifications,
        IConfiguration config,
        IWebHostEnvironment env)
    {
        _db = db;
        _slotEngine = slotEngine;
        _webhookQueue = webhookQueue;
        _lifecycle = lifecycle;
        _notifications = notifications;
        _config = config;
        _env = env;
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] PortalLoginRequest req, CancellationToken ct)
    {
        var identifier = !string.IsNullOrWhiteSpace(req.UsernameOrEmail) ? req.UsernameOrEmail : req.ClinicCode;
        var (user, clinic, error) = await ClinicAuthController.AuthenticateClinicUserAsync(_db, identifier, req.Password, ct);
        if (user == null || clinic == null)
            return Unauthorized(new { message = error ?? "بيانات الدخول غير صحيحة" });

        var tokenString = ClinicAuthController.GeneratePortalJwt(_config, user, clinic);

        return Ok(new
        {
            token = tokenString,
            clinicId = clinic.Id,
            clinicCode = clinic.ClinicCode,
            nameAr = clinic.NameAr,
            autoApproveBookings = clinic.AutoApproveBookings,
            clinicUserId = user.Id,
            fullName = user.FullName,
            usernameOrEmail = user.UsernameOrEmail,
            role = user.Role
        });
    }

    private int? GetClinicId()
    {
        var claim = User.FindFirst("clinicId")?.Value;
        return int.TryParse(claim, out var id) ? id : null;
    }

    private int? GetClinicUserId()
    {
        var claim = User.FindFirst("clinicUserId")?.Value;
        return int.TryParse(claim, out var id) ? id : null;
    }

    private string GetCurrentRole()
    {
        var role = User.FindFirst(ClaimTypes.Role)?.Value ?? "ClinicOwner";
        return role == "ClinicAdmin" ? "ClinicOwner" : role;
    }

    private string GetCurrentFullName()
    {
        return User.FindFirst("fullName")?.Value
            ?? User.Identity?.Name
            ?? User.FindFirst("clinicNameAr")?.Value
            ?? "Clinic User";
    }

    private string GetActingUserLabel() => $"{GetCurrentRole()}: {GetCurrentFullName()}";

    private async Task<(Doctor? Doctor, IActionResult? ErrorResult)> FindOwnedDoctorAsync(
        int doctorId,
        int clinicId,
        bool includeRelations,
        CancellationToken ct)
    {
        IQueryable<Doctor> query = _db.Doctors;
        if (includeRelations)
        {
            query = query
                .Include(d => d.Specialty)
                .Include(d => d.Schedules)
                .Include(d => d.TimeOffs);
        }

        var doctor = await query.FirstOrDefaultAsync(d => d.Id == doctorId, ct);
        if (doctor == null)
            return (null, NotFound(new { message = "الطبيب غير موجود" }));

        if (doctor.ClinicId != clinicId)
            return (null, Forbid());

        return (doctor, null);
    }

    private static DateOnly GetJordanToday()
    {
        foreach (var id in new[] { "Jordan Standard Time", "Asia/Amman" })
        {
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(id);
                return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz));
            }
            catch { }
        }
        return DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));
    }

    private async Task<bool> ExceedsHourlyCapacityAsync(
        Clinic? clinic,
        int clinicId,
        DateOnly date,
        TimeSpan startTime,
        int? excludeAppointmentId,
        CancellationToken ct)
    {
        if (clinic == null || clinic.MaxPatientsPerHour <= 0)
            return false;

        var hourStart = new TimeSpan(startTime.Hours, 0, 0);
        var hourEnd = hourStart.Add(TimeSpan.FromHours(1));
        var query = _db.Appointments
            .Where(a => a.ClinicId == clinicId && a.AppointmentDate == date);

        if (excludeAppointmentId.HasValue)
            query = query.Where(a => a.Id != excludeAppointmentId.Value);

        var sameDayAppts = await query
            .Select(a => new { a.StartTime, a.Status })
            .ToListAsync(ct);

        var countInHour = sameDayAppts.Count(a =>
            a.StartTime >= hourStart &&
            a.StartTime < hourEnd &&
            a.Status != AppointmentStatus.CancelledByPatient &&
            a.Status != AppointmentStatus.CancelledByClinic &&
            a.Status != AppointmentStatus.RejectedByClinic);

        return countInHour >= clinic.MaxPatientsPerHour;
    }

    private static string ResolveIntegrationStatus(Appointment appt, string? webhookUrl)
    {
        if (appt.Status == AppointmentStatus.SyncedWithClinic || !string.IsNullOrWhiteSpace(appt.ExternalClinicAppointmentId))
            return "Synced";
        return string.IsNullOrWhiteSpace(webhookUrl) ? "NotRequired" : "PendingSync";
    }

    private static object MapPortalDoctorDto(Doctor d, DateOnly jordanToday)
    {
        return new
        {
            d.Id,
            d.ClinicId,
            d.SpecialtyId,
            specialtyNameAr = d.Specialty?.NameAr ?? "",
            specialtyNameEn = d.Specialty?.NameEn ?? "",
            d.FullNameAr,
            d.TitleAr,
            d.ConsultationFeeJod,
            d.SlotDurationMinutes,
            d.BioAr,
            d.ExperienceYears,
            d.PhotoUrl,
            d.IsActive,
            schedules = d.Schedules
                .OrderBy(s => s.DayOfWeek)
                .Select(s => new
                {
                    dayOfWeek = (int)s.DayOfWeek,
                    startTime = s.StartTime.ToString(@"hh\:mm"),
                    endTime = s.EndTime.ToString(@"hh\:mm"),
                    breakStart = s.BreakStart?.ToString(@"hh\:mm"),
                    breakEnd = s.BreakEnd?.ToString(@"hh\:mm"),
                    s.IsWorkingDay
                }),
            upcomingLeaves = d.TimeOffs
                .Where(t => t.Date >= jordanToday)
                .OrderBy(t => t.Date)
                .ThenBy(t => t.StartTime)
                .Select(t => new
                {
                    t.Id,
                    date = t.Date,
                    startTime = t.StartTime?.ToString(@"hh\:mm"),
                    endTime = t.EndTime?.ToString(@"hh\:mm"),
                    t.ReasonAr
                })
        };
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard([FromQuery] DateOnly? date, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var jordanToday = GetJordanToday();
        var targetDate = date ?? jordanToday;
        var clinic = await _db.Clinics
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);
        if (clinic == null) return NotFound();

        static bool IsCancelledOrRejected(AppointmentStatus st) =>
            st == AppointmentStatus.CancelledByPatient ||
            st == AppointmentStatus.CancelledByClinic ||
            st == AppointmentStatus.RejectedByClinic;

        static bool IsConfirmedLike(AppointmentStatus st) =>
            st == AppointmentStatus.Confirmed || st == AppointmentStatus.SyncedWithClinic;

        var scopedQuery = _db.Appointments
            .AsNoTracking()
            .Where(a => a.ClinicId == clinicId.Value);
        if (date.HasValue)
            scopedQuery = scopedQuery.Where(a => a.AppointmentDate == date.Value);

        var statusCounts = await scopedQuery
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var pendingCount = statusCounts.Where(x => x.Status == AppointmentStatus.Pending).Sum(x => x.Count);
        var confirmedCount = statusCounts.Where(x => IsConfirmedLike(x.Status)).Sum(x => x.Count);
        var completedCount = statusCounts.Where(x => x.Status == AppointmentStatus.Completed).Sum(x => x.Count);
        var cancelledCount = statusCounts.Where(x => IsCancelledOrRejected(x.Status)).Sum(x => x.Count);
        var scopedTotalCount = statusCounts.Sum(x => x.Count);
        var allTimeTotalCount = await _db.Appointments
            .AsNoTracking()
            .CountAsync(a => a.ClinicId == clinicId.Value, ct);

        var trendStart = jordanToday.AddDays(-7);
        var trendEnd = trendStart.AddDays(13);
        var windowAppts = await _db.Appointments
            .AsNoTracking()
            .Where(a => a.ClinicId == clinicId.Value && a.AppointmentDate >= trendStart && a.AppointmentDate <= trendEnd)
            .Select(a => new { a.AppointmentDate, a.DoctorId, a.Status })
            .ToListAsync(ct);

        var todayList = windowAppts.Where(a => a.AppointmentDate == jordanToday).ToList();

        var trendDays = Enumerable.Range(0, 14)
            .Select(offset =>
            {
                var d = trendStart.AddDays(offset);
                var dayItems = windowAppts.Where(a => a.AppointmentDate == d).ToList();
                return new
                {
                    date = d,
                    total = dayItems.Count,
                    confirmed = dayItems.Count(a => IsConfirmedLike(a.Status)),
                    completed = dayItems.Count(a => a.Status == AppointmentStatus.Completed),
                    cancelled = dayItems.Count(a => IsCancelledOrRejected(a.Status))
                };
            })
            .ToList();

        var doctors = await _db.Doctors
            .AsNoTracking()
            .Include(d => d.Specialty)
            .Where(d => d.ClinicId == clinicId.Value && d.IsActive)
            .OrderBy(d => d.Id)
            .ToListAsync(ct);

        var docTotals = (await _db.Appointments
            .AsNoTracking()
            .Where(a => a.ClinicId == clinicId.Value)
            .GroupBy(a => a.DoctorId)
            .Select(g => new { DoctorId = g.Key, TotalCount = g.Count() })
            .ToListAsync(ct))
            .ToDictionary(x => x.DoctorId, x => x.TotalCount);

        var doctorsOverview = doctors.Select(d => new
        {
            id = d.Id,
            fullNameAr = d.FullNameAr,
            titleAr = d.TitleAr,
            specialtyNameAr = d.Specialty?.NameAr ?? "",
            consultationFeeJod = d.ConsultationFeeJod,
            slotDurationMinutes = d.SlotDurationMinutes,
            todayCount = todayList.Count(a => a.DoctorId == d.Id && !IsCancelledOrRejected(a.Status)),
            totalCount = docTotals.GetValueOrDefault(d.Id, 0)
        }).ToList();

        var recentActivity = await _db.AppointmentStatusHistories
            .AsNoTracking()
            .Include(h => h.Appointment)
            .Where(h => h.Appointment != null && h.Appointment.ClinicId == clinicId.Value)
            .OrderByDescending(h => h.ChangedAt)
            .Take(8)
            .Select(h => new
            {
                h.Id,
                h.AppointmentId,
                bookingReference = h.Appointment != null ? h.Appointment.BookingReference : "",
                patientName = h.Appointment != null ? h.Appointment.PatientName : "",
                previousStatus = h.PreviousStatus,
                newStatus = h.NewStatus,
                h.ChangedBy,
                h.ChangedAt,
                h.Reason,
                h.Notes
            })
            .ToListAsync(ct);

        var recentAppointments = (await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Doctor)
            .Where(a => a.ClinicId == clinicId.Value)
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Take(6)
            .Select(a => new
            {
                a.Id,
                bookingReference = a.BookingReference,
                patientName = a.PatientName,
                doctorNameAr = a.Doctor != null ? a.Doctor.FullNameAr : "",
                appointmentDate = a.AppointmentDate,
                a.StartTime,
                status = a.Status
            })
            .ToListAsync(ct))
            .Select(a => new
            {
                a.Id,
                a.bookingReference,
                a.patientName,
                a.doctorNameAr,
                a.appointmentDate,
                startTime = a.StartTime.ToString(@"hh\:mm"),
                a.status,
                statusLabelAr = PatientBookingController.MapStatusAr(a.status)
            })
            .ToList();

        var upcomingAppointments = (await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .Where(a => a.ClinicId == clinicId.Value
                     && a.AppointmentDate >= jordanToday
                     && a.Status != AppointmentStatus.CancelledByPatient
                     && a.Status != AppointmentStatus.CancelledByClinic
                     && a.Status != AppointmentStatus.RejectedByClinic
                     && a.Status != AppointmentStatus.Completed)
            .OrderBy(a => a.AppointmentDate)
            .ThenBy(a => a.StartTime)
            .Take(6)
            .Select(a => new
            {
                a.Id,
                bookingReference = a.BookingReference,
                patientName = a.PatientName,
                patientPhone = a.PatientPhone,
                doctorNameAr = a.Doctor != null ? a.Doctor.FullNameAr : "",
                specialtyNameAr = a.Doctor != null && a.Doctor.Specialty != null ? a.Doctor.Specialty.NameAr : "",
                appointmentDate = a.AppointmentDate,
                a.StartTime,
                status = a.Status
            })
            .ToListAsync(ct))
            .Select(a => new
            {
                a.Id,
                a.bookingReference,
                a.patientName,
                a.patientPhone,
                a.doctorNameAr,
                a.specialtyNameAr,
                a.appointmentDate,
                startTime = a.StartTime.ToString(@"hh\:mm"),
                a.status,
                statusLabelAr = PatientBookingController.MapStatusAr(a.status)
            })
            .ToList();

        return Ok(new
        {
            clinicId = clinic.Id,
            clinicCode = clinic.ClinicCode,
            clinicNameAr = clinic.NameAr,
            currentUser = new
            {
                id = GetClinicUserId(),
                fullName = GetCurrentFullName(),
                role = GetCurrentRole()
            },
            date = targetDate,
            todayDate = jordanToday,
            autoApproveBookings = clinic.AutoApproveBookings,
            maxPatientsPerHour = clinic.MaxPatientsPerHour,
            googleMapsUrl = clinic.GoogleMapsUrl,
            webhookUrl = clinic.WebhookUrl,
            pendingApprovalCount = pendingCount,
            confirmedTodayCount = confirmedCount,
            completedTodayCount = completedCount,
            cancelledTodayCount = cancelledCount,
            totalTodayCount = scopedTotalCount,
            allTimeTotalCount,
            todayAppointmentsCount = todayList.Count,
            todayPendingCount = todayList.Count(a => a.Status == AppointmentStatus.Pending),
            todayConfirmedCount = todayList.Count(a => IsConfirmedLike(a.Status)),
            todayCompletedCount = todayList.Count(a => a.Status == AppointmentStatus.Completed),
            todayCancelledCount = todayList.Count(a => IsCancelledOrRejected(a.Status)),
            trendDays,
            doctorsOverview,
            recentActivity,
            recentAppointments,
            upcomingAppointments
        });
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
    [HttpGet("specialties")]
    public async Task<IActionResult> GetSpecialtiesLookup(CancellationToken ct)
    {
        var items = await _db.Specialties
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .Select(s => new { s.Id, s.NameAr, s.NameEn, s.IconName })
            .ToListAsync(ct);
        return Ok(items);
    }

    [HttpGet("doctors")]
    public async Task<IActionResult> GetPortalDoctors(CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var jordanToday = GetJordanToday();
        var docs = await _db.Doctors
            .AsNoTracking()
            .Include(d => d.Specialty)
            .Include(d => d.Schedules)
            .Include(d => d.TimeOffs)
            .Where(d => d.ClinicId == clinicId.Value)
            .OrderByDescending(d => d.IsActive)
            .ThenBy(d => d.Id)
            .ToListAsync(ct);

        return Ok(docs.Select(d => MapPortalDoctorDto(d, jordanToday)));
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
    [HttpPost("doctors/upload-photo")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> UploadDoctorPhoto(IFormFile? file, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        if (file == null || file.Length <= 0)
            return BadRequest(new { message = "يرجى اختيار ملف صورة صالح" });

        if (file.Length > 5 * 1024 * 1024)
            return BadRequest(new { message = "الحد الأقصى لحجم الصورة 5 ميجابايت" });

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var allowedExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".gif" };
        if (string.IsNullOrEmpty(ext) || !allowedExts.Contains(ext))
        {
            if (file.ContentType.Equals("image/png", StringComparison.OrdinalIgnoreCase)) ext = ".png";
            else if (file.ContentType.Equals("image/webp", StringComparison.OrdinalIgnoreCase)) ext = ".webp";
            else if (file.ContentType.Equals("image/gif", StringComparison.OrdinalIgnoreCase)) ext = ".gif";
            else if (file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) ext = ".jpg";
            else return BadRequest(new { message = "يُسمح فقط برفع الصور (JPG, PNG, WEBP, GIF)" });
        }

        var webRoot = string.IsNullOrWhiteSpace(_env.WebRootPath)
            ? Path.Combine(_env.ContentRootPath, "wwwroot")
            : _env.WebRootPath;
        var uploadDir = Path.Combine(webRoot, "uploads", "doctors");
        Directory.CreateDirectory(uploadDir);

        var fileName = $"doc_{clinicId.Value}_{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(uploadDir, fileName);

        await using (var stream = new FileStream(fullPath, FileMode.Create))
        {
            await file.CopyToAsync(stream, ct);
        }

        return Ok(new
        {
            photoUrl = $"/uploads/doctors/{fileName}",
            message = "تم رفع الصورة الشخصية بنجاح"
        });
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
    [HttpPost("doctors")]
    public async Task<IActionResult> CreateDoctor([FromBody] PortalUpsertDoctorRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var specialty = await _db.Specialties.FirstOrDefaultAsync(s => s.Id == req.SpecialtyId, ct);
        if (specialty == null)
            return BadRequest(new { message = "التخصص المختار غير موجود" });

        var doctor = new Doctor
        {
            ClinicId = clinicId.Value,
            SpecialtyId = specialty.Id,
            FullNameAr = req.FullNameAr.Trim(),
            TitleAr = (req.TitleAr ?? "").Trim(),
            ConsultationFeeJod = Math.Max(0, req.ConsultationFeeJod),
            SlotDurationMinutes = Math.Clamp(req.SlotDurationMinutes <= 0 ? 30 : req.SlotDurationMinutes, 10, 180),
            BioAr = string.IsNullOrWhiteSpace(req.BioAr) ? null : req.BioAr.Trim(),
            ExperienceYears = req.ExperienceYears,
            PhotoUrl = string.IsNullOrWhiteSpace(req.PhotoUrl) ? null : req.PhotoUrl.Trim(),
            IsActive = req.IsActive ?? true
        };

        _db.Doctors.Add(doctor);
        await _db.SaveChangesAsync(ct);

        // Create default Sun-Thu 09:00-17:00 schedule so slots are immediately bookable
        foreach (DayOfWeek day in Enum.GetValues<DayOfWeek>())
        {
            var isWork = day != DayOfWeek.Friday && day != DayOfWeek.Saturday;
            _db.DoctorSchedules.Add(new DoctorSchedule
            {
                DoctorId = doctor.Id,
                DayOfWeek = day,
                StartTime = new TimeSpan(9, 0, 0),
                EndTime = new TimeSpan(17, 0, 0),
                IsWorkingDay = isWork
            });
        }
        await _db.SaveChangesAsync(ct);

        var loaded = await _db.Doctors
            .AsNoTracking()
            .Include(d => d.Specialty)
            .Include(d => d.Schedules)
            .Include(d => d.TimeOffs)
            .FirstAsync(d => d.Id == doctor.Id, ct);

        return CreatedAtAction(nameof(GetPortalDoctors), new
        {
            message = "تمت إضافة الطبيب بنجاح",
            doctor = MapPortalDoctorDto(loaded, GetJordanToday())
        });
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
    [HttpPut("doctors/{doctorId:int}")]
    public async Task<IActionResult> UpdateDoctor(int doctorId, [FromBody] PortalUpsertDoctorRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var (doctor, err) = await FindOwnedDoctorAsync(doctorId, clinicId.Value, includeRelations: true, ct);
        if (err != null || doctor == null) return err!;

        var specialty = await _db.Specialties.FirstOrDefaultAsync(s => s.Id == req.SpecialtyId, ct);
        if (specialty == null)
            return BadRequest(new { message = "التخصص المختار غير موجود" });

        doctor.SpecialtyId = specialty.Id;
        doctor.Specialty = specialty;
        doctor.FullNameAr = req.FullNameAr.Trim();
        doctor.TitleAr = (req.TitleAr ?? "").Trim();
        doctor.ConsultationFeeJod = Math.Max(0, req.ConsultationFeeJod);
        doctor.SlotDurationMinutes = Math.Clamp(req.SlotDurationMinutes <= 0 ? 30 : req.SlotDurationMinutes, 10, 180);
        doctor.BioAr = string.IsNullOrWhiteSpace(req.BioAr) ? null : req.BioAr.Trim();
        doctor.ExperienceYears = req.ExperienceYears;
        doctor.PhotoUrl = string.IsNullOrWhiteSpace(req.PhotoUrl) ? null : req.PhotoUrl.Trim();
        if (req.IsActive.HasValue)
            doctor.IsActive = req.IsActive.Value;

        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            message = "تم تحديث بيانات الطبيب بنجاح",
            doctor = MapPortalDoctorDto(doctor, GetJordanToday())
        });
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
    [HttpPatch("doctors/{doctorId:int}/status")]
    public async Task<IActionResult> ToggleDoctorStatus(int doctorId, [FromBody] PortalDoctorStatusRequest? req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var (doctor, err) = await FindOwnedDoctorAsync(doctorId, clinicId.Value, includeRelations: false, ct);
        if (err != null || doctor == null) return err!;

        doctor.IsActive = req?.IsActive ?? !doctor.IsActive;
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            message = doctor.IsActive ? "تم تفعيل الطبيب" : "تم إيقاف الطبيب",
            doctor.Id,
            doctor.IsActive
        });
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
    [HttpPut("doctors/{doctorId:int}/schedules")]
    public async Task<IActionResult> UpdateDoctorSchedules(
        int doctorId,
        [FromBody] PortalUpdateDoctorSchedulesRequest req,
        CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var (doctor, err) = await FindOwnedDoctorAsync(doctorId, clinicId.Value, includeRelations: true, ct);
        if (err != null || doctor == null) return err!;

        foreach (var item in req.Schedules)
        {
            if (item.DayOfWeek < 0 || item.DayOfWeek > 6)
                return BadRequest(new { message = "رقم اليوم غير صالح" });

            if (item.IsWorkingDay && item.StartTime >= item.EndTime)
                return BadRequest(new { message = "وقت البداية يجب أن يكون قبل وقت النهاية" });

            if (item.BreakStart.HasValue && item.BreakEnd.HasValue && item.BreakStart.Value >= item.BreakEnd.Value)
                return BadRequest(new { message = "وقت بداية الاستراحة يجب أن يكون قبل نهايتها" });
        }

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        foreach (var item in req.Schedules)
        {
            var dow = (DayOfWeek)item.DayOfWeek;
            var existing = doctor.Schedules.FirstOrDefault(s => s.DayOfWeek == dow);
            if (existing == null)
            {
                existing = new DoctorSchedule { DoctorId = doctor.Id, DayOfWeek = dow };
                _db.DoctorSchedules.Add(existing);
            }

            existing.StartTime = item.StartTime;
            existing.EndTime = item.EndTime;
            existing.BreakStart = item.BreakStart;
            existing.BreakEnd = item.BreakEnd;
            existing.IsWorkingDay = item.IsWorkingDay;
        }

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var updated = await _db.Doctors
            .AsNoTracking()
            .Include(d => d.Specialty)
            .Include(d => d.Schedules)
            .Include(d => d.TimeOffs)
            .FirstAsync(d => d.Id == doctor.Id, ct);

        return Ok(new
        {
            message = "تم حفظ جدول دوام الطبيب بنجاح",
            doctor = MapPortalDoctorDto(updated, GetJordanToday())
        });
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
    [HttpPost("doctors/{doctorId:int}/leaves")]
    public async Task<IActionResult> AddDoctorLeave(
        int doctorId,
        [FromBody] PortalAddDoctorLeaveRequest req,
        CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var (doctor, err) = await FindOwnedDoctorAsync(doctorId, clinicId.Value, includeRelations: false, ct);
        if (err != null || doctor == null) return err!;

        if (req.StartTime.HasValue && req.EndTime.HasValue && req.StartTime.Value >= req.EndTime.Value)
            return BadRequest(new { message = "وقت بداية الإجازة يجب أن يكون قبل نهايتها" });

        var leave = new DoctorTimeOff
        {
            DoctorId = doctor.Id,
            Date = req.Date,
            StartTime = req.StartTime,
            EndTime = req.EndTime,
            ReasonAr = string.IsNullOrWhiteSpace(req.ReasonAr) ? "إجازة / توقف مجدول" : req.ReasonAr.Trim()
        };

        _db.DoctorTimeOffs.Add(leave);
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            message = "تمت إضافة الإجازة للطبيب بنجاح",
            leave = new
            {
                leave.Id,
                leave.Date,
                startTime = leave.StartTime?.ToString(@"hh\:mm"),
                endTime = leave.EndTime?.ToString(@"hh\:mm"),
                leave.ReasonAr
            }
        });
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
    [HttpDelete("doctors/{doctorId:int}/leaves/{leaveId:int}")]
    public async Task<IActionResult> DeleteDoctorLeave(int doctorId, int leaveId, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var (doctor, err) = await FindOwnedDoctorAsync(doctorId, clinicId.Value, includeRelations: false, ct);
        if (err != null || doctor == null) return err!;

        var leave = await _db.DoctorTimeOffs
            .FirstOrDefaultAsync(t => t.Id == leaveId && t.DoctorId == doctor.Id, ct);
        if (leave == null)
            return NotFound(new { message = "سجل الإجازة غير موجود" });

        _db.DoctorTimeOffs.Remove(leave);
        await _db.SaveChangesAsync(ct);

        return Ok(new { message = "تم حذف الإجازة بنجاح", leaveId });
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
    [HttpGet("staff")]
    public async Task<IActionResult> GetStaff(CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var users = await _db.ClinicUsers
            .AsNoTracking()
            .Where(u => u.ClinicId == clinicId.Value)
            .OrderBy(u => u.Role == "ClinicOwner" ? 0 : 1)
            .ThenBy(u => u.Id)
            .Select(u => new
            {
                u.Id,
                u.ClinicId,
                u.FullName,
                u.UsernameOrEmail,
                u.Role,
                u.IsActive,
                u.CreatedAt
            })
            .ToListAsync(ct);

        return Ok(users);
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
    [HttpPost("staff")]
    public async Task<IActionResult> CreateStaff([FromBody] PortalCreateStaffRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var username = req.UsernameOrEmail.Trim();
        var lower = username.ToLowerInvariant();
        if (await _db.ClinicUsers.AnyAsync(u => u.UsernameOrEmail.ToLower() == lower, ct))
            return Conflict(new { message = "اسم المستخدم أو البريد مستخدم مسبقاً" });

        var requestedRole = (req.Role ?? "Receptionist").Trim();
        var role = requestedRole == "ClinicOwner" ? "ClinicOwner" : "Receptionist";

        var staff = new ClinicUser
        {
            ClinicId = clinicId.Value,
            FullName = req.FullName.Trim(),
            UsernameOrEmail = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password),
            Role = role,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        _db.ClinicUsers.Add(staff);
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            message = "تم إنشاء حساب الموظف بنجاح",
            staff = new
            {
                staff.Id,
                staff.ClinicId,
                staff.FullName,
                staff.UsernameOrEmail,
                staff.Role,
                staff.IsActive,
                staff.CreatedAt
            }
        });
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
    [HttpPatch("staff/{userId:int}/status")]
    public async Task<IActionResult> ToggleStaffStatus(
        int userId,
        [FromBody] PortalStaffStatusRequest? req,
        CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var user = await _db.ClinicUsers.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null)
            return NotFound(new { message = "حساب الموظف غير موجود" });

        if (user.ClinicId != clinicId.Value)
            return Forbid();

        var currentUserId = GetClinicUserId();
        var nextState = req?.IsActive ?? !user.IsActive;
        if (currentUserId.HasValue && currentUserId.Value == user.Id && !nextState)
            return BadRequest(new { message = "لا يمكنك إيقاف حسابك الحالي أثناء تسجيل الدخول" });

        user.IsActive = nextState;
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            message = user.IsActive ? "تم تفعيل حساب الموظف" : "تم إيقاف حساب الموظف",
            user.Id,
            user.IsActive
        });
    }

    [HttpGet("blocked-patients")]
    public async Task<IActionResult> GetBlockedPatients(CancellationToken ct)
    {
        var list = await _db.BlockedPatients
            .AsNoTracking()
            .OrderByDescending(b => b.BlockedAtUtc)
            .Select(b => new { b.Id, b.PatientPhone, b.ReasonAr, b.BlockedAtUtc })
            .ToListAsync(ct);
        return Ok(list);
    }

    [HttpPost("blocked-patients")]
    public async Task<IActionResult> BlockPatient([FromBody] BlockPatientRequest req, CancellationToken ct)
    {
        var phone = (req.PatientPhone ?? "").Trim();
        if (string.IsNullOrWhiteSpace(phone))
            return BadRequest(new { message = "رقم الهاتف مطلوب" });

        var existing = await _db.BlockedPatients.FirstOrDefaultAsync(b => b.PatientPhone == phone, ct);
        if (existing == null)
        {
            _db.BlockedPatients.Add(new BlockedPatient
            {
                PatientPhone = phone,
                ReasonAr = string.IsNullOrWhiteSpace(req.ReasonAr) ? "حظر من بوابة العيادة" : req.ReasonAr.Trim(),
                BlockedAtUtc = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);
        }

        return Ok(new { message = "تم حظر رقم الهاتف بنجاح", phone });
    }

    [HttpDelete("blocked-patients/{phone}")]
    public async Task<IActionResult> UnblockPatient(string phone, CancellationToken ct)
    {
        var decoded = Uri.UnescapeDataString(phone).Trim();
        var existing = await _db.BlockedPatients.FirstOrDefaultAsync(b => b.PatientPhone == decoded, ct);
        if (existing != null)
        {
            _db.BlockedPatients.Remove(existing);
            await _db.SaveChangesAsync(ct);
        }

        return Ok(new { message = "تم فك الحظر عن رقم الهاتف", phone = decoded });
    }

    [HttpGet("appointments")]
    public async Task<IActionResult> GetAppointments([FromQuery] DateOnly? date, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var clinic = await _db.Clinics
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);

        var query = _db.Appointments
            .AsNoTracking()
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .Where(a => a.ClinicId == clinicId.Value);

        if (date.HasValue)
            query = query.Where(a => a.AppointmentDate == date.Value);

        var rawList = await query
            .OrderBy(a => a.AppointmentDate)
            .ThenBy(a => a.StartTime)
            .Take(500)
            .ToListAsync(ct);
        var apptIds = rawList.Select(a => a.Id).ToList();

        var historyReasons = apptIds.Count == 0
            ? new List<(int AppointmentId, string? Reason)>()
            : (await _db.AppointmentStatusHistories
                .AsNoTracking()
                .Where(h => apptIds.Contains(h.AppointmentId) && (h.Reason == "ManualClinicBooking" || h.Reason == "PatientCheckedIn"))
                .Select(h => new { h.AppointmentId, h.Reason })
                .ToListAsync(ct))
                .Select(h => (h.AppointmentId, h.Reason))
                .ToList();

        var manualIds = historyReasons.Where(h => h.Reason == "ManualClinicBooking").Select(h => h.AppointmentId).ToHashSet();
        var checkedInIds = historyReasons.Where(h => h.Reason == "PatientCheckedIn").Select(h => h.AppointmentId).ToHashSet();

        var items = rawList
            .OrderBy(a => a.AppointmentDate)
            .ThenBy(a => a.StartTime)
            .Select(a => new
            {
                a.Id,
                bookingReference = a.BookingReference ?? "",
                a.DoctorId,
                doctorNameAr = a.Doctor?.FullNameAr ?? "",
                doctorTitleAr = a.Doctor?.TitleAr ?? "",
                specialtyNameAr = a.Doctor?.Specialty?.NameAr ?? "",
                consultationFeeJod = a.Doctor?.ConsultationFeeJod ?? 0m,
                patientName = a.PatientName ?? "",
                patientPhone = a.PatientPhone ?? "",
                a.VisitType,
                visitTypeLabelAr = a.VisitType == VisitType.FollowUp ? "مراجعة" : "كشف جديد",
                patientNotes = a.PatientNotes,
                clinicDecisionNote = a.ClinicDecisionNote,
                proposedDate = a.ProposedDate,
                proposedStartTime = a.ProposedStartTime.HasValue ? a.ProposedStartTime.Value.ToString(@"hh\:mm") : null,
                appointmentDate = a.AppointmentDate,
                startTime = a.StartTime.ToString(@"hh\:mm"),
                endTime = a.EndTime.ToString(@"hh\:mm"),
                status = a.Status,
                statusLabelAr = PatientBookingController.MapStatusAr(a.Status),
                a.ExternalClinicAppointmentId,
                bookingSource = manualIds.Contains(a.Id) ? "ManualClinic" : "OnlinePortal",
                isCheckedIn = checkedInIds.Contains(a.Id),
                integrationStatus = ResolveIntegrationStatus(a, clinic?.WebhookUrl),
                a.CreatedAt,
                a.UpdatedAt
            })
            .ToList();

        return Ok(items);
    }

    [HttpGet("appointments/{id:int}")]
    public async Task<IActionResult> GetAppointmentDetails(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var clinic = await _db.Clinics
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);

        var appt = await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Doctor)
                .ThenInclude(d => d!.Specialty)
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);

        if (appt == null)
            return NotFound(new { message = "الموعد غير موجود" });

        var histories = await _db.AppointmentStatusHistories
            .AsNoTracking()
            .Where(h => h.AppointmentId == appt.Id)
            .OrderByDescending(h => h.ChangedAt)
            .ThenByDescending(h => h.Id)
            .Select(h => new
            {
                h.Id,
                h.PreviousStatus,
                previousStatusLabelAr = PatientBookingController.MapStatusAr(h.PreviousStatus),
                h.NewStatus,
                newStatusLabelAr = PatientBookingController.MapStatusAr(h.NewStatus),
                h.ChangedBy,
                h.ChangedAt,
                h.Reason,
                h.Notes
            })
            .ToListAsync(ct);

        var webhookLogs = await _db.WebhookDeliveryLogs
            .AsNoTracking()
            .Where(w => w.AppointmentId == appt.Id && w.ClinicId == clinicId.Value)
            .OrderByDescending(w => w.SentAt)
            .Take(5)
            .Select(w => new
            {
                w.Id,
                w.EventType,
                w.ResponseStatusCode,
                w.IsSuccess,
                w.AttemptCount,
                w.SentAt
            })
            .ToListAsync(ct);

        var isManual = histories.Any(h => h.Reason == "ManualClinicBooking");
        var isCheckedIn = histories.Any(h => h.Reason == "PatientCheckedIn");

        return Ok(new
        {
            appt.Id,
            bookingReference = appt.BookingReference,
            appt.ClinicId,
            clinicNameAr = clinic?.NameAr ?? "",
            appt.DoctorId,
            doctorNameAr = appt.Doctor?.FullNameAr ?? "",
            doctorTitleAr = appt.Doctor?.TitleAr ?? "",
            specialtyNameAr = appt.Doctor?.Specialty?.NameAr ?? "",
            consultationFeeJod = appt.Doctor?.ConsultationFeeJod ?? 0m,
            appt.PatientName,
            appt.PatientPhone,
            appt.VisitType,
            visitTypeLabelAr = appt.VisitType == VisitType.FollowUp ? "مراجعة" : "كشف جديد",
            appt.PatientNotes,
            appt.ClinicDecisionNote,
            appt.ProposedDate,
            proposedStartTime = appt.ProposedStartTime?.ToString(@"hh\:mm"),
            appt.AppointmentDate,
            startTime = appt.StartTime.ToString(@"hh\:mm"),
            endTime = appt.EndTime.ToString(@"hh\:mm"),
            appt.Status,
            statusLabelAr = PatientBookingController.MapStatusAr(appt.Status),
            appt.ExternalClinicAppointmentId,
            bookingSource = isManual ? "ManualClinic" : "OnlinePortal",
            isCheckedIn,
            integrationStatus = ResolveIntegrationStatus(appt, clinic?.WebhookUrl),
            appt.CreatedAt,
            appt.UpdatedAt,
            statusHistory = histories,
            webhookLogs
        });
    }

    [HttpPost("appointments/{id:int}/approve")]
    public async Task<IActionResult> ApproveAppointment(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.Confirmed, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن تأكيد الموعد في حالته الحالية" });

        appt.ClinicDecisionNote = "تم تأكيد الموعد من قبل العيادة";
        _lifecycle.RecordTransition(appt, AppointmentStatus.Confirmed, StatusActorRole.ClinicAdmin, GetActingUserLabel(), "ClinicApproved", appt.ClinicDecisionNote);
        _notifications.QueueNotification(
            appt.PatientPhone, appt.Id, appt.BookingReference, "BookingAccepted",
            "تم قبول وتأكيد موعدك", "Appointment Confirmed",
            $"وافقت العيادة على موعدك رقم {appt.BookingReference} بتاريخ {appt.AppointmentDate:yyyy-MM-dd} الساعة {appt.StartTime:hh\\:mm}",
            $"Clinic approved your booking {appt.BookingReference} for {appt.AppointmentDate:yyyy-MM-dd} at {appt.StartTime:hh\\:mm}");
        await _db.SaveChangesAsync(ct);

        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.confirmed"), ct);
        return Ok(new { message = "تم قبول وتأكيد الموعد بنجاح", appt.BookingReference, appt.Status });
    }

    [HttpPost("appointments/{id:int}/reject")]
    public async Task<IActionResult> RejectAppointment(int id, [FromBody] RejectAppointmentRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.RejectedByClinic, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن رفض الموعد في حالته الحالية" });

        appt.ClinicDecisionNote = string.IsNullOrWhiteSpace(req.ReasonAr)
            ? "تم رفض الموعد من قبل العيادة"
            : req.ReasonAr.Trim();
        _lifecycle.RecordTransition(appt, AppointmentStatus.RejectedByClinic, StatusActorRole.ClinicAdmin, GetActingUserLabel(), "ClinicRejected", appt.ClinicDecisionNote);
        _notifications.QueueNotification(
            appt.PatientPhone, appt.Id, appt.BookingReference, "BookingRejected",
            "تم رفض طلب الموعد", "Booking Request Declined",
            $"تم رفض الموعد {appt.BookingReference}: {appt.ClinicDecisionNote}",
            $"Booking {appt.BookingReference} was declined.");
        await _db.SaveChangesAsync(ct);

        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.rejected"), ct);
        return Ok(new { message = "تم رفض الموعد", appt.BookingReference, appt.Status, appt.ClinicDecisionNote });
    }

    [HttpPost("appointments/{id:int}/propose-reschedule")]
    public async Task<IActionResult> ProposeReschedule(int id, [FromBody] ProposeRescheduleRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.RescheduleProposed, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن اقتراح موعد بديل لهذا الحجز" });

        appt.ProposedDate = req.ProposedDate;
        appt.ProposedStartTime = req.ProposedStartTime;
        appt.ClinicDecisionNote = req.NoteAr?.Trim() ?? "اقترحت العيادة موعداً بديلاً";
        _lifecycle.RecordTransition(appt, AppointmentStatus.RescheduleProposed, StatusActorRole.ClinicAdmin, GetActingUserLabel(), "ClinicProposedReschedule", appt.ClinicDecisionNote);
        _notifications.QueueNotification(
            appt.PatientPhone, appt.Id, appt.BookingReference, "AlternativeAppointment",
            "اقترحت العيادة موعداً بديلاً", "Alternative Slot Proposed",
            $"تقترح العيادة الموعد البديل {req.ProposedDate:yyyy-MM-dd} الساعة {req.ProposedStartTime:hh\\:mm} للحجز {appt.BookingReference}",
            $"Clinic proposed an alternative slot on {req.ProposedDate:yyyy-MM-dd} at {req.ProposedStartTime:hh\\:mm} for {appt.BookingReference}");
        await _db.SaveChangesAsync(ct);

        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.reschedule_proposed"), ct);
        return Ok(new
        {
            message = "تم إرسال اقتراح الموعد البديل",
            appt.BookingReference,
            appt.ProposedDate,
            proposedStartTime = req.ProposedStartTime.ToString(@"hh\:mm")
        });
    }

    [HttpPost("appointments/{id:int}/reschedule")]
    public async Task<IActionResult> RescheduleAppointment(int id, [FromBody] PortalRescheduleRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .Include(a => a.Doctor)
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.Confirmed, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن تعديل وقت هذا الموعد في حالته الحالية" });

        var duration = appt.EndTime - appt.StartTime;
        if (duration <= TimeSpan.Zero)
            duration = TimeSpan.FromMinutes(Math.Max(10, appt.Doctor?.SlotDurationMinutes ?? 30));
        var newEnd = req.NewStartTime + duration;

        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);
        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var available = await _slotEngine.IsSlotAvailableAsync(appt.DoctorId, req.NewDate, req.NewStartTime, newEnd, ct, appt.Id);
        if (!available)
        {
            await tx.RollbackAsync(ct);
            return Conflict(new { message = "الموعد الجديد غير متاح أو متعارض مع موعد آخر" });
        }

        if (await ExceedsHourlyCapacityAsync(clinic, clinicId.Value, req.NewDate, req.NewStartTime, appt.Id, ct))
        {
            await tx.RollbackAsync(ct);
            return Conflict(new { message = "تم بلوغ الحد الأقصى للحجوزات في هذه الساعة للعيادة" });
        }

        appt.AppointmentDate = req.NewDate;
        appt.StartTime = req.NewStartTime;
        appt.EndTime = newEnd;
        appt.ProposedDate = null;
        appt.ProposedStartTime = null;
        appt.ClinicDecisionNote = string.IsNullOrWhiteSpace(req.NoteAr)
            ? $"تم تعديل الموعد إلى {req.NewDate:yyyy-MM-dd} {req.NewStartTime:hh\\:mm}"
            : req.NoteAr.Trim();

        _lifecycle.RecordTransition(
            appt,
            AppointmentStatus.Confirmed,
            StatusActorRole.ClinicAdmin,
            GetActingUserLabel(),
            "ClinicReschedule",
            appt.ClinicDecisionNote);
        _notifications.QueueNotification(
            appt.PatientPhone, appt.Id, appt.BookingReference, "AppointmentRescheduled",
            "تم تعديل موعدك من العيادة", "Appointment Rescheduled by Clinic",
            $"تم تعديل موعد {appt.BookingReference} إلى {req.NewDate:yyyy-MM-dd} الساعة {req.NewStartTime:hh\\:mm}",
            $"Booking {appt.BookingReference} was rescheduled to {req.NewDate:yyyy-MM-dd} at {req.NewStartTime:hh\\:mm}");

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.rescheduled"), ct);
        return Ok(new { message = "تم تعديل موعد الحجز بنجاح", appt.BookingReference, appt.AppointmentDate });
    }

    [HttpPost("appointments/{id:int}/check-in")]
    public async Task<IActionResult> CheckInAppointment(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (appt.Status != AppointmentStatus.Confirmed && appt.Status != AppointmentStatus.SyncedWithClinic)
            return BadRequest(new { message = "يمكن تسجيل الوصول للمواعيد المؤكدة فقط" });

        _lifecycle.RecordTransition(
            appt,
            appt.Status,
            StatusActorRole.ClinicAdmin,
            GetActingUserLabel(),
            "PatientCheckedIn",
            "تم تسجيل وصول المريض في العيادة");

        await _db.SaveChangesAsync(ct);
        return Ok(new { message = "تم تسجيل وصول المريض بنجاح", appt.BookingReference });
    }

    [HttpPost("appointments/{id:int}/complete")]
    public async Task<IActionResult> CompleteAppointment(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.Completed, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن إكمال الموعد في حالته الحالية" });

        _lifecycle.RecordTransition(
            appt,
            AppointmentStatus.Completed,
            StatusActorRole.ClinicAdmin,
            GetActingUserLabel(),
            "ClinicCompleted",
            "تم إتمام الزيارة الطبية");

        await _db.SaveChangesAsync(ct);
        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.completed"), ct);
        return Ok(new { message = "تم تسجيل اكتمال الموعد بنجاح", appt.BookingReference, appt.Status });
    }

    [HttpPost("appointments/{id:int}/cancel")]
    public async Task<IActionResult> CancelAppointment(int id, [FromBody] CancelClinicAppointmentRequest? req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.CancelledByClinic, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن إلغاء الموعد في حالته الحالية" });

        appt.ClinicDecisionNote = string.IsNullOrWhiteSpace(req?.ReasonAr)
            ? "تم إلغاء الموعد من قبل العيادة"
            : req!.ReasonAr!.Trim();

        _lifecycle.RecordTransition(
            appt,
            AppointmentStatus.CancelledByClinic,
            StatusActorRole.ClinicAdmin,
            GetActingUserLabel(),
            "CancelledByClinic",
            appt.ClinicDecisionNote);
        _notifications.QueueNotification(
            appt.PatientPhone, appt.Id, appt.BookingReference, "BookingCancelled",
            "تم إلغاء الموعد من العيادة", "Appointment Cancelled by Clinic",
            $"تم إلغاء الحجز {appt.BookingReference}: {appt.ClinicDecisionNote}",
            $"Booking {appt.BookingReference} was cancelled by the clinic.");

        await _db.SaveChangesAsync(ct);
        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.cancelled"), ct);
        return Ok(new { message = "تم إلغاء الموعد من قبل العيادة", appt.BookingReference, appt.Status });
    }

    [HttpPost("appointments/{id:int}/no-show")]
    public async Task<IActionResult> MarkNoShowAppointment(int id, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var appt = await _db.Appointments
            .FirstOrDefaultAsync(a => a.Id == id && a.ClinicId == clinicId.Value, ct);
        if (appt == null) return NotFound(new { message = "الموعد غير موجود" });

        if (!_lifecycle.CanTransition(appt.Status, AppointmentStatus.NoShow, StatusActorRole.ClinicAdmin))
            return BadRequest(new { message = "لا يمكن تسجيل عدم الحضور لهذا الموعد في حالته الحالية" });

        _lifecycle.RecordTransition(
            appt,
            AppointmentStatus.NoShow,
            StatusActorRole.ClinicAdmin,
            GetActingUserLabel(),
            "PatientNoShow",
            "لم يحضر المريض في الموعد المحدد");

        await _db.SaveChangesAsync(ct);
        await _webhookQueue.EnqueueAsync(new WebhookJob(appt.Id, "appointment.no_show"), ct);
        return Ok(new { message = "تم تسجيل الموعد كـ لم يحضر", appt.BookingReference, appt.Status });
    }

    [HttpPost("appointments/manual")]
    public async Task<IActionResult> CreateManualAppointment([FromBody] ManualAppointmentRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var doctor = await _db.Doctors
            .FirstOrDefaultAsync(d => d.Id == req.DoctorId && d.ClinicId == clinicId.Value && d.IsActive, ct);
        if (doctor == null) return NotFound(new { message = "الطبيب غير تابع لهذه العيادة" });

        var normalizedPhone = req.PatientPhone.Trim();
        var isBlocked = await _db.BlockedPatients.AnyAsync(b => b.PatientPhone == normalizedPhone, ct);
        if (isBlocked)
            return BadRequest(new { message = "رقم الهاتف محظور من تسجيل حجوزات" });

        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);
        var duration = TimeSpan.FromMinutes(Math.Max(10, doctor.SlotDurationMinutes));
        var endTime = req.StartTime + duration;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var available = await _slotEngine.IsSlotAvailableAsync(doctor.Id, req.AppointmentDate, req.StartTime, endTime, ct);
        if (!available)
        {
            await tx.RollbackAsync(ct);
            return Conflict(new { message = "هذا الوقت غير متاح أو متعارض مع موعد آخر" });
        }

        if (await ExceedsHourlyCapacityAsync(clinic, clinicId.Value, req.AppointmentDate, req.StartTime, null, ct))
        {
            await tx.RollbackAsync(ct);
            return Conflict(new { message = "تم بلوغ الحد الأقصى للحجوزات في هذه الساعة للعيادة" });
        }

        var appt = new Appointment
        {
            BookingReference = $"MWD-{DateTime.UtcNow:yyMMdd}-{Random.Shared.Next(1000, 9999)}",
            ClinicId = clinicId.Value,
            DoctorId = doctor.Id,
            PatientName = req.PatientName.Trim(),
            PatientPhone = normalizedPhone,
            VisitType = req.VisitType == 0 ? VisitType.NewVisit : req.VisitType,
            PatientNotes = req.PatientNotes?.Trim(),
            AppointmentDate = req.AppointmentDate,
            StartTime = req.StartTime,
            EndTime = endTime,
            Status = AppointmentStatus.Confirmed
        };

        _db.Appointments.Add(appt);
        _lifecycle.RecordTransition(appt, AppointmentStatus.Confirmed, StatusActorRole.ClinicAdmin, GetActingUserLabel(), "ManualClinicBooking", req.PatientNotes);
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return CreatedAtAction(nameof(GetAppointments), new { date = appt.AppointmentDate }, new
        {
            message = "تم تسجيل الحجز اليدوي بنجاح",
            appt.Id,
            appt.BookingReference,
            appt.AppointmentDate,
            startTime = appt.StartTime.ToString(@"hh\:mm"),
            endTime = appt.EndTime.ToString(@"hh\:mm")
        });
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
    [HttpPut("settings")]
    public async Task<IActionResult> UpdateSettings([FromBody] UpdateClinicSettingsRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var clinic = await _db.Clinics.FirstOrDefaultAsync(c => c.Id == clinicId.Value, ct);
        if (clinic == null) return NotFound();

        clinic.AutoApproveBookings = req.AutoApproveBookings;
        clinic.GoogleMapsUrl = string.IsNullOrWhiteSpace(req.GoogleMapsUrl) ? null : req.GoogleMapsUrl.Trim();
        clinic.WebhookUrl = string.IsNullOrWhiteSpace(req.WebhookUrl) ? null : req.WebhookUrl.Trim();

        await _db.SaveChangesAsync(ct);
        return Ok(new
        {
            message = "تم تحديث إعدادات العيادة بنجاح",
            clinic.AutoApproveBookings,
            clinic.GoogleMapsUrl,
            clinic.WebhookUrl
        });
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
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
            .Select(t => new ClinicTreatmentDto(
                t.Id,
                t.ClinicId,
                t.NameAr,
                t.NameEn,
                t.CategoryAr,
                t.CategoryEn,
                t.DescriptionAr,
                t.DescriptionEn,
                t.PriceJod,
                t.DurationMinutes,
                t.IsAvailable))
            .ToListAsync(ct);

        return Ok(items);
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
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
            CreatedAt = DateTime.UtcNow
        };

        _db.ClinicTreatments.Add(entity);
        await _db.SaveChangesAsync(ct);

        var dto = new ClinicTreatmentDto(
            entity.Id,
            entity.ClinicId,
            entity.NameAr,
            entity.NameEn,
            entity.CategoryAr,
            entity.CategoryEn,
            entity.DescriptionAr,
            entity.DescriptionEn,
            entity.PriceJod,
            entity.DurationMinutes,
            entity.IsAvailable);

        return CreatedAtAction(nameof(GetPortalTreatments), new { id = entity.Id }, new
        {
            message = "تمت إضافة الخدمة العلاجية بنجاح",
            treatment = dto
        });
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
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
            treatment = new ClinicTreatmentDto(
                entity.Id,
                entity.ClinicId,
                entity.NameAr,
                entity.NameEn,
                entity.CategoryAr,
                entity.CategoryEn,
                entity.DescriptionAr,
                entity.DescriptionEn,
                entity.PriceJod,
                entity.DurationMinutes,
                entity.IsAvailable)
        });
    }

    [Authorize(Roles = "ClinicOwner,ClinicAdmin")]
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
}
