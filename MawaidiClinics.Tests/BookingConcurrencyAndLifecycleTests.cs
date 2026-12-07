using System.Collections.Concurrent;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.DTOs;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MawaidiClinics.Tests;

[CollectionDefinition("SqlServerDatabase", DisableParallelization = true)]
public class SqlServerDatabaseCollection
{
}

[Collection("SqlServerDatabase")]
public class BookingConcurrencyAndLifecycleTests
{
    private static string GetTestConnectionString()
        => Environment.GetEnvironmentVariable("MAWAIDI_TEST_SQLSERVER_CONNECTION")
           ?? "Server=.\\SQLEXPRESS;Database=MawaidiDB_Test;Trusted_Connection=True;MultipleActiveResultSets=True;TrustServerCertificate=True;";

    private static AppDbContext CreateSqlServerContext(bool withRetryStrategy = true)
    {
        var optsBuilder = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(GetTestConnectionString(), sql =>
            {
                sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                if (withRetryStrategy)
                {
                    sql.EnableRetryOnFailure(
                        maxRetryCount: 5,
                        maxRetryDelay: TimeSpan.FromSeconds(10),
                        errorNumbersToAdd: null);
                }
                sql.CommandTimeout(30);
            });

        return new AppDbContext(optsBuilder.Options);
    }

    private sealed class RecordingWebhookQueue : IWebhookQueue
    {
        public ConcurrentBag<WebhookJob> Jobs { get; } = new();

        public ValueTask EnqueueAsync(WebhookJob job, CancellationToken ct = default)
        {
            Jobs.Add(job);
            return ValueTask.CompletedTask;
        }

        public async IAsyncEnumerable<WebhookJob> ReadAllAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    private static BookingTransactionService CreateTransactionService(
        AppDbContext db,
        IJordanTimeProvider timeProvider,
        IWebhookQueue? webhookQueue = null)
    {
        var slotEngine = new SlotEngineService(db, timeProvider);
        var lifecycle = new BookingLifecycleService(db, timeProvider);
        var notifications = new PatientNotificationService(db);
        return new BookingTransactionService(
            db,
            slotEngine,
            lifecycle,
            notifications,
            webhookQueue ?? new RecordingWebhookQueue(),
            timeProvider);
    }

    private sealed record TestFixtureData(
        int ClinicId,
        int DoctorId,
        int Treatment45Id,
        DateOnly WorkingFutureDate,
        DateOnly OffDayDate);

