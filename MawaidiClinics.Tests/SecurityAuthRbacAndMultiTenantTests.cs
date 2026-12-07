using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace MawaidiClinics.Tests;

[Collection("SqlServerDatabase")]
public class SecurityAuthRbacAndMultiTenantTests
{
    private const string TestJwtKey = "Mawaidi_Phase3_Integration_Test_Signing_Key_2026_Secure!";

    private static string GetTestConnectionString()
        => Environment.GetEnvironmentVariable("MAWAIDI_TEST_SQLSERVER_CONNECTION")
           ?? "Server=.\\SQLEXPRESS;Database=MawaidiDB_Test;Trusted_Connection=True;MultipleActiveResultSets=True;TrustServerCertificate=True;";

    private static AppDbContext CreateSqlServerContext()
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(GetTestConnectionString(), sql =>
            {
                sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                sql.CommandTimeout(30);
            })
            .Options;
        return new AppDbContext(opts);
    }

    private sealed class MawaidiSecurityWebFactory : WebApplicationFactory<Program>
    {
        private readonly Dictionary<string, string?> _overrides;

        public MawaidiSecurityWebFactory(Dictionary<string, string?>? overrides = null)
        {
            _overrides = overrides ?? new Dictionary<string, string?>();
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Jwt:Key", TestJwtKey);
            builder.UseSetting("ConnectionStrings:DefaultConnection", GetTestConnectionString());
            builder.UseSetting("Database:AutoMigrateOnStartup", "false");
            builder.UseSetting("Database:SeedOnStartup", "false");

            foreach (var kv in _overrides)
            {
                if (kv.Value != null)
                    builder.UseSetting(kv.Key, kv.Value);
            }
        }
    }

    private sealed record SeededMultiTenantWorld(
        int ClinicAId,
        int ClinicBId,
        int ClinicAOwnerId,
        int ClinicAReceptionistId,
        int ClinicBOwnerId,
        int DoctorAId,
        int DoctorBId,
        int TreatmentBId,
        int AppointmentAId,
        int AppointmentBId,
        int SuperAdminId,
        int DisabledSuperAdminId,
        int PatientAId,
        int PatientBId,
        string PatientBRef,
        DateOnly FutureWorkingDate);

    private static async Task<SeededMultiTenantWorld> PrepareSecurityWorldAsync()
    {
        await using var db = CreateSqlServerContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();

        var pwdSvc = new PasswordSecurityService();
        var utcNow = DateTime.UtcNow;

        var area = new CityArea { GovernorateAr = "عمان", AreaAr = "عبدون" };
        var spec = new Specialty { NameAr = "طب عام", NameEn = "General Medicine", IconName = "medical_services" };
        db.CityAreas.Add(area);
        db.Specialties.Add(spec);
        await db.SaveChangesAsync();

        var clinicA = new Clinic
        {
            ClinicCode = "CLN-A",
            PasswordHash = pwdSvc.HashPassword("ClinicA@123"),
            NameAr = "عيادة ألف",
            NameEn = "Clinic A",
            BioAr = "A",
            CityAreaId = area.Id,
            AddressAr = "عمان A",
            Phone = "0791111111",
            IsActive = true,
            AutoApproveBookings = false,
            MaxPatientsPerHour = 10,
            ApiKey = "api_key_a_001",
            WebhookSecret = "whsec_a_001"
        };
        var clinicB = new Clinic
        {
            ClinicCode = "CLN-B",
            PasswordHash = pwdSvc.HashPassword("ClinicB@123"),
            NameAr = "عيادة باء",
            NameEn = "Clinic B",
            BioAr = "B",
            CityAreaId = area.Id,
            AddressAr = "عمان B",
            Phone = "0792222222",
            IsActive = true,
            AutoApproveBookings = true,
            MaxPatientsPerHour = 10,
            ApiKey = "api_key_b_002",
            WebhookSecret = "whsec_b_002"
        };
        db.Clinics.AddRange(clinicA, clinicB);
        await db.SaveChangesAsync();

        var ownerA = new ClinicUser
        {
            ClinicId = clinicA.Id,
            FullName = "مالك أ",
            UsernameOrEmail = "ownerA",
            PasswordHash = pwdSvc.HashPassword("OwnerA@123"),
            Role = "ClinicOwner",
            IsActive = true,
            CreatedAt = utcNow
        };
        var recepA = new ClinicUser
        {
            ClinicId = clinicA.Id,
            FullName = "سكرتير أ",
            UsernameOrEmail = "recepA",
            PasswordHash = pwdSvc.HashPassword("RecepA@123"),
            Role = "Receptionist",
            IsActive = true,
            CreatedAt = utcNow
        };
        var ownerB = new ClinicUser
        {
            ClinicId = clinicB.Id,
            FullName = "مالك ب",
            UsernameOrEmail = "ownerB",
            PasswordHash = pwdSvc.HashPassword("OwnerB@123"),
            Role = "ClinicOwner",
            IsActive = true,
            CreatedAt = utcNow
        };
        db.ClinicUsers.AddRange(ownerA, recepA, ownerB);

        var adminActive = new SuperAdminAccount
        {
            Username = "secadmin",
            FullName = "مدير الأمان",
            PasswordHash = pwdSvc.HashPassword("SuperAdmin@123"),
            IsActive = true,
            MustChangePassword = false,
            CreatedAt = utcNow
        };
        var adminDisabled = new SuperAdminAccount
        {
            Username = "disabledadmin",
            FullName = "مدير معطل",
            PasswordHash = pwdSvc.HashPassword("SuperAdmin@123"),
            IsActive = false,
            MustChangePassword = false,
            CreatedAt = utcNow
        };
        db.SuperAdminAccounts.AddRange(adminActive, adminDisabled);

        var patientA = new PatientAccount
        {
            FullName = "مريض أ",
            Phone = "0795550001",
            PasswordHash = pwdSvc.HashPassword("PatientA@123"),
            IsActive = true,
            CreatedAt = utcNow
        };
        var patientB = new PatientAccount
        {
            FullName = "مريض ب",
            Phone = "0795550002",
            PasswordHash = pwdSvc.HashPassword("PatientB@123"),
            IsActive = true,
            CreatedAt = utcNow
        };
        db.PatientAccounts.AddRange(patientA, patientB);
        await db.SaveChangesAsync();

        var docA = new Doctor
        {
            ClinicId = clinicA.Id,
            SpecialtyId = spec.Id,
            FullNameAr = "د. أحمد أ",
            TitleAr = "استشاري",
            ConsultationFeeJod = 20m,
            SlotDurationMinutes = 30,
            IsActive = true
        };
        var docB = new Doctor
        {
            ClinicId = clinicB.Id,
            SpecialtyId = spec.Id,
            FullNameAr = "د. بسمة ب",
            TitleAr = "استشارية",
            ConsultationFeeJod = 25m,
            SlotDurationMinutes = 30,
            IsActive = true
        };
        db.Doctors.AddRange(docA, docB);
        await db.SaveChangesAsync();

        var futureDate = new DateOnly(2026, 12, 20); // Sunday
        foreach (DayOfWeek dow in Enum.GetValues<DayOfWeek>())
        {
            db.DoctorSchedules.Add(new DoctorSchedule
            {
                DoctorId = docA.Id,
                DayOfWeek = dow,
                StartTime = new TimeSpan(9, 0, 0),
                EndTime = new TimeSpan(16, 0, 0),
                IsWorkingDay = dow != DayOfWeek.Friday
            });
            db.DoctorSchedules.Add(new DoctorSchedule
            {
                DoctorId = docB.Id,
                DayOfWeek = dow,
                StartTime = new TimeSpan(9, 0, 0),
                EndTime = new TimeSpan(16, 0, 0),
                IsWorkingDay = dow != DayOfWeek.Friday
            });
        }

        var treatmentB = new ClinicTreatment
        {
            ClinicId = clinicB.Id,
            NameAr = "خدمة ب",
            PriceJod = 30m,
            DurationMinutes = 30,
            IsAvailable = true
        };
        db.ClinicTreatments.Add(treatmentB);

        var apptA = new Appointment
        {
            BookingReference = "MWD-SECA-1001",
            ClinicId = clinicA.Id,
            DoctorId = docA.Id,
            PatientName = "مريض أ",
            PatientPhone = patientA.Phone,
            AppointmentDate = futureDate,
            StartTime = new TimeSpan(9, 0, 0),
            EndTime = new TimeSpan(9, 30, 0),
            Status = AppointmentStatus.Pending,
            CreatedAt = utcNow
        };
        var apptB = new Appointment
        {
            BookingReference = "MWD-SECB-2002",
            ClinicId = clinicB.Id,
            DoctorId = docB.Id,
            PatientName = "مريض ب",
            PatientPhone = patientB.Phone,
            AppointmentDate = futureDate,
            StartTime = new TimeSpan(9, 0, 0),
            EndTime = new TimeSpan(9, 30, 0),
            Status = AppointmentStatus.Pending,
            CreatedAt = utcNow
        };
        db.Appointments.AddRange(apptA, apptB);
        await db.SaveChangesAsync();

        return new SeededMultiTenantWorld(
            clinicA.Id, clinicB.Id, ownerA.Id, recepA.Id, ownerB.Id,
            docA.Id, docB.Id, treatmentB.Id, apptA.Id, apptB.Id,
            adminActive.Id, adminDisabled.Id, patientA.Id, patientB.Id, apptB.BookingReference, futureDate);
    }

    private static async Task<(string AccessToken, string RefreshToken, string SessionId)> LoginClinicAsync(
        HttpClient client, string username, string password)
    {
        var res = await client.PostAsJsonAsync("/api/v1/auth/clinic-login", new { usernameOrEmail = username, password });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        return (
            json.GetProperty("token").GetString()!,
            json.GetProperty("refreshToken").GetString()!,
            json.GetProperty("sessionId").GetString()!);
    }

    private static async Task<(string AccessToken, string RefreshToken, string SessionId)> LoginPatientAsync(
        HttpClient client, string phone, string password)
    {
        var res = await client.PostAsJsonAsync("/api/v1/patient/auth/login", new { phone, password });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        return (
            json.GetProperty("token").GetString()!,
            json.GetProperty("refreshToken").GetString()!,
            json.GetProperty("sessionId").GetString()!);
    }

    private static async Task<(string AccessToken, string RefreshToken, string SessionId)> LoginAdminAsync(
        HttpClient client, string username, string password)
    {
        var res = await client.PostAsJsonAsync("/api/v1/auth/admin-login", new { username, password });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        return (
            json.GetProperty("token").GetString()!,
            json.GetProperty("refreshToken").GetString()!,
            json.GetProperty("sessionId").GetString()!);
    }

    private static string ForgeExpiredJwt(string audience, Claim[] claims)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestJwtKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var past = DateTime.UtcNow.AddMinutes(-30);
        var token = new JwtSecurityToken(
            issuer: TokenAndSessionService.Issuer,
            audience: audience,
            claims: claims,
            notBefore: past.AddMinutes(-10),
            expires: past,
            signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    [Fact]
    [Trait("Category", "SecurityAuth")]
    public async Task Auth_PasswordLockout_JwtValidation_RefreshRotation_ReuseDetection_And_SessionRevocation_Work()
    {
        var world = await PrepareSecurityWorldAsync();
        await using var factory = new MawaidiSecurityWebFactory(new Dictionary<string, string?>
        {
            // Isolate lockout/rotation verification from the strict 8/min IP login throttle (verified in RateLimiting test)
            ["RateLimiting:LoginPermitLimit"] = "30"
        });
        using var client = factory.CreateClient();

        // 1. Verify DB stores hashed passwords only, never plaintext
        await using (var db = CreateSqlServerContext())
        {
            var adminRow = await db.SuperAdminAccounts.FirstAsync(a => a.Id == world.SuperAdminId);
            Assert.NotEqual("SuperAdmin@123", adminRow.PasswordHash);
            Assert.StartsWith("$2", adminRow.PasswordHash);
        }

        // 2. Wrong password 5 times -> triggers lockout (423 Locked) on PatientAccount
        for (var i = 0; i < 4; i++)
        {
            var failRes = await client.PostAsJsonAsync("/api/v1/patient/auth/login", new { phone = "0795550001", password = "WrongPass!1" });
            Assert.Equal(HttpStatusCode.Unauthorized, failRes.StatusCode);
        }
        var lockRes = await client.PostAsJsonAsync("/api/v1/patient/auth/login", new { phone = "0795550001", password = "WrongPass!1" });
        Assert.Equal((HttpStatusCode)423, lockRes.StatusCode);

        // Even correct password blocked while locked out
        var blockedCorrect = await client.PostAsJsonAsync("/api/v1/patient/auth/login", new { phone = "0795550001", password = "PatientA@123" });
        Assert.Equal((HttpStatusCode)423, blockedCorrect.StatusCode);

        // 3. Invalid & Expired JWT rejected with 401 Unauthorized
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not.a.valid.jwt");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/portal/dashboard")).StatusCode);

        var expiredJwt = ForgeExpiredJwt(TokenAndSessionService.ClinicPortalAudience,
        [
            new(ClaimTypes.NameIdentifier, world.ClinicAOwnerId.ToString()),
            new("clinicId", world.ClinicAId.ToString()),
            new("actorType", SecurityActorTypes.ClinicUser),
            new("sid", Guid.NewGuid().ToString()),
            new(ClaimTypes.Role, "ClinicOwner")
        ]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", expiredJwt);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/portal/dashboard")).StatusCode);

        // 4. Valid clinic login -> security headers check + short-lived JWT + Refresh Token
        client.DefaultRequestHeaders.Authorization = null;
        var (acc1, ref1, sid1) = await LoginClinicAsync(client, "recepA", "RecepA@123");

        // Verify Refresh Token in SQL Server is hashed (NOT plaintext)
        await using (var db = CreateSqlServerContext())
        {
            var sessionGuid = Guid.Parse(sid1);
            var stored = await db.AuthRefreshTokens.AsNoTracking().FirstAsync(t => t.SessionId == sessionGuid);
            Assert.NotEqual(ref1, stored.TokenHash);
            Assert.Equal(TokenAndSessionService.ComputeSha256Hex(ref1), stored.TokenHash);
        }

        // 5. Refresh Rotation: ref1 -> (acc2, ref2), ref1 marked UsedAtUtc
        var refreshRes = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = ref1 });
        Assert.Equal(HttpStatusCode.OK, refreshRes.StatusCode);
        Assert.Equal("nosniff", refreshRes.Headers.GetValues("X-Content-Type-Options").First());
        var refreshJson = await refreshRes.Content.ReadFromJsonAsync<JsonElement>();
        var acc2 = refreshJson.GetProperty("token").GetString()!;
        var ref2 = refreshJson.GetProperty("refreshToken").GetString()!;
        Assert.NotEqual(ref1, ref2);

        // 6. Reuse Detection: replaying old ref1 compromises session and revokes ref2 & acc2 immediately
        var reuseRes = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = ref1 });
        Assert.Equal(HttpStatusCode.Unauthorized, reuseRes.StatusCode);

        var ref2AfterReuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = ref2 });
        Assert.Equal(HttpStatusCode.Unauthorized, ref2AfterReuse.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", acc2);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/portal/dashboard")).StatusCode);

        // 7. Logout & Logout-All + Disabled User Immediate Revocation
        client.DefaultRequestHeaders.Authorization = null;
        var (sessATok, _, _) = await LoginClinicAsync(client, "recepA", "RecepA@123");
        var (sessBTok, sessBRef, _) = await LoginClinicAsync(client, "recepA", "RecepA@123");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessATok);
        var sessionsListRes = await client.GetAsync("/api/v1/auth/sessions");
        Assert.Equal(HttpStatusCode.OK, sessionsListRes.StatusCode);
        var sessionsArr = await sessionsListRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(sessionsArr.GetArrayLength() >= 2);

        // Single Logout revokes only sessA
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/logout", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/portal/dashboard")).StatusCode);

        // sessB still works until Logout-All
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessBTok);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/portal/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/v1/auth/logout-all", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/portal/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = sessBRef })).StatusCode);

        // 8. Owner disables Receptionist -> active session dies immediately!
        var (rTok, rRef, _) = await LoginClinicAsync(client, "recepA", "RecepA@123");
        var (oTok, _, _) = await LoginClinicAsync(client, "ownerA", "OwnerA@123");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", oTok);
        var disableRes = await client.PatchAsJsonAsync($"/api/v1/portal/staff/{world.ClinicAReceptionistId}/status", new { isActive = false });
        Assert.Equal(HttpStatusCode.OK, disableRes.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rTok);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/portal/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = rRef })).StatusCode);

        // 9. Expired refresh token fails
        await using (var db = CreateSqlServerContext())
        {
            var expiredRaw = "expired_raw_refresh_token_sample";
            var sess = new AuthSession
            {
                Id = Guid.NewGuid(),
                ActorType = SecurityActorTypes.Patient,
                ActorId = world.PatientBId,
                Role = "Patient",
                TokenFamilyId = Guid.NewGuid(),
                CurrentTokenHash = TokenAndSessionService.ComputeSha256Hex(expiredRaw),
                Status = SessionStatus.Active,
                CreatedAtUtc = DateTime.UtcNow.AddDays(-40),
                ExpiresAtUtc = DateTime.UtcNow.AddDays(-1)
            };
            db.AuthSessions.Add(sess);
            db.AuthRefreshTokens.Add(new AuthRefreshToken
            {
                Id = Guid.NewGuid(),
                SessionId = sess.Id,
                TokenHash = TokenAndSessionService.ComputeSha256Hex(expiredRaw),
                CreatedAtUtc = DateTime.UtcNow.AddDays(-40),
                ExpiresAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            await db.SaveChangesAsync();

            var expRefRes = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = expiredRaw });
            Assert.Equal(HttpStatusCode.Unauthorized, expRefRes.StatusCode);
        }
    }

    [Fact]
    [Trait("Category", "SecurityRBAC")]
    public async Task Rbac_EnforcesPolicies_PreventsPrivilegeEscalation_And_MultiTenantIsolation_BlocksAllIdors()
    {
        var world = await PrepareSecurityWorldAsync();
        await using var factory = new MawaidiSecurityWebFactory();
        using var client = factory.CreateClient();

        var (ownerATok, _, _) = await LoginClinicAsync(client, "ownerA", "OwnerA@123");
        var (recepATok, _, _) = await LoginClinicAsync(client, "recepA", "RecepA@123");
        var (ownerBTok, _, _) = await LoginClinicAsync(client, "ownerB", "OwnerB@123");
        var (patATok, _, _) = await LoginPatientAsync(client, "0795550001", "PatientA@123");

        // --- A. RBAC: Receptionist restricted vs allowed ---
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", recepATok);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/portal/appointments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/portal/staff")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/portal/staff", new
        {
            fullName = "Escalated", usernameOrEmail = "esc1", password = "Password123", role = "ClinicOwner"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/v1/portal/settings", new { autoApproveBookings = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/portal/doctors", new
        {
            specialtyId = 1, fullNameAr = "د. غير مصرح", consultationFeeJod = 10, slotDurationMinutes = 20
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/overview")).StatusCode);

        // --- B. Privilege escalation blocked even for ClinicOwner ---
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerATok);
        var escRoleRes = await client.PostAsJsonAsync("/api/v1/portal/staff", new
        {
            fullName = "Fake Admin", usernameOrEmail = "fakeadmin1", password = "Password123", role = "SuperAdmin"
        });
        Assert.Equal(HttpStatusCode.BadRequest, escRoleRes.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/clinics")).StatusCode);

        // --- C. Multi-Tenant Isolation: Clinic A cannot read or mutate Clinic B ---
        var apptsARes = await client.GetAsync("/api/v1/portal/appointments");
        Assert.Equal(HttpStatusCode.OK, apptsARes.StatusCode);
        var apptsAJson = await apptsARes.Content.ReadAsStringAsync();
        Assert.Contains("MWD-SECA-1001", apptsAJson);
        Assert.DoesNotContain("MWD-SECB-2002", apptsAJson);

        // IDOR attempts on AppointmentB, DoctorB, OwnerB, TreatmentB -> all must be denied (404 or 403)
        var crossApptGet = await client.GetAsync($"/api/v1/portal/appointments/{world.AppointmentBId}");
        Assert.True(crossApptGet.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden);

        var crossApptApprove = await client.PostAsync($"/api/v1/portal/appointments/{world.AppointmentBId}/approve", null);
        Assert.True(crossApptApprove.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden);

        var crossManualDoc = await client.PostAsJsonAsync("/api/v1/portal/appointments/manual", new
        {
            doctorId = world.DoctorBId,
            patientName = "تجاوز",
            patientPhone = "0799998888",
            visitType = 1,
            appointmentDate = world.FutureWorkingDate.ToString("yyyy-MM-dd"),
            startTime = "10:00:00"
        });
        Assert.Equal(HttpStatusCode.NotFound, crossManualDoc.StatusCode);

        var crossDocStatus = await client.PatchAsJsonAsync($"/api/v1/portal/doctors/{world.DoctorBId}/status", new { isActive = false });
        Assert.True(crossDocStatus.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden);

        var crossStaffStatus = await client.PatchAsJsonAsync($"/api/v1/portal/staff/{world.ClinicBOwnerId}/status", new { isActive = false });
        Assert.True(crossStaffStatus.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden);

        var crossTreatmentDel = await client.DeleteAsync($"/api/v1/portal/treatments/{world.TreatmentBId}");
        Assert.True(crossTreatmentDel.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden);

        // BlockedPatients tenant isolation: Clinic A blocks 0798881234 -> Clinic B cannot see/delete it and patient can book Clinic B
        var blockByA = await client.PostAsJsonAsync("/api/v1/portal/blocked-patients", new { patientPhone = "0798881234", reasonAr = "تجربة أ" });
        Assert.Equal(HttpStatusCode.OK, blockByA.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerBTok);
        var blockedBList = await (await client.GetAsync("/api/v1/portal/blocked-patients")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("0798881234", blockedBList);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/api/v1/portal/blocked-patients/0798881234")).StatusCode);

        // Booking at Clinic A is blocked, while booking at Clinic B succeeds!
        client.DefaultRequestHeaders.Authorization = null;
        var bookAtA = await client.PostAsJsonAsync("/api/v1/appointments", new
        {
            clinicId = world.ClinicAId,
            doctorId = world.DoctorAId,
            patientName = "محظور أ",
            patientPhone = "0798881234",
            visitType = 1,
            appointmentDate = world.FutureWorkingDate.ToString("yyyy-MM-dd"),
            startTime = "11:00:00"
        });
        Assert.Equal(HttpStatusCode.BadRequest, bookAtA.StatusCode);

        var bookAtB = await client.PostAsJsonAsync("/api/v1/appointments", new
        {
            clinicId = world.ClinicBId,
            doctorId = world.DoctorBId,
            patientName = "مسموح ب",
            patientPhone = "0798881234",
            visitType = 1,
            appointmentDate = world.FutureWorkingDate.ToString("yyyy-MM-dd"),
            startTime = "11:00:00"
        });
        Assert.Equal(HttpStatusCode.Created, bookAtB.StatusCode);

        // --- D. Patient-to-Patient IDOR protection ---
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/appointments/by-phone?phone=0795550002")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", patATok);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/appointments/by-phone?phone=0795550001")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/appointments/by-phone?phone=0795550002")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/appointments/{world.PatientBRef}/details")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsync($"/api/v1/appointments/{world.PatientBRef}/cancel", null)).StatusCode);
    }

    [Fact]
    [Trait("Category", "SecuritySuperAdminAndAudit")]
    public async Task SuperAdmin_LegacyXAdminKeyRejected_DisabledAdminDenied_And_AuditLogsRecordedWithoutSecrets()
    {
        var world = await PrepareSecurityWorldAsync();
        await using var factory = new MawaidiSecurityWebFactory();
        using var client = factory.CreateClient();

        // 1. Legacy X-Admin-Key header no longer grants access
        using var legacyReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/admin/doctors/{world.DoctorAId}/schedule");
        legacyReq.Headers.Add("X-Admin-Key", "mawaidi_admin_secret_2026");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(legacyReq)).StatusCode);

        // 2. Disabled SuperAdmin denied login (403 Forbidden)
        var disabledRes = await client.PostAsJsonAsync("/api/v1/auth/admin-login", new { username = "disabledadmin", password = "SuperAdmin@123" });
        Assert.Equal(HttpStatusCode.Forbidden, disabledRes.StatusCode);

        // 3. Valid SuperAdmin login works + can create/disable second admin & query immutable audit logs
        var (adminTok, _, _) = await LoginAdminAsync(client, "secadmin", "SuperAdmin@123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminTok);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/admin/doctors/{world.DoctorAId}/schedule")).StatusCode);

        var createAdmin2 = await client.PostAsJsonAsync("/api/v1/admin/admins", new
        {
            username = "secadmin2",
            fullName = "مدير ثاني",
            email = "sec2@mawaidi.jo",
            password = "StrongAdmin@2026"
        });
        Assert.Equal(HttpStatusCode.OK, createAdmin2.StatusCode);

        // Expired SuperAdmin token rejected
        var expAdminTok = ForgeExpiredJwt(TokenAndSessionService.ClinicPortalAudience,
        [
            new(ClaimTypes.NameIdentifier, world.SuperAdminId.ToString()),
            new("actorType", SecurityActorTypes.SuperAdmin),
            new("sid", Guid.NewGuid().ToString()),
            new(ClaimTypes.Role, "SuperAdmin")
        ]);
        using var expMsg = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/overview");
        expMsg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", expAdminTok);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(expMsg)).StatusCode);

        // Audit logs contain recorded security actions without plaintext secrets
        var auditRes = await client.GetAsync("/api/v1/admin/audit-logs?page=1&pageSize=20");
        Assert.Equal(HttpStatusCode.OK, auditRes.StatusCode);
        var auditJson = await auditRes.Content.ReadAsStringAsync();
        Assert.Contains("SuperAdminLoginSuccess", auditJson);
        Assert.DoesNotContain("StrongAdmin@2026", auditJson);
        Assert.DoesNotContain("SuperAdmin@123", auditJson);
    }

    [Fact]
    [Trait("Category", "SecurityRateLimiting")]
    public async Task RateLimiting_EnforcesThresholds_OnLogin_Refresh_And_Booking()
    {
        var world = await PrepareSecurityWorldAsync();
        await using var factory = new MawaidiSecurityWebFactory(new Dictionary<string, string?>
        {
            ["RateLimiting:LoginPermitLimit"] = "3",
            ["RateLimiting:RefreshPermitLimit"] = "3",
            ["RateLimiting:BookingPermitLimit"] = "3"
        });
        using var client = factory.CreateClient();

        // 1. Login rate limit (3 allowed, 4th -> 429 TooManyRequests)
        for (var i = 0; i < 3; i++)
        {
            var r = await client.PostAsJsonAsync("/api/v1/auth/clinic-login", new { usernameOrEmail = "ownerA", password = "WrongPassword1" });
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }
        var login429 = await client.PostAsJsonAsync("/api/v1/auth/clinic-login", new { usernameOrEmail = "ownerA", password = "WrongPassword1" });
        Assert.Equal(HttpStatusCode.TooManyRequests, login429.StatusCode);

        // 2. Refresh rate limit (3 allowed, 4th -> 429)
        for (var i = 0; i < 3; i++)
        {
            var r = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = "invalid_ref_tok" });
            Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        }
        var refresh429 = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = "invalid_ref_tok" });
        Assert.Equal(HttpStatusCode.TooManyRequests, refresh429.StatusCode);

        // 3. Booking rate limit (3 allowed, 4th -> 429)
        for (var i = 0; i < 3; i++)
        {
            var r = await client.PostAsJsonAsync("/api/v1/appointments", new
            {
                clinicId = world.ClinicBId,
                doctorId = world.DoctorBId,
                patientName = $"مريض {i}",
                patientPhone = $"079777000{i}",
                visitType = 1,
                appointmentDate = world.FutureWorkingDate.ToString("yyyy-MM-dd"),
                startTime = $"{10 + i}:00:00"
            });
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        }
        var booking429 = await client.PostAsJsonAsync("/api/v1/appointments", new
        {
            clinicId = world.ClinicBId,
            doctorId = world.DoctorBId,
            patientName = "مريض 4",
            patientPhone = "0797770009",
            visitType = 1,
            appointmentDate = world.FutureWorkingDate.ToString("yyyy-MM-dd"),
            startTime = "14:00:00"
        });
        Assert.Equal(HttpStatusCode.TooManyRequests, booking429.StatusCode);
    }
}
