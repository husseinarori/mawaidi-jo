using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Controllers.Portal;

public class PortalStaffAndBlocksController : PortalControllerBase
{
    private readonly AppDbContext _db;
    private readonly IPasswordSecurityService _passwords;
    private readonly ITokenAndSessionService _tokens;
    private readonly IAuditLogService _audit;
    private readonly IJordanTimeProvider _timeProvider;

    public PortalStaffAndBlocksController(
        AppDbContext db,
        IPasswordSecurityService passwords,
        ITokenAndSessionService tokens,
        IAuditLogService audit,
        IJordanTimeProvider timeProvider)
    {
        _db = db;
        _passwords = passwords;
        _tokens = tokens;
        _audit = audit;
        _timeProvider = timeProvider;
    }

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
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

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpPost("staff")]
    public async Task<IActionResult> CreateStaff([FromBody] PortalCreateStaffRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var username = req.UsernameOrEmail.Trim();
        var lower = username.ToLowerInvariant();
        if (await _db.ClinicUsers.IgnoreQueryFilters().AnyAsync(u => u.UsernameOrEmail.ToLower() == lower, ct))
            return Conflict(new { message = "اسم المستخدم أو البريد مستخدم مسبقاً" });

        var requestedRole = (req.Role ?? "Receptionist").Trim();
        if (requestedRole is not ("Receptionist" or "ClinicOwner"))
        {
            await _audit.LogHttpActorAsync("PrivilegeEscalationBlocked", "ClinicUser", username, "Denied", clinicId, new { requestedRole }, ct);
            return BadRequest(new { message = "الدور الوظيفي غير مصرح به" });
        }

        var strength = _passwords.ValidatePasswordStrength(req.Password);
        if (!strength.IsValid)
            return BadRequest(new { message = strength.ErrorMessageAr });

        var staff = new ClinicUser
        {
            ClinicId = clinicId.Value,
            FullName = req.FullName.Trim(),
            UsernameOrEmail = username,
            PasswordHash = _passwords.HashPassword(req.Password),
            Role = requestedRole,
            IsActive = true,
            CreatedAt = _timeProvider.UtcNow
        };

        _db.ClinicUsers.Add(staff);
        await _db.SaveChangesAsync(ct);

        await _audit.LogHttpActorAsync("StaffCreated", "ClinicUser", staff.Id.ToString(), "Success", clinicId, new { staff.Role, staff.UsernameOrEmail }, ct);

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

    [Authorize(Policy = MawaidiPolicies.ClinicOwnerOnly)]
    [HttpPatch("staff/{userId:int}/status")]
    public async Task<IActionResult> ToggleStaffStatus(
        int userId,
        [FromBody] PortalStaffStatusRequest? req,
        CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var user = await _db.ClinicUsers.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null)
            return NotFound(new { message = "حساب الموظف غير موجود" });

        if (user.ClinicId != clinicId.Value)
        {
            await _audit.LogHttpActorAsync("CrossTenantIdorBlocked", "ClinicUser", userId.ToString(), "Denied", clinicId, ct: ct);
            return Forbid();
        }

        var currentUserId = GetClinicUserId();
        var nextState = req?.IsActive ?? !user.IsActive;
        if (currentUserId.HasValue && currentUserId.Value == user.Id && !nextState)
            return BadRequest(new { message = "لا يمكنك إيقاف حسابك الحالي أثناء تسجيل الدخول" });

        user.IsActive = nextState;
        await _db.SaveChangesAsync(ct);

        if (!user.IsActive)
            await _tokens.RevokeAllSessionsForActorAsync(SecurityActorTypes.ClinicUser, user.Id, "StaffDisabled", ct: ct);

        await _audit.LogHttpActorAsync("StaffStatusChanged", "ClinicUser", user.Id.ToString(), "Success", clinicId, new { user.IsActive }, ct);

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
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var list = await _db.BlockedPatients
            .AsNoTracking()
            .Where(b => b.ClinicId == clinicId.Value)
            .OrderByDescending(b => b.BlockedAtUtc)
            .Select(b => new { b.Id, b.ClinicId, b.PatientPhone, b.ReasonAr, b.BlockedAtUtc })
            .ToListAsync(ct);
        return Ok(list);
    }

    [HttpPost("blocked-patients")]
    public async Task<IActionResult> BlockPatient([FromBody] BlockPatientRequest req, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var phone = PhoneNormalizer.NormalizeJordanPhone(req.PatientPhone ?? "");
        if (!PhoneNormalizer.IsValidJordanPhone(phone))
            return BadRequest(new { message = "رقم الهاتف الأردني غير صالح" });

        var existing = await _db.BlockedPatients
            .FirstOrDefaultAsync(b => b.ClinicId == clinicId.Value && b.PatientPhone == phone, ct);
        if (existing == null)
        {
            _db.BlockedPatients.Add(new BlockedPatient
            {
                ClinicId = clinicId.Value,
                PatientPhone = phone,
                ReasonAr = string.IsNullOrWhiteSpace(req.ReasonAr) ? "حظر من بوابة العيادة" : req.ReasonAr.Trim(),
                BlockedAtUtc = _timeProvider.UtcNow
            });
            await _db.SaveChangesAsync(ct);
            await _audit.LogHttpActorAsync("ClinicBlockedPatient", "BlockedPatient", phone, "Success", clinicId, ct: ct);
        }

        return Ok(new { message = "تم حظر رقم الهاتف بنجاح", phone });
    }

    [HttpDelete("blocked-patients/{phone}")]
    public async Task<IActionResult> UnblockPatient(string phone, CancellationToken ct)
    {
        var clinicId = GetClinicId();
        if (clinicId == null) return Unauthorized();

        var decoded = PhoneNormalizer.NormalizeJordanPhone(Uri.UnescapeDataString(phone));
        var existing = await _db.BlockedPatients
            .FirstOrDefaultAsync(b => b.ClinicId == clinicId.Value && b.PatientPhone == decoded, ct);
        if (existing == null)
            return NotFound(new { message = "الرقم غير موجود في قائمة المحظورين لهذه العيادة" });

        _db.BlockedPatients.Remove(existing);
        await _db.SaveChangesAsync(ct);
        await _audit.LogHttpActorAsync("ClinicUnblockedPatient", "BlockedPatient", decoded, "Success", clinicId, ct: ct);

        return Ok(new { message = "تم فك الحظر عن رقم الهاتف", phone = decoded });
    }
}