    private static async Task<TestFixtureData> PrepareCleanFixtureAsync(int maxPatientsPerHour = 0, bool autoApprove = true)
    {
        await using var db = CreateSqlServerContext(withRetryStrategy: false);
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();

        var cityArea = new CityArea { GovernorateAr = "عمان", AreaAr = "عبدون" };
        var specialty = new Specialty { NameAr = "طب الأسنان", NameEn = "Dentistry", IconName = "tooth" };
        db.CityAreas.Add(cityArea);
        db.Specialties.Add(specialty);
        await db.SaveChangesAsync();

        var clinic = new Clinic
        {
            ClinicCode = $"TST-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            PasswordHash = "hash-placeholder",
            NameAr = "عيادة الاختبار",
            NameEn = "Test Clinic",
            BioAr = "اختبار",
            CityAreaId = cityArea.Id,
            AddressAr = "عمان - عبدون",
            Phone = "0791112233",
            IsActive = true,
            AutoApproveBookings = autoApprove,
            MaxPatientsPerHour = maxPatientsPerHour
        };
        db.Clinics.Add(clinic);
        await db.SaveChangesAsync();

        var doctor = new Doctor
        {
            ClinicId = clinic.Id,
            SpecialtyId = specialty.Id,
            FullNameAr = "د. طارق الاختبار",
            TitleAr = "استشاري",
            ConsultationFeeJod = 25.00m,
            SlotDurationMinutes = 30,
            IsActive = true
        };
        db.Doctors.Add(doctor);
        await db.SaveChangesAsync();

        // Pick deterministic future Sunday (working) & Friday (off)
        var target = new DateOnly(2026, 12, 13); // Sunday
        var offDay = new DateOnly(2026, 12, 18); // Friday

        db.DoctorSchedules.Add(new DoctorSchedule
        {
            DoctorId = doctor.Id,
            DayOfWeek = DayOfWeek.Sunday,
            StartTime = new TimeSpan(9, 0, 0),
            EndTime = new TimeSpan(13, 0, 0),
            BreakStart = new TimeSpan(10, 30, 0),
            BreakEnd = new TimeSpan(11, 0, 0),
            IsWorkingDay = true
        });
        db.DoctorSchedules.Add(new DoctorSchedule
        {
            DoctorId = doctor.Id,
            DayOfWeek = DayOfWeek.Monday,
            StartTime = new TimeSpan(9, 0, 0),
            EndTime = new TimeSpan(13, 0, 0),
            IsWorkingDay = true
        });
        db.DoctorSchedules.Add(new DoctorSchedule
        {
            DoctorId = doctor.Id,
            DayOfWeek = DayOfWeek.Friday,
            StartTime = new TimeSpan(9, 0, 0),
            EndTime = new TimeSpan(13, 0, 0),
            IsWorkingDay = false
        });

        var treatment = new ClinicTreatment
        {
            ClinicId = clinic.Id,
            NameAr = "جلسة تنظيف متقدمة",
            DurationMinutes = 45,
            PriceJod = 40.00m,
            IsAvailable = true
        };
        db.ClinicTreatments.Add(treatment);
        await db.SaveChangesAsync();

        return new TestFixtureData(clinic.Id, doctor.Id, treatment.Id, target, offDay);
    }

    [Fact]
    [Trait("Category", "JordanTimezone")]
    public void JordanTimeService_ResolvesAmmanTimezone_And_ConvertsUtcAndPastSlotsCorrectly()
    {
        // Fixed clock: 2026-12-10 07:00:00Z == 2026-12-10 10:00:00 Jordan (UTC+03:00)
        var fixedUtc = new DateTime(2026, 12, 10, 7, 0, 0, DateTimeKind.Utc);
        var jordanClock = new JordanTimeService(() => fixedUtc);

        Assert.NotNull(jordanClock.JordanTimeZone);
        Assert.Equal(new DateTime(2026, 12, 10, 10, 0, 0), jordanClock.JordanNow);
        Assert.Equal(new DateOnly(2026, 12, 10), jordanClock.JordanToday);

        var roundTripUtc = jordanClock.ToUtcFromJordan(new DateOnly(2026, 12, 10), new TimeSpan(10, 0, 0));
        Assert.Equal(fixedUtc, roundTripUtc);

        // Past vs future boundary in Asia/Amman
        Assert.True(jordanClock.IsPastSlot(new DateOnly(2026, 12, 9), new TimeSpan(15, 0, 0)));
        Assert.True(jordanClock.IsPastSlot(new DateOnly(2026, 12, 10), new TimeSpan(9, 30, 0)));
        Assert.True(jordanClock.IsPastSlot(new DateOnly(2026, 12, 10), new TimeSpan(10, 0, 0)));
        Assert.False(jordanClock.IsPastSlot(new DateOnly(2026, 12, 10), new TimeSpan(10, 30, 0)));
        Assert.False(jordanClock.IsPastSlot(new DateOnly(2026, 12, 11), new TimeSpan(9, 0, 0)));

        // Allow in-progress walk-in slot (e.g. 09:45-10:15 while current time is 10:00)
        Assert.False(jordanClock.IsPastSlot(
            new DateOnly(2026, 12, 10),
            new TimeSpan(9, 45, 0),
            new TimeSpan(10, 15, 0),
            allowInProgress: true));
    }

