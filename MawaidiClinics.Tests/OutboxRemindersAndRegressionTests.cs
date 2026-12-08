using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace MawaidiClinics.Tests;

[Collection("SqlServerDatabase")]
public class OutboxRemindersAndRegressionTests
{
    private const string TestJwtKey = "Mawaidi_Phase4_Outbox_Test_Signing_Key_2026_Secure!";

    private static string GetTestConnectionString()
        => Environment.GetEnvironmentVariable("MAWAIDI_TEST_SQLSERVER_CONNECTION")
           ?? "Server=.\\SQLEXPRESS;Database=MawaidiDB_Test;Trusted_Connection=True;MultipleActiveResultSets=True;TrustServerCertificate=True;";

    private static AppDbContext CreateSqlServerContext(bool withRetryStrategy = true)
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(GetTestConnectionString(), sql =>
            {
                sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                if (withRetryStrategy)
                {
                    sql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(5), null);
                }
                sql.CommandTimeout(30);
            })
            .Options;
        return new AppDbContext(opts);
    }

    private sealed class MutableJordanClock : IJordanTimeProvider
    {
        public DateTime UtcNow { get; set; } = new(2026, 12, 20, 6, 0, 0, DateTimeKind.Utc);
        private JordanTimeService Inner => new(() => UtcNow);
        public TimeZoneInfo JordanTimeZone => Inner.JordanTimeZone;
        public DateTime JordanNow => Inner.JordanNow;
        public DateOnly JordanToday => Inner.JordanToday;
        public TimeSpan JordanTimeOfDay => Inner.JordanTimeOfDay;
        public DateTime ToJordanLocal(DateTime utcDateTime) => Inner.ToJordanLocal(utcDateTime);
        public DateTime ToUtcFromJordan(DateOnly date, TimeSpan time) => Inner.ToUtcFromJordan(date, time);
        public bool IsPastSlot(DateOnly date, TimeSpan slotStartTime, TimeSpan? slotEndTime = null, bool allowInProgress = false)
            => Inner.IsPastSlot(date, slotStartTime, slotEndTime, allowInProgress);
    }

    private sealed class StubWebhookDispatcher : IWebhookDispatcherService
    {
        public bool ShouldSucceed { get; set; } = true;
        public int Calls { get; private set; }

        public Task DispatchAppointmentEventAsync(int appointmentId, string eventType, CancellationToken ct = default)
            => DispatchAppointmentEventWithResultAsync(appointmentId, eventType, null, ct);

        public Task<bool> DispatchAppointmentEventWithResultAsync(int appointmentId, string eventType, string? idempotencyKey = null, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(ShouldSucceed);
        }
    }

    private sealed class FailingChannelRouter : INotificationChannelRouter
    {
        public bool ThrowOnDispatch { get; set; } = true;
        public List<NotificationChannelMessage> DeliveredMessages { get; } = new();

        public Task<IReadOnlyList<NotificationDispatchResult>> DispatchAsync(NotificationChannelMessage message, CancellationToken ct = default)
        {
            if (ThrowOnDispatch)
                throw new HttpRequestException("Simulated external SMS/FCM provider outage");

            DeliveredMessages.Add(message);
            IReadOnlyList<NotificationDispatchResult> ok = new[]
            {
                new NotificationDispatchResult("SMS", "TestGateway", true, false, "Delivered")
            };
            return Task.FromResult(ok);
        }

        public IReadOnlyList<NotificationProviderStatusDto> GetProvidersStatus() => Array.Empty<NotificationProviderStatusDto>();
    }

    private sealed class NullWebhookQueue : IWebhookQueue
    {
        public ValueTask EnqueueAsync(WebhookJob job, CancellationToken ct = default) => ValueTask.CompletedTask;
        public async IAsyncEnumerable<WebhookJob> ReadAllAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    private sealed class MawaidiPhase4Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Jwt:Key", TestJwtKey);
            builder.UseSetting("ConnectionStrings:DefaultConnection", GetTestConnectionString());
            builder.UseSetting("Database:AutoMigrateOnStartup", "false");
            builder.UseSetting("Database:SeedOnStartup", "false");
            builder.UseSetting("Outbox:Enabled", "false");
            builder.UseSetting("Reminders:Enabled", "false");
            builder.UseSetting("RateLimiting:LoginPermitLimit", "100");
            builder.UseSetting("RateLimiting:BookingPermitLimit", "100");
            builder.UseSetting("RateLimiting:AdminPermitLimit", "200");
        }
    }

    private sealed class StaticOptionsMonitor<T> : IOptionsMonitor<T> where T : class, new()
    {
        public StaticOptionsMonitor(T value) => CurrentValue = value;
        public T CurrentValue { get; }
        public T Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }

    private sealed record WorldSeed(
        int ClinicId,
        int DoctorId,
        int SpecialtyId,
        int OwnerUserId,
        int ReceptionistUserId,
        int SuperAdminId,
        DateOnly WorkingDate);

    private static async Task<WorldSeed> ResetAndSeedAsync(
        IJordanTimeProvider clock,
        bool autoApprove = false,
        string? webhookUrl = null)
    {
        await using var db = CreateSqlServerContext(withRetryStrategy: false);
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();

        var pwd = new PasswordSecurityService();
        var utcNow = clock.UtcNow;

        var area = new CityArea { GovernorateAr = "عمان", AreaAr = "عبدون" };
        var spec = new Specialty { NameAr = "طب الأسنان", NameEn = "Dentistry", IconName = "medical_services" };
        db.CityAreas.Add(area);
        db.Specialties.Add(spec);
        await db.SaveChangesAsync();

        var clinic = new Clinic
        {
            ClinicCode = "CLN-P4",
            PasswordHash = pwd.HashPassword("Clinic@12345"),
            NameAr = "عيادة المرحلة الرابعة",
            NameEn = "Phase 4 Clinic",
            BioAr = "عيادة اختبارية",
            CityAreaId = area.Id,
            AddressAr = "عمان - عبدون",
            Phone = "0790004000",
            IsActive = true,
            AutoApproveBookings = autoApprove,
            MaxPatientsPerHour = 6,
            ApiKey = "key_p4_test",
            WebhookUrl = webhookUrl,
            WebhookSecret = "whsec_p4_test",
            CreatedAt = utcNow
        };
        db.Clinics.Add(clinic);
        await db.SaveChangesAsync();

        var workingDate = DateOnly.FromDateTime(clock.JordanNow.AddDays(1));
        var doctor = new Doctor
        {
            ClinicId = clinic.Id,
            SpecialtyId = spec.Id,
            FullNameAr = "د. طارق الاختباري",
            TitleAr = "استشاري",
            ConsultationFeeJod = 25m,
            SlotDurationMinutes = 30,
            IsActive = true
        };
        db.Doctors.Add(doctor);
        await db.SaveChangesAsync();

        db.DoctorSchedules.Add(new DoctorSchedule
        {
            DoctorId = doctor.Id,
            DayOfWeek = workingDate.DayOfWeek,
            StartTime = new TimeSpan(9, 0, 0),
            EndTime = new TimeSpan(14, 0, 0),
            IsWorkingDay = true
        });

        var owner = new ClinicUser
        {
            ClinicId = clinic.Id,
            FullName = "مالك العيادة",
            UsernameOrEmail = "owner_p4",
            PasswordHash = pwd.HashPassword("Clinic@12345"),
            Role = "ClinicOwner",
            IsActive = true,
            CreatedAt = utcNow
        };
        var rec = new ClinicUser
        {
            ClinicId = clinic.Id,
            FullName = "موظفة الاستقبال",
            UsernameOrEmail = "rec_p4",
            PasswordHash = pwd.HashPassword("Rec@12345"),
            Role = "Receptionist",
            IsActive = true,
            CreatedAt = utcNow
        };
        var admin = new SuperAdminAccount
        {
            Username = "superadmin_p4",
            FullName = "مدير النظام",
            Email = "admin@mawaidi.local",
            PasswordHash = pwd.HashPassword("Super@12345"),
            IsActive = true,
            CreatedAt = utcNow
        };
        var patient = new PatientAccount
        {
            FullName = "مريض اختبار",
            Phone = "0791234567",
            Email = "patient@mawaidi.local",
            PasswordHash = pwd.HashPassword("Patient@12345"),
            PreferredLanguage = "ar",
            NotificationsEnabled = true,
            IsActive = true,
            CreatedAt = utcNow
        };
        db.ClinicUsers.AddRange(owner, rec);
        db.SuperAdminAccounts.Add(admin);
        db.PatientAccounts.Add(patient);
        await db.SaveChangesAsync();

        return new WorldSeed(clinic.Id, doctor.Id, spec.Id, owner.Id, rec.Id, admin.Id, workingDate);
    }

    private static OutboxService CreateOutboxService(
        AppDbContext db,
        IJordanTimeProvider clock,
        IWebhookDispatcherService? webhooks = null,
        INotificationChannelRouter? channels = null)
        => new(
            db,
            webhooks ?? new StubWebhookDispatcher(),
            channels ?? new FailingChannelRouter { ThrowOnDispatch = false },
            clock,
            NullLogger<OutboxService>.Instance);

    private static BookingTransactionService CreateBookingTx(
        AppDbContext db,
        IJordanTimeProvider clock,
        IOutboxService outbox)
        => new(
            db,
            new SlotEngineService(db, clock),
            new BookingLifecycleService(db, clock),
            new PatientNotificationService(db),
            new NullWebhookQueue(),
            clock,
            null,
            outbox);

    [Fact]
    public async Task Outbox_SavedAtomicallyWithBooking_AndRolledBackOnConflict()
    {
        var clock = new MutableJordanClock();
        var seed = await ResetAndSeedAsync(clock, autoApprove: true);

        await using var db = CreateSqlServerContext();
        var outbox = CreateOutboxService(db, clock);
        var txSvc = CreateBookingTx(db, clock, outbox);

        // 1) Successful booking -> Appointment + OutboxMessage saved atomically
        var okRes = await txSvc.CreatePatientBookingAsync(new CreateAppointmentRequest(
            ClinicId: seed.ClinicId,
            DoctorId: seed.DoctorId,
            PatientName: "مريض أول",
            PatientPhone: "0791110001",
            VisitType: VisitType.NewVisit,
            PatientNotes: null,
            AppointmentDate: seed.WorkingDate,
            StartTime: new TimeSpan(9, 0, 0)), idempotencyKey: "idem-atomic-1");

        Assert.True(okRes.Success);
        Assert.Equal(1, await db.Appointments.CountAsync());
        var firstOutbox = await db.OutboxMessages.SingleAsync();
        Assert.Equal(OutboxEventTypes.AppointmentCreated, firstOutbox.EventType);
        Assert.Equal(OutboxStatus.Pending, firstOutbox.Status);
        Assert.DoesNotContain("PatientPhone", firstOutbox.Payload); // Minimal non-sensitive payload

        // 2) Conflicting booking on exact same slot -> transaction rolls back completely, NO stray OutboxMessage!
        var conflictRes = await txSvc.CreatePatientBookingAsync(new CreateAppointmentRequest(
            ClinicId: seed.ClinicId,
            DoctorId: seed.DoctorId,
            PatientName: "مريض ثاني",
            PatientPhone: "0791110002",
            VisitType: VisitType.NewVisit,
            PatientNotes: null,
            AppointmentDate: seed.WorkingDate,
            StartTime: new TimeSpan(9, 0, 0)));

        Assert.False(conflictRes.Success);
        Assert.Equal(409, conflictRes.HttpStatusCode);
        Assert.Equal(1, await db.Appointments.CountAsync());
        Assert.Equal(1, await db.OutboxMessages.CountAsync());
    }

    [Fact]
    public async Task BookingSucceedsEvenWhenNotificationProviderFails_AndOutboxRetriesWithBackoffUntilFailed()
    {
        var clock = new MutableJordanClock();
        var seed = await ResetAndSeedAsync(clock, autoApprove: true);

        await using var db = CreateSqlServerContext();
        var failingRouter = new FailingChannelRouter { ThrowOnDispatch = true };
        var outbox = CreateOutboxService(db, clock, channels: failingRouter);
        var txSvc = CreateBookingTx(db, clock, outbox);

        // Booking MUST succeed even when external notification provider is down
        var booked = await txSvc.CreatePatientBookingAsync(new CreateAppointmentRequest(
            ClinicId: seed.ClinicId,
            DoctorId: seed.DoctorId,
            PatientName: "مريض صامد",
            PatientPhone: "0791234567",
            VisitType: VisitType.NewVisit,
            PatientNotes: null,
            AppointmentDate: seed.WorkingDate,
            StartTime: new TimeSpan(10, 0, 0)));

        Assert.True(booked.Success);
        var msg = await db.OutboxMessages.SingleAsync();

        // Attempt 1 -> RetryCount = 1, Pending, NextRetryAt = UtcNow + 30s (baseDelay)
        await outbox.ProcessClaimedMessageAsync(msg.Id, maxRetries: 3, baseDelaySeconds: 30, maxDelaySeconds: 1800);
        await db.Entry(msg).ReloadAsync();
        Assert.Equal(OutboxStatus.Pending, msg.Status);
        Assert.Equal(1, msg.RetryCount);
        Assert.Equal(clock.UtcNow.AddSeconds(30), msg.NextRetryAt);
        Assert.Contains("outage", msg.LastError);

        // Advance past exponential backoff: Attempt 2 -> 60s
        clock.UtcNow = clock.UtcNow.AddSeconds(35);
        await outbox.ProcessClaimedMessageAsync(msg.Id, maxRetries: 3, baseDelaySeconds: 30, maxDelaySeconds: 1800);
        await db.Entry(msg).ReloadAsync();
        Assert.Equal(OutboxStatus.Pending, msg.Status);
        Assert.Equal(2, msg.RetryCount);
        Assert.Equal(clock.UtcNow.AddSeconds(60), msg.NextRetryAt);

        // Attempt 3 -> Permanent Failed after maxRetries=3
        clock.UtcNow = clock.UtcNow.AddSeconds(65);
        await outbox.ProcessClaimedMessageAsync(msg.Id, maxRetries: 3, baseDelaySeconds: 30, maxDelaySeconds: 1800);
        await db.Entry(msg).ReloadAsync();
        Assert.Equal(OutboxStatus.Failed, msg.Status);
        Assert.Equal(3, msg.RetryCount);

        // Provider recovers + Admin clicks Retry -> Processed!
        failingRouter.ThrowOnDispatch = false;
        Assert.True(await outbox.RetryMessageAsync(msg.Id));
        await outbox.ProcessClaimedMessageAsync(msg.Id, maxRetries: 3, baseDelaySeconds: 30, maxDelaySeconds: 1800);
        await db.Entry(msg).ReloadAsync();
        Assert.Equal(OutboxStatus.Processed, msg.Status);
        Assert.NotNull(msg.ProcessedAt);
        Assert.Single(failingRouter.DeliveredMessages);
    }

    [Fact]
    public async Task Outbox_RecoversStaleProcessing_AndPreventsConcurrentDualClaim()
    {
        var clock = new MutableJordanClock();
        var seed = await ResetAndSeedAsync(clock, autoApprove: true);

        await using var setupDb = CreateSqlServerContext();
        var setupOutbox = CreateOutboxService(setupDb, clock);
        var txSvc = CreateBookingTx(setupDb, clock, setupOutbox);

        // Create 4 distinct appointments -> 4 OutboxMessages
        for (int i = 0; i < 4; i++)
        {
            var r = await txSvc.CreatePatientBookingAsync(new CreateAppointmentRequest(
                ClinicId: seed.ClinicId,
                DoctorId: seed.DoctorId,
                PatientName: $"مريض {i}",
                PatientPhone: $"079333000{i}",
                VisitType: VisitType.NewVisit,
                PatientNotes: null,
                AppointmentDate: seed.WorkingDate,
                StartTime: new TimeSpan(9, 0, 0).Add(TimeSpan.FromMinutes(i * 30))));
            Assert.True(r.Success);
        }

        // Simulate stale crashed worker holding message #1 with expired lease (NextRetryAt < UtcNow)
        var firstMsg = await setupDb.OutboxMessages.OrderBy(m => m.Id).FirstAsync();
        firstMsg.Status = OutboxStatus.Processing;
        firstMsg.NextRetryAt = clock.UtcNow.AddMinutes(-5);
        await setupDb.SaveChangesAsync();

        var recovered = await setupOutbox.RecoverStaleProcessingAsync(clock.UtcNow);
        Assert.Equal(1, recovered);

        // Concurrently invoke 2 workers claiming batchSize=2 each using sp_getapplock + READPAST
        var claimedIds = new ConcurrentBag<long>();
        await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var wDb = CreateSqlServerContext();
            var wOutbox = CreateOutboxService(wDb, clock);
            var batch = await wOutbox.ClaimPendingBatchAsync(2, clock.UtcNow, TimeSpan.FromSeconds(60));
            foreach (var item in batch)
                claimedIds.Add(item.Id);
        }));

        // Exactly all 4 distinct IDs claimed, ZERO overlap!
        Assert.Equal(4, claimedIds.Count);
        Assert.Equal(4, claimedIds.Distinct().Count());
    }

    [Fact]
    public async Task ReminderWorker_EnqueuesOnceInJordanTime_SkipsCancelledAndRescheduled()
    {
        var clock = new MutableJordanClock
        {
            // Jordan time = 2026-12-20 08:05 (UtcNow = 05:05 since Jordan = UTC+3)
            UtcNow = new DateTime(2026, 12, 20, 5, 5, 0, DateTimeKind.Utc)
        };
        var seed = await ResetAndSeedAsync(clock, autoApprove: true);

        await using var db = CreateSqlServerContext();
        var outbox = CreateOutboxService(db, clock);
        var txSvc = CreateBookingTx(db, clock, outbox);

        // WorkingDate = 2026-12-21.
        // Slot 09:00 is ~24h 55m away; at JordanNow = 2026-12-21 07:05 (below), 09:00 is 115 min away (within 120m lead)!
        var apptActive = (await txSvc.CreatePatientBookingAsync(new CreateAppointmentRequest(
            seed.ClinicId, seed.DoctorId, "مريض مؤكد", "0794440001", VisitType.NewVisit, null,
            seed.WorkingDate, new TimeSpan(9, 0, 0)))).Data!;

        var apptCancelled = (await txSvc.CreatePatientBookingAsync(new CreateAppointmentRequest(
            seed.ClinicId, seed.DoctorId, "مريض ملغي", "0794440002", VisitType.NewVisit, null,
            seed.WorkingDate, new TimeSpan(9, 30, 0)))).Data!;

        // Cancel second appointment
        await txSvc.TransitionStatusAsync(
            apptCancelled.Id, null, seed.ClinicId, AppointmentStatus.CancelledByPatient,
            StatusActorRole.Patient, "Patient", "PatientPortal", "Cancelled", ct: CancellationToken.None);

        // Move clock to 2026-12-21 07:05 Amman (UTC = 04:05) -> 09:00 is 115 min away (inside 120m window with 15m tolerance)
        clock.UtcNow = new DateTime(2026, 12, 21, 4, 5, 0, DateTimeKind.Utc);

        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(GetTestConnectionString()));
        services.AddSingleton<IJordanTimeProvider>(clock);
        services.AddScoped<IWebhookDispatcherService, StubWebhookDispatcher>();
        services.AddScoped<INotificationChannelRouter>(_ => new FailingChannelRouter { ThrowOnDispatch = false });
        services.AddScoped<IOutboxService, OutboxService>();
        services.AddLogging();
        await using var sp = services.BuildServiceProvider();

        var worker = new AppointmentReminderWorker(
            sp.GetRequiredService<IServiceScopeFactory>(),
            clock,
            new StaticOptionsMonitor<ReminderOptions>(new ReminderOptions
            {
                Enabled = true,
                LeadMinutes = new[] { 120 },
                WindowToleranceMinutes = 15
            }),
            NullLogger<AppointmentReminderWorker>.Instance);

        var queuedFirst = await worker.ScheduleDueRemindersAsync();
        var queuedSecond = await worker.ScheduleDueRemindersAsync();

        Assert.Equal(1, queuedFirst); // Only active appt queued; cancelled skipped!
        Assert.Equal(0, queuedSecond); // Duplicate reminder prevented via unique IdempotencyKey!

        var reminderMsg = await db.OutboxMessages
            .SingleAsync(m => m.EventType == OutboxEventTypes.AppointmentReminder);
        Assert.Contains(apptActive.Id.ToString(), reminderMsg.IdempotencyKey);

        // Even if queued previously, if appt gets rescheduled before worker processes it, worker skips stale slot!
        await txSvc.RescheduleByPatientAsync(apptActive.BookingReference, new RescheduleAppointmentRequest(
            seed.WorkingDate, new TimeSpan(11, 0, 0)));
        var reminderId = reminderMsg.Id;
        await outbox.ProcessClaimedMessageAsync(reminderId, 3, 30, 1800);
        var updatedReminder = await db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == reminderId);
        Assert.Equal(OutboxStatus.Processed, updatedReminder.Status);
        Assert.Contains("Skipped", updatedReminder.LastError);
        Assert.Equal(0, await db.PatientNotifications.CountAsync(n => n.Type == "AppointmentReminder"));
    }

    [Fact]
    public async Task EndToEnd_RegressionAndIdempotency_AllRolesAgainstLiveSqlServer()
    {
        var clock = new MutableJordanClock();
        var seed = await ResetAndSeedAsync(clock, autoApprove: false);

        using var factory = new MawaidiPhase4Factory();
        var client = factory.CreateClient();

        // 1. Legacy X-Admin-Key header rejected (No bypass)
        var legacyAdminReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/outbox");
        legacyAdminReq.Headers.Add("X-Admin-Key", "any-legacy-key");
        var legacyRes = await client.SendAsync(legacyAdminReq);
        Assert.Equal(HttpStatusCode.Unauthorized, legacyRes.StatusCode);

        // 2. Patient E2E: Login -> Browse Clinics -> Clinic Details -> Doctor Details -> Slots -> Book with X-Idempotency-Key -> Reschedule -> Cancel
        var patLoginRes = await client.PostAsJsonAsync("/api/v1/patient/auth/login", new { phone = "0791234567", password = "Patient@12345" });
        patLoginRes.EnsureSuccessStatusCode();
        var patAuth = await patLoginRes.Content.ReadFromJsonAsync<JsonElement>();
        var patToken = patAuth.GetProperty("token").GetString()!;

        var clinicsRes = await client.GetAsync("/api/v1/clinics");
        clinicsRes.EnsureSuccessStatusCode();
        var clinicDetRes = await client.GetAsync($"/api/v1/clinics/{seed.ClinicId}");
        clinicDetRes.EnsureSuccessStatusCode();
        var docDetRes = await client.GetAsync($"/api/v1/doctors/{seed.DoctorId}");
        docDetRes.EnsureSuccessStatusCode();
        var slotsRes = await client.GetAsync($"/api/v1/doctors/{seed.DoctorId}/slots?date={seed.WorkingDate:yyyy-MM-dd}");
        slotsRes.EnsureSuccessStatusCode();

        var idemKey = $"flutter-e2e-{Guid.NewGuid():N}";
        async Task<HttpResponseMessage> SendIdempotentBookingAsync()
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/appointments")
            {
                Content = JsonContent.Create(new
                {
                    clinicId = seed.ClinicId,
                    doctorId = seed.DoctorId,
                    patientName = "مريض اختبار",
                    patientPhone = "0791234567",
                    visitType = 1,
                    appointmentDate = seed.WorkingDate.ToString("yyyy-MM-dd"),
                    startTime = "09:00:00"
                })
            };
            req.Headers.Add("X-Idempotency-Key", idemKey);
            return await client.SendAsync(req);
        }

        var book1 = await SendIdempotentBookingAsync();
        Assert.Equal(HttpStatusCode.Created, book1.StatusCode);
        var b1Body = await book1.Content.ReadFromJsonAsync<JsonElement>();
        var bookingRef = b1Body.GetProperty("bookingReference").GetString()!;

        // Retry with same X-Idempotency-Key returns same booking (HTTP 200 OK) without duplicate!
        var book2 = await SendIdempotentBookingAsync();
        Assert.Equal(HttpStatusCode.OK, book2.StatusCode);
        var b2Body = await book2.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(bookingRef, b2Body.GetProperty("bookingReference").GetString());

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", patToken);
        var patResched = await client.PatchAsJsonAsync($"/api/v1/appointments/{bookingRef}/reschedule", new
        {
            newDate = seed.WorkingDate.ToString("yyyy-MM-dd"),
            newStartTime = "09:30:00"
        });
        patResched.EnsureSuccessStatusCode();

        // 3. Receptionist E2E: Login -> Dashboard -> Appointments -> Approve -> Manual Booking -> Overlap 409
        client.DefaultRequestHeaders.Authorization = null;
        var recLoginRes = await client.PostAsJsonAsync("/api/v1/portal/login", new { usernameOrEmail = "rec_p4", password = "Rec@12345" });
        recLoginRes.EnsureSuccessStatusCode();
        var recAuth = await recLoginRes.Content.ReadFromJsonAsync<JsonElement>();
        var recToken = recAuth.GetProperty("token").GetString()!;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", recToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/portal/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/v1/portal/appointments/{b1Body.GetProperty("id").GetInt32()}/approve", null)).StatusCode);

        // Receptionist tries ClinicOwner-only endpoint -> 403 Forbidden
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/portal/staff")).StatusCode);

        // Receptionist creates manual booking + verifies conflict returns 409
        var manualOk = await client.PostAsJsonAsync("/api/v1/portal/appointments/manual", new
        {
            doctorId = seed.DoctorId,
            patientName = "زائر عيادة",
            patientPhone = "0795550001",
            visitType = 1,
            appointmentDate = seed.WorkingDate.ToString("yyyy-MM-dd"),
            startTime = "10:30:00"
        });
        Assert.Equal(HttpStatusCode.Created, manualOk.StatusCode);

        var manualConflict = await client.PostAsJsonAsync("/api/v1/portal/appointments/manual", new
        {
            doctorId = seed.DoctorId,
            patientName = "زائر متعارض",
            patientPhone = "0795550002",
            visitType = 1,
            appointmentDate = seed.WorkingDate.ToString("yyyy-MM-dd"),
            startTime = "10:30:00"
        });
        Assert.Equal(HttpStatusCode.Conflict, manualConflict.StatusCode);

        // 4. ClinicOwner E2E: Login -> Staff -> Doctors -> Schedules -> Notification Events
        client.DefaultRequestHeaders.Authorization = null;
        var ownLoginRes = await client.PostAsJsonAsync("/api/v1/portal/login", new { usernameOrEmail = "owner_p4", password = "Clinic@12345" });
        ownLoginRes.EnsureSuccessStatusCode();
        var ownAuth = await ownLoginRes.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownAuth.GetProperty("token").GetString()!);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/portal/staff")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/portal/doctors")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/portal/notifications/events")).StatusCode);

        // Patient cancels booking
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", patToken);
        var cancelRes = await client.PatchAsync($"/api/v1/appointments/{bookingRef}/cancel", null);
        cancelRes.EnsureSuccessStatusCode();

        // 5. SuperAdmin E2E: Login -> Outbox + Notification Providers -> Clinics -> Appointments -> Audit Logs
        client.DefaultRequestHeaders.Authorization = null;
        var admLoginRes = await client.PostAsJsonAsync("/api/v1/auth/admin-login", new { username = "superadmin_p4", password = "Super@12345" });
        admLoginRes.EnsureSuccessStatusCode();
        var admAuth = await admLoginRes.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admAuth.GetProperty("token").GetString()!);

        var outboxApiRes = await client.GetAsync("/api/v1/admin/outbox");
        outboxApiRes.EnsureSuccessStatusCode();
        var outboxJson = await outboxApiRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(outboxJson.GetProperty("totalCount").GetInt32() >= 4); // Created + Rescheduled + Confirmed + Manual Created + Cancelled

        var providersRes = await client.GetAsync("/api/v1/admin/notifications/providers");
        providersRes.EnsureSuccessStatusCode();
        var providersJson = await providersRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(4, providersJson.GetProperty("providers").GetArrayLength());

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/clinics")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/appointments")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/audit-logs")).StatusCode);
    }

    [Fact]
    public async Task Phase5_PhoneNormalization_MatchesPatientNotification_OnClinicApproveAndComplete()
    {
        var clock = new MutableJordanClock();
        var seed = await ResetAndSeedAsync(clock, autoApprove: false);

        using var factory = new MawaidiPhase4Factory();
        var client = factory.CreateClient();

        // Patient uses registered 0791234567 account, but submits booking with +962791234567 international prefix
        var patLoginRes = await client.PostAsJsonAsync("/api/v1/patient/auth/login", new { phone = "0791234567", password = "Patient@12345" });
        patLoginRes.EnsureSuccessStatusCode();
        var patAuth = await patLoginRes.Content.ReadFromJsonAsync<JsonElement>();
        var patToken = patAuth.GetProperty("token").GetString()!;

        var bookRes = await client.PostAsJsonAsync("/api/v1/appointments", new
        {
            clinicId = seed.ClinicId,
            doctorId = seed.DoctorId,
            patientName = "مريض التطبيع",
            patientPhone = "+962791234567",
            visitType = 1,
            appointmentDate = seed.WorkingDate.ToString("yyyy-MM-dd"),
            startTime = "10:00:00"
        });
        Assert.Equal(HttpStatusCode.Created, bookRes.StatusCode);
        var bookBody = await bookRes.Content.ReadFromJsonAsync<JsonElement>();
        var apptId = bookBody.GetProperty("id").GetInt32();
        Assert.Equal("0791234567", bookBody.GetProperty("patientPhone").GetString());

        // Clinic logs in, approves, checks in (if supported), and completes
        var recLogin = await client.PostAsJsonAsync("/api/v1/portal/login", new { usernameOrEmail = "rec_p4", password = "Rec@12345" });
        recLogin.EnsureSuccessStatusCode();
        var recToken = (await recLogin.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", recToken);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/v1/portal/appointments/{apptId}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/v1/portal/appointments/{apptId}/complete", null)).StatusCode);

        // Patient fetches notifications and sees BookingConfirmed + BookingCompleted matched via normalized phone
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", patToken);
        var notifsRes = await client.GetAsync("/api/v1/patient/notifications");
        notifsRes.EnsureSuccessStatusCode();
        var notifs = await notifsRes.Content.ReadFromJsonAsync<JsonElement>();
        var eventTypes = notifs.EnumerateArray().Select(n => n.GetProperty("type").GetString()).ToList();

        Assert.Contains("BookingAccepted", eventTypes);
        Assert.Contains("BookingCompleted", eventTypes);
    }

    [Fact]
    public async Task Phase5_PatientDeviceTokenAndAccountDeletion_RevokesSessionsAndDeactivatesAccount()
    {
        var clock = new MutableJordanClock();
        await ResetAndSeedAsync(clock, autoApprove: false);

        using var factory = new MawaidiPhase4Factory();
        var client = factory.CreateClient();

        // Register a disposable patient account for deletion test
        var regRes = await client.PostAsJsonAsync("/api/v1/patient/auth/register", new
        {
            fullName = "حساب للحذف",
            phone = "0799998877",
            email = "delete.me@example.jo",
            password = "Delete@12345",
            preferredLanguage = "ar"
        });
        Assert.Equal(HttpStatusCode.OK, regRes.StatusCode);
        var regBody = await regRes.Content.ReadFromJsonAsync<JsonElement>();
        var patToken = regBody.GetProperty("token").GetString()!;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", patToken);

        // Register device push token
        var tokenRes = await client.PostAsJsonAsync("/api/v1/patient/device-token", new { deviceToken = "fcm-token-demo-001" });
        Assert.Equal(HttpStatusCode.OK, tokenRes.StatusCode);

        // Wrong password fails deletion with 401
        var badDel = await client.PostAsJsonAsync("/api/v1/patient/account/delete", new { currentPassword = "Wrong@Password", reason = "test" });
        Assert.Equal(HttpStatusCode.Unauthorized, badDel.StatusCode);

        // Correct password deactivates account and revokes sessions
        var okDel = await client.PostAsJsonAsync("/api/v1/patient/account/delete", new { currentPassword = "Delete@12345", reason = "تجربة حذف" });
        Assert.Equal(HttpStatusCode.OK, okDel.StatusCode);

        // Old token is now rejected and login no longer works
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/patient/profile")).StatusCode);
        client.DefaultRequestHeaders.Authorization = null;
        var relogin = await client.PostAsJsonAsync("/api/v1/patient/auth/login", new { phone = "0799998877", password = "Delete@12345" });
        Assert.Equal(HttpStatusCode.Forbidden, relogin.StatusCode);
    }
}