    [Fact]
    [Trait("Category", "SlotEngine")]
    public async Task SlotEngine_RespectsSchedule_Breaks_Duration_TimeOffs_And_Overlaps_OnSqlServer()
    {
        var fx = await PrepareCleanFixtureAsync();
        var clock = new JordanTimeService(() => new DateTime(2026, 12, 10, 6, 0, 0, DateTimeKind.Utc));

        await using var db = CreateSqlServerContext();
        var engine = new SlotEngineService(db, clock);

        // 1. Non-working day returns 0 slots
        var offDaySlots = await engine.GetSlotsForDoctorAsync(fx.DoctorId, fx.OffDayDate);
        Assert.Empty(offDaySlots);

        // 2. Working day (09:00-13:00, break 10:30-11:00, 30m duration): exact 7 slots
        var slots = await engine.GetSlotsForDoctorAsync(fx.DoctorId, fx.WorkingFutureDate);
        Assert.Equal(
            new[] { "09:00", "09:30", "10:00", "11:00", "11:30", "12:00", "12:30" },
            slots.Select(s => s.StartTime).ToArray());
        Assert.All(slots, s => Assert.True(s.IsAvailable));

        // 3. Custom 45m treatment duration skips anything crossing 10:30 break or 13:00 end
        var slots45 = await engine.GetSlotsForDoctorAsync(fx.DoctorId, fx.WorkingFutureDate, durationMinutesOverride: 45);
        Assert.DoesNotContain(slots45, s => s.StartTime == "10:00"); // 10:00-10:45 overlaps break 10:30-11:00
        Assert.DoesNotContain(slots45, s => s.StartTime == "12:30"); // 12:30-13:15 exceeds 13:00

        // 4. Partial overlap booking (manual 11:15-11:45) blocks both 11:00-11:30 and 11:30-12:00
        db.Appointments.Add(new Appointment
        {
            BookingReference = $"MWD-OVL-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            ClinicId = fx.ClinicId,
            DoctorId = fx.DoctorId,
            PatientName = "مريض متداخل",
            PatientPhone = "0790001122",
            AppointmentDate = fx.WorkingFutureDate,
            StartTime = new TimeSpan(11, 15, 0),
            EndTime = new TimeSpan(11, 45, 0),
            Status = AppointmentStatus.Confirmed
        });
        await db.SaveChangesAsync();

        var afterOverlap = await engine.GetSlotsForDoctorAsync(fx.DoctorId, fx.WorkingFutureDate);
        Assert.False(afterOverlap.First(s => s.StartTime == "11:00").IsAvailable);
        Assert.False(afterOverlap.First(s => s.StartTime == "11:30").IsAvailable);
        Assert.True(afterOverlap.First(s => s.StartTime == "12:00").IsAvailable);

        // 5. Partial leave 09:00-09:30 marks 09:00 unavailable
        var partialLeave = new DoctorTimeOff
        {
            DoctorId = fx.DoctorId,
            Date = fx.WorkingFutureDate,
            StartTime = new TimeSpan(9, 0, 0),
            EndTime = new TimeSpan(9, 30, 0),
            ReasonAr = "ظرف طارئ"
        };
        db.DoctorTimeOffs.Add(partialLeave);
        await db.SaveChangesAsync();

        var afterPartialLeave = await engine.GetSlotsForDoctorAsync(fx.DoctorId, fx.WorkingFutureDate);
        Assert.False(afterPartialLeave.First(s => s.StartTime == "09:00").IsAvailable);
        Assert.True(afterPartialLeave.First(s => s.StartTime == "09:30").IsAvailable);

        // 6. Full-day leave blocks all slots
        db.DoctorTimeOffs.Add(new DoctorTimeOff
        {
            DoctorId = fx.DoctorId,
            Date = fx.WorkingFutureDate,
            StartTime = null,
            EndTime = null,
            ReasonAr = "إجازة سنوية"
        });
        await db.SaveChangesAsync();

        var afterFullLeave = await engine.GetSlotsForDoctorAsync(fx.DoctorId, fx.WorkingFutureDate);
        Assert.Empty(afterFullLeave);
    }

    [Fact]
    [Trait("Category", "LifecycleAndValidation")]
    public async Task BookingLifecycle_Reschedule_Cancel_Complete_NoShow_And_AuditHistory_WorkWithStrictRules()
    {
        var fx = await PrepareCleanFixtureAsync(maxPatientsPerHour: 1, autoApprove: false);
        var clock = new JordanTimeService(() => new DateTime(2026, 12, 10, 6, 0, 0, DateTimeKind.Utc));
        var webhookQueue = new RecordingWebhookQueue();

        await using var db = CreateSqlServerContext();
        var txSvc = CreateTransactionService(db, clock, webhookQueue);

        // 1. Create Patient booking -> Pending (AutoApproveBookings = false)
        var createRes = await txSvc.CreatePatientBookingAsync(new CreateAppointmentRequest(
            fx.ClinicId,
            fx.DoctorId,
            "ليث المومني",
            "0795554411",
            VisitType.NewVisit,
            "ألم أسنان",
            fx.WorkingFutureDate,
            new TimeSpan(9, 0, 0)));

        Assert.True(createRes.Success, createRes.ErrorMessageAr);
        Assert.Equal(StatusCodes.Status201Created, createRes.HttpStatusCode);
        Assert.Equal(AppointmentStatus.Pending, createRes.Data!.Status);
        var bookingRef = createRes.Data.BookingReference;
        var apptId = createRes.Data.Id;

        // 2. Hourly capacity = 1 -> second booking in same 09:00 hour (at 09:30) fails with 409 Conflict
        var capRes = await txSvc.CreatePatientBookingAsync(new CreateAppointmentRequest(
            fx.ClinicId,
            fx.DoctorId,
            "رامي الحسن",
            "0795554499",
            VisitType.NewVisit,
            null,
            fx.WorkingFutureDate,
            new TimeSpan(9, 30, 0)));

        Assert.False(capRes.Success);
        Assert.Equal(StatusCodes.Status409Conflict, capRes.HttpStatusCode);
        Assert.Equal("CLINIC_HOURLY_CAPACITY_EXCEEDED", capRes.ErrorCode);

        // 3. Approve appointment -> Confirmed
        var approveRes = await txSvc.TransitionStatusAsync(
            apptId, null, fx.ClinicId,
            AppointmentStatus.Confirmed,
            StatusActorRole.ClinicAdmin,
            "ClinicOwner:admin",
            "ClinicPortal",
            "ClinicApproved",
            webhookEventType: "appointment.confirmed");
        Assert.True(approveRes.Success);
        Assert.Equal(AppointmentStatus.Confirmed, approveRes.Data!.Status);

        // 4. Duplicate Approve fails cleanly (no duplicate audit row)
        var dupApprove = await txSvc.TransitionStatusAsync(
            apptId, null, fx.ClinicId,
            AppointmentStatus.Confirmed,
            StatusActorRole.ClinicAdmin,
            "ClinicOwner:admin",
            "ClinicPortal",
            "ClinicApproved");
        Assert.False(dupApprove.Success);
        Assert.Equal(StatusCodes.Status409Conflict, dupApprove.HttpStatusCode);

        // 5. Reschedule to 11:00 frees 09:00 and occupies 11:00 (returns to Pending because AutoApproveBookings=false)
        var reschedRes = await txSvc.RescheduleByPatientAsync(bookingRef, new RescheduleAppointmentRequest(
            fx.WorkingFutureDate,
            new TimeSpan(11, 0, 0)));
        Assert.True(reschedRes.Success, reschedRes.ErrorMessageAr);
        Assert.Equal("11:00", reschedRes.Data!.StartTime);
        Assert.Equal(AppointmentStatus.Pending, reschedRes.Data.Status);

        var reapproveRes = await txSvc.TransitionStatusAsync(
            apptId, null, fx.ClinicId,
            AppointmentStatus.Confirmed,
            StatusActorRole.ClinicAdmin,
            "ClinicOwner:admin",
            "ClinicPortal",
            "ClinicApproved");
        Assert.True(reapproveRes.Success);

        var slotEngine = new SlotEngineService(db, clock);
        Assert.True(await slotEngine.IsSlotAvailableAsync(fx.DoctorId, fx.WorkingFutureDate, new TimeSpan(9, 0, 0), new TimeSpan(9, 30, 0)));
        Assert.False(await slotEngine.IsSlotAvailableAsync(fx.DoctorId, fx.WorkingFutureDate, new TimeSpan(11, 0, 0), new TimeSpan(11, 30, 0)));

        // 6. Check-in works once; duplicate check-in returns 409 Conflict
        var checkin1 = await txSvc.CheckInAsync(fx.ClinicId, apptId, "ClinicOwner:admin");
        Assert.True(checkin1.Success);
        var checkin2 = await txSvc.CheckInAsync(fx.ClinicId, apptId, "ClinicOwner:admin");
        Assert.False(checkin2.Success);
        Assert.Equal(StatusCodes.Status409Conflict, checkin2.HttpStatusCode);

        // 7. Complete visit -> terminal; patient cannot cancel completed visit; double complete rejected
        var completeRes = await txSvc.TransitionStatusAsync(
            apptId, null, fx.ClinicId,
            AppointmentStatus.Completed,
            StatusActorRole.ClinicAdmin,
            "ClinicOwner:admin",
            "ClinicPortal",
            "ClinicCompleted",
            webhookEventType: "appointment.completed");
        Assert.True(completeRes.Success);

        var cancelCompleted = await txSvc.TransitionStatusAsync(
            null, bookingRef, null,
            AppointmentStatus.CancelledByPatient,
            StatusActorRole.Patient,
            "Patient",
            "PatientPortal",
            "CancelledByPatient");
        Assert.False(cancelCompleted.Success);
        Assert.Equal(StatusCodes.Status409Conflict, cancelCompleted.HttpStatusCode);

        var doubleComplete = await txSvc.TransitionStatusAsync(
            apptId, null, fx.ClinicId,
            AppointmentStatus.Completed,
            StatusActorRole.ClinicAdmin,
            "ClinicOwner:admin",
            "ClinicPortal",
            "ClinicCompleted");
        Assert.False(doubleComplete.Success);

        // 8. Verify full Audit History with Source populated
        var histories = await db.AppointmentStatusHistories
            .AsNoTracking()
            .Where(h => h.AppointmentId == apptId)
            .OrderBy(h => h.Id)
            .ToListAsync();

        Assert.Equal(6, histories.Count); // Created, Approved, Rescheduled, ReApproved, CheckedIn, Completed
        Assert.Contains(histories, h => h.Source == "PatientPortal" && h.Reason == "PatientBooked");
        Assert.Contains(histories, h => h.Source == "ClinicPortal" && h.Reason == "ClinicApproved");
        Assert.Contains(histories, h => h.Source == "PatientPortal" && h.Reason == "PatientReschedule");
        Assert.Contains(histories, h => h.Source == "ClinicPortal" && h.Reason == "PatientCheckedIn");
        Assert.Contains(histories, h => h.Source == "ClinicPortal" && h.Reason == "ClinicCompleted");

        // Verify webhooks queued ONLY for committed operations (Created, Approved, Rescheduled, Completed = 4)
        Assert.Equal(4, webhookQueue.Jobs.Count);

        // 9. Verify Blocked Patient & NoShow transition on fresh booking
        db.BlockedPatients.Add(new BlockedPatient { PatientPhone = "0789990000", ReasonAr = "عدم حضور متكرر" });
        await db.SaveChangesAsync();

        var blockedRes = await txSvc.CreatePatientBookingAsync(new CreateAppointmentRequest(
            fx.ClinicId, fx.DoctorId, "محظور", "0789990000", VisitType.NewVisit, null, fx.WorkingFutureDate, new TimeSpan(9, 0, 0)));
        Assert.False(blockedRes.Success);
        Assert.Equal(StatusCodes.Status400BadRequest, blockedRes.HttpStatusCode);

        var manualRes = await txSvc.CreateManualClinicBookingAsync(
            fx.ClinicId,
            "Receptionist:sara",
            new ManualAppointmentRequest(fx.DoctorId, "سالم عودة", "0792223344", VisitType.FollowUp, null, fx.WorkingFutureDate, new TimeSpan(12, 0, 0)));
        Assert.True(manualRes.Success);

        var noShowRes = await txSvc.TransitionStatusAsync(
            manualRes.Data!.Id, null, fx.ClinicId,
            AppointmentStatus.NoShow,
            StatusActorRole.ClinicAdmin,
            "Receptionist:sara",
            "ClinicPortal",
            "PatientNoShow");
        Assert.True(noShowRes.Success);
        Assert.Equal(AppointmentStatus.NoShow, noShowRes.Data!.Status);
    }

    [Fact]
    [Trait("Category", "SqlServerConcurrency")]
    public async Task Concurrency_SameSlot_TenParallelBookings_OnlyOneSucceeds_OnRealSqlServer()
    {
        var fx = await PrepareCleanFixtureAsync(maxPatientsPerHour: 0, autoApprove: true);
        var clock = new JordanTimeService(() => new DateTime(2026, 12, 10, 6, 0, 0, DateTimeKind.Utc));
        var webhookQueue = new RecordingWebhookQueue();

        const int concurrentWorkers = 10;
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readyCount = 0;

        var tasks = Enumerable.Range(1, concurrentWorkers).Select(idx => Task.Run(async () =>
        {
            await using var workerDb = CreateSqlServerContext(withRetryStrategy: true);
            var txSvc = CreateTransactionService(workerDb, clock, webhookQueue);

            if (Interlocked.Increment(ref readyCount) == concurrentWorkers)
                barrier.TrySetResult();

            await barrier.Task;

            return await txSvc.CreatePatientBookingAsync(new CreateAppointmentRequest(
                fx.ClinicId,
                fx.DoctorId,
                $"مريض متزامن {idx}",
                $"07910000{idx:D2}",
                VisitType.NewVisit,
                "Concurrent booking stress test",
                fx.WorkingFutureDate,
                new TimeSpan(9, 30, 0)));
        })).ToArray();

        var results = await Task.WhenAll(tasks);

        var successes = results.Where(r => r.Success).ToList();
        var conflicts = results.Where(r => !r.Success && r.HttpStatusCode == StatusCodes.Status409Conflict).ToList();

        Assert.Single(successes);
        Assert.Equal(concurrentWorkers - 1, conflicts.Count);
        Assert.Single(webhookQueue.Jobs);

        // Verify persisted state in MawaidiDB_Test
        await using var verifyDb = CreateSqlServerContext(withRetryStrategy: false);
        var savedAppointments = await verifyDb.Appointments
            .AsNoTracking()
            .Where(a => a.DoctorId == fx.DoctorId && a.AppointmentDate == fx.WorkingFutureDate && a.StartTime == new TimeSpan(9, 30, 0))
            .ToListAsync();

        Assert.Single(savedAppointments);
        var winnerId = savedAppointments[0].Id;
        Assert.Equal(successes[0].Data!.BookingReference, savedAppointments[0].BookingReference);

        var historyCount = await verifyDb.AppointmentStatusHistories
            .AsNoTracking()
            .CountAsync(h => h.AppointmentId == winnerId);
        Assert.Equal(1, historyCount);

        var orphanHistories = await verifyDb.AppointmentStatusHistories
            .AsNoTracking()
            .CountAsync(h => !verifyDb.Appointments.Any(a => a.Id == h.AppointmentId));
        Assert.Equal(0, orphanHistories);
    }

    [Fact]
    [Trait("Category", "SqlServerConcurrency")]
    public async Task Concurrency_PartialOverlappingIntervals_OnlyOneSucceeds_OnRealSqlServer()
    {
        var fx = await PrepareCleanFixtureAsync();
        var clock = new JordanTimeService(() => new DateTime(2026, 12, 10, 6, 0, 0, DateTimeKind.Utc));
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Worker A books 11:00-11:30 via patient booking; Worker B books 11:15-11:45 via manual clinic booking
        var taskPatient = Task.Run(async () =>
        {
            await using var db = CreateSqlServerContext();
            var txSvc = CreateTransactionService(db, clock);
            await barrier.Task;
            return (await txSvc.CreatePatientBookingAsync(new CreateAppointmentRequest(
                fx.ClinicId, fx.DoctorId, "مريض ١", "0793331111", VisitType.NewVisit, null, fx.WorkingFutureDate, new TimeSpan(11, 0, 0)))).Success;
        });

        var taskManual = Task.Run(async () =>
        {
            await using var db = CreateSqlServerContext();
            var txSvc = CreateTransactionService(db, clock);
            await barrier.Task;
            return (await txSvc.CreateManualClinicBookingAsync(
                fx.ClinicId,
                "ClinicOwner:admin",
                new ManualAppointmentRequest(fx.DoctorId, "مريض ٢", "0793332222", VisitType.NewVisit, null, fx.WorkingFutureDate, new TimeSpan(11, 15, 0)))).Success;
        });

        barrier.SetResult();
        var outcomes = await Task.WhenAll(taskPatient, taskManual);
        Assert.Equal(1, outcomes.Count(x => x));

        await using var verifyDb = CreateSqlServerContext(withRetryStrategy: false);
        var activeCount = await verifyDb.Appointments.CountAsync(a => a.DoctorId == fx.DoctorId && a.AppointmentDate == fx.WorkingFutureDate);
        Assert.Equal(1, activeCount);
    }

    [Fact]
    [Trait("Category", "SqlServerConcurrency")]
    public async Task Concurrency_SimultaneousCancelAndComplete_OnlyOneTerminalTransitionWins_OnRealSqlServer()
    {
        var fx = await PrepareCleanFixtureAsync();
        var clock = new JordanTimeService(() => new DateTime(2026, 12, 10, 6, 0, 0, DateTimeKind.Utc));

        int apptId;
        string bookingRef;
        await using (var seedDb = CreateSqlServerContext())
        {
            var seedSvc = CreateTransactionService(seedDb, clock);
            var created = await seedSvc.CreatePatientBookingAsync(new CreateAppointmentRequest(
                fx.ClinicId, fx.DoctorId, "مريض سباق الحالة", "0794445566", VisitType.NewVisit, null, fx.WorkingFutureDate, new TimeSpan(12, 0, 0)));
            Assert.True(created.Success);
            apptId = created.Data!.Id;
            bookingRef = created.Data.BookingReference;
        }

        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var cancelTask = Task.Run(async () =>
        {
            await using var db = CreateSqlServerContext();
            var txSvc = CreateTransactionService(db, clock);
            await barrier.Task;
            return await txSvc.TransitionStatusAsync(
                null, bookingRef, null,
                AppointmentStatus.CancelledByPatient,
                StatusActorRole.Patient,
                "Patient",
                "PatientPortal",
                "CancelledByPatient");
        });

        var completeTask = Task.Run(async () =>
        {
            await using var db = CreateSqlServerContext();
            var txSvc = CreateTransactionService(db, clock);
            await barrier.Task;
            return await txSvc.TransitionStatusAsync(
                apptId, null, fx.ClinicId,
                AppointmentStatus.Completed,
                StatusActorRole.ClinicAdmin,
                "ClinicOwner:admin",
                "ClinicPortal",
                "ClinicCompleted");
        });

        barrier.SetResult();
        var results = await Task.WhenAll(cancelTask, completeTask);

        Assert.Equal(1, results.Count(r => r.Success));
        Assert.Equal(1, results.Count(r => !r.Success && r.HttpStatusCode == StatusCodes.Status409Conflict));

        await using var verifyDb = CreateSqlServerContext(withRetryStrategy: false);
        var histories = await verifyDb.AppointmentStatusHistories
            .AsNoTracking()
            .Where(h => h.AppointmentId == apptId)
            .ToListAsync();

        // Only initial booking + 1 winning terminal transition
        Assert.Equal(2, histories.Count);
    }
}
