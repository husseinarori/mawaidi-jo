using System.Security.Cryptography;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Security;
using MawaidiClinics.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MawaidiClinics.Api.Data;

public class AppDbContext : DbContext
{
    private readonly ITenantContext? _tenantContext;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext? tenantContext = null)
        : base(options)
    {
        _tenantContext = tenantContext;
    }

    private int? CurrentClinicTenantId => _tenantContext?.ScopedClinicId;

    public DbSet<CityArea> CityAreas => Set<CityArea>();
    public DbSet<Specialty> Specialties => Set<Specialty>();
    public DbSet<Clinic> Clinics => Set<Clinic>();
    public DbSet<Doctor> Doctors => Set<Doctor>();
    public DbSet<DoctorSchedule> DoctorSchedules => Set<DoctorSchedule>();
    public DbSet<DoctorTimeOff> DoctorTimeOffs => Set<DoctorTimeOff>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<BlockedPatient> BlockedPatients => Set<BlockedPatient>();
    public DbSet<WebhookDeliveryLog> WebhookDeliveryLogs => Set<WebhookDeliveryLog>();
    public DbSet<AppointmentStatusHistory> AppointmentStatusHistories => Set<AppointmentStatusHistory>();
    public DbSet<PatientAccount> PatientAccounts => Set<PatientAccount>();
    public DbSet<PatientFavorite> PatientFavorites => Set<PatientFavorite>();
    public DbSet<PatientNotification> PatientNotifications => Set<PatientNotification>();
    public DbSet<ClinicUser> ClinicUsers => Set<ClinicUser>();
    public DbSet<ClinicReview> ClinicReviews => Set<ClinicReview>();
    public DbSet<ClinicTreatment> ClinicTreatments => Set<ClinicTreatment>();
    public DbSet<SuperAdminAccount> SuperAdminAccounts => Set<SuperAdminAccount>();
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();
    public DbSet<AuthRefreshToken> AuthRefreshTokens => Set<AuthRefreshToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Defense-in-depth multi-tenant Global Query Filters (engaged ONLY when request has an authenticated ClinicUser tenant)
        modelBuilder.Entity<Doctor>().HasQueryFilter(d => CurrentClinicTenantId == null || d.ClinicId == CurrentClinicTenantId);
        modelBuilder.Entity<Appointment>().HasQueryFilter(a => CurrentClinicTenantId == null || a.ClinicId == CurrentClinicTenantId);
        modelBuilder.Entity<ClinicUser>().HasQueryFilter(u => CurrentClinicTenantId == null || u.ClinicId == CurrentClinicTenantId);
        modelBuilder.Entity<ClinicTreatment>().HasQueryFilter(t => CurrentClinicTenantId == null || t.ClinicId == CurrentClinicTenantId);
        modelBuilder.Entity<ClinicReview>().HasQueryFilter(r => CurrentClinicTenantId == null || r.ClinicId == CurrentClinicTenantId);
        modelBuilder.Entity<WebhookDeliveryLog>().HasQueryFilter(w => CurrentClinicTenantId == null || w.ClinicId == CurrentClinicTenantId);
        modelBuilder.Entity<BlockedPatient>().HasQueryFilter(b => CurrentClinicTenantId == null || b.ClinicId == CurrentClinicTenantId);
        modelBuilder.Entity<DoctorSchedule>().HasQueryFilter(s => CurrentClinicTenantId == null || (s.Doctor != null && s.Doctor.ClinicId == CurrentClinicTenantId));
        modelBuilder.Entity<DoctorTimeOff>().HasQueryFilter(t => CurrentClinicTenantId == null || (t.Doctor != null && t.Doctor.ClinicId == CurrentClinicTenantId));
        modelBuilder.Entity<AppointmentStatusHistory>().HasQueryFilter(h => CurrentClinicTenantId == null || (h.Appointment != null && h.Appointment.ClinicId == CurrentClinicTenantId));
    }

    public static async Task SeedAsync(AppDbContext db)
    {

        var jordanAreas = new (string Gov, string Area)[]
        {
            // عمّان
            ("عمّان", "عبدون"),
            ("عمّان", "الصويفية"),
            ("عمّان", "جبل عمّان"),
            ("عمّان", "الشميساني"),
            ("عمّان", "جبل الحسين"),
            ("عمّان", "خلدا"),
            ("عمّان", "تلاع العلي"),
            ("عمّان", "الجبيهة"),
            ("عمّان", "صويلح"),
            ("عمّان", "دابوق"),
            ("عمّان", "مرج الحمام"),
            ("عمّان", "المقابلين"),
            ("عمّان", "طبربور"),
            ("عمّان", "ماركا"),
            ("عمّان", "الوحدات"),
            ("عمّان", "وسط البلد"),
            ("عمّان", "البيادر ووادي السير"),
            ("عمّان", "ناعور"),
            ("عمّان", "سحاب"),
            ("عمّان", "القويسمة"),
            ("عمّان", "أبو نصير"),
            ("عمّان", "شفا بدران"),
            ("عمّان", "أم أذينة"),
            ("عمّان", "الرابية"),
            ("عمّان", "الجندويل"),
            ("عمّان", "الهاشمي الشمالي"),
            ("عمّان", "الهاشمي الجنوبي"),
            ("عمّان", "النزهة"),
            ("عمّان", "جبل التاج"),
            ("عمّان", "جبل الجوفة"),
            ("عمّان", "الموقر"),
            ("عمّان", "الجيزة"),
            ("عمّان", "أم الرصاص"),

            // الزرقاء
            ("الزرقاء", "الزرقاء الجديدة"),
            ("الزرقاء", "وسط الزرقاء"),
            ("الزرقاء", "حي معصوم"),
            ("الزرقاء", "الرصيفة"),
            ("الزرقاء", "الهاشمية"),
            ("الزرقاء", "الأزرق"),
            ("الزرقاء", "حي الرمزي"),
            ("الزرقاء", "حي الأمير محمد"),
            ("الزرقاء", "جبل طارق"),
            ("الزرقاء", "وادي الحجر"),
            ("الزرقاء", "بيرين"),
            ("الزرقاء", "الضليل"),
            ("الزرقاء", "الحلابات"),

            // إربد
            ("إربد", "وسط إربد"),
            ("إربد", "شارع الجامعة"),
            ("إربد", "الحصن"),
            ("إربد", "الرمثا"),
            ("إربد", "بني كنانة"),
            ("إربد", "الأغوار الشمالية"),
            ("إربد", "الكورة - دير أبي سعيد"),
            ("إربد", "المزار الشمالي"),
            ("إربد", "الطيبة"),
            ("إربد", "الوسطية"),
            ("إربد", "إيدون"),
            ("إربد", "حوارة"),
            ("إربد", "الصريح"),
            ("إربد", "كفر أسد"),
            ("إربد", "سما الروسان"),
// البلقاء
            ("البلقاء", "السلط"),
            ("البلقاء", "الفحيص"),
            ("البلقاء", "ماحص"),
            ("البلقاء", "عين الباشا"),
            ("البلقاء", "الشونة الجنوبية"),
            ("البلقاء", "دير علا"),
            ("البلقاء", "زي"),
            ("البلقاء", "عيرا ويرقا"),
            ("البلقاء", "أم جوزة"),
            ("البلقاء", "البقعة"),

            // مادبا
            ("مادبا", "وسط مادبا"),
            ("مادبا", "ذيبان"),
            ("مادبا", "ماعين"),
            ("مادبا", "الفيصلية"),
            ("مادبا", "جرينة"),

            // جرش
            ("جرش", "وسط جرش"),
            ("جرش", "سوف"),
            ("جرش", "المصطبة"),
            ("جرش", "البركتة"),
            ("جرش", "قفقفا"),
            ("جرش", "ساكب"),

            // عجلون
            ("عجلون", "وسط عجلون"),
            ("عجلون", "عنجرة"),
            ("عجلون", "كفرنجة"),
            ("عجلون", "عرجان"),
            ("عجلون", "صخرة"),
            ("عجلون", "الهاشمية - عجلون"),

            // المفرق
            ("المفرق", "وسط المفرق"),
            ("المفرق", "البادية الشمالية"),
            ("المفرق", "البادية الشمالية الغربية"),
            ("المفرق", "الرويشد"),
            ("المفرق", "رحاب"),
            ("المفرق", "بلعما"),
            ("المفرق", "أم الجمال"),
            ("المفرق", "إرحاب"),

            // الكرك
            ("الكرك", "وسط الكرك"),
            ("الكرك", "المزار الجنوبي"),
            ("الكرك", "مؤتة"),
            ("الكرك", "الأغوار الجنوبية - غور الصافي"),
            ("الكرك", "القصر"),
            ("الكرك", "الحسا"),
            ("الكرك", "الثنية"),
            ("الكرك", "فقوع"),
            ("الكرك", "عي"),

            // الطفيلة
            ("الطفيلة", "وسط الطفيلة"),
            ("الطفيلة", "بصيرا"),
            ("الطفيلة", "الحسا - الطفيلة"),
            ("الطفيلة", "غور فيفا"),
            ("الطفيلة", "العيص"),

            // معان
            ("معان", "وسط معان"),
            ("معان", "البتراء - وادي موسى"),
            ("معان", "الشوبك"),
            ("معان", "الحسينية"),
            ("معان", "الجفر"),
            ("معان", "أيل"),

            // العقبة
            ("العقبة", "وسط العقبة"),
            ("العقبة", "القويرة"),
            ("العقبة", "الديسة"),
            ("العقبة", "وادي عربة")
        };
var existingSet = (await db.CityAreas
            .Select(x => new { x.GovernorateAr, x.AreaAr })
            .ToListAsync())
            .Select(x => $"{x.GovernorateAr}|{x.AreaAr}")
            .ToHashSet();

        var newAreas = jordanAreas
            .Where(item => !existingSet.Contains($"{item.Gov}|{item.Area}"))
            .Select(item => new CityArea { GovernorateAr = item.Gov, AreaAr = item.Area })
            .ToList();

        if (newAreas.Count > 0)
        {
            db.CityAreas.AddRange(newAreas);
            await db.SaveChangesAsync();
        }

        if (await db.Clinics.AnyAsync())
            return;

        var ammanAbdoun = await db.CityAreas.FirstAsync(a => a.GovernorateAr == "عمّان" && a.AreaAr == "عبدون");
        var zarqaNew = await db.CityAreas.FirstAsync(a => a.GovernorateAr == "الزرقاء" && a.AreaAr == "الزرقاء الجديدة");

        var dental = new Specialty { NameAr = "طب وتقويم الأسنان", NameEn = "Dentistry", IconName = "dentistry" };
        var internalMed = new Specialty { NameAr = "الباطنية والقلب", NameEn = "Internal Medicine", IconName = "cardiology" };
        var pediatrics = new Specialty { NameAr = "طب الأطفال", NameEn = "Pediatrics", IconName = "child_care" };
        var derma = new Specialty { NameAr = "الجلدية والتجميل", NameEn = "Dermatology", IconName = "spa" };

        db.Specialties.AddRange(dental, internalMed, pediatrics, derma);
        await db.SaveChangesAsync();

        var devClinic1Key = $"mwd_dev101_{Guid.NewGuid():N}";
        var devClinic2Key = $"mwd_dev102_{Guid.NewGuid():N}";
        var clinic1 = new Clinic
        {
            ClinicCode = "CLN-101",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword($"MwdDev!{Guid.NewGuid():N}"),
            AutoApproveBookings = true,
            MaxPatientsPerHour = 4,
            NameAr = "عيادة د. شيماء محمد لطب الأسنان",
            NameEn = "Dr. Shaimaa Mohammad Dental Clinic",
            BioAr = "عيادة متخصصة في تجميل وزراعة الأسنان وتقويم الأسنان الرقمي بأحدث الأجهزة.",
            CityAreaId = ammanAbdoun.Id,
            AddressAr = "عمّان - دوار عبدون، مجمع النخبة الطبي، الطابق 3",
            GoogleMapsUrl = "https://maps.google.com/?q=Abdoun+Amman+Jordan",
            Phone = "0791112233",
            Rating = 4.9,
            IsActive = true,
            ApiKey = $"prefix_{devClinic1Key[..12]}",
            ApiKeyHash = TokenAndSessionService.ComputeSha256Hex(devClinic1Key),
            WebhookSecret = $"whsec_{Guid.NewGuid():N}",
            WebhookUrl = null
        };

        var clinic2 = new Clinic
        {
            ClinicCode = "CLN-102",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword($"MwdDev!{Guid.NewGuid():N}"),
            AutoApproveBookings = false,
            MaxPatientsPerHour = 3,
            NameAr = "عيادات الشفاء التخصصية",
            NameEn = "Al-Shifa Specialty Clinics",
            BioAr = "نخبة من استشاريي الباطنية والأطفال في قلب الزرقاء الجديدة.",
            CityAreaId = zarqaNew.Id,
            AddressAr = "الزرقاء الجديدة - شارع 36، مقابل مجمع المدارس",
            GoogleMapsUrl = "https://maps.google.com/?q=New+Zarqa+Jordan",
            Phone = "0785556677",
            Rating = 4.8,
            IsActive = true,
            ApiKey = $"prefix_{devClinic2Key[..12]}",
            ApiKeyHash = TokenAndSessionService.ComputeSha256Hex(devClinic2Key),
            WebhookSecret = $"whsec_{Guid.NewGuid():N}",
            WebhookUrl = null
        };

        db.Clinics.AddRange(clinic1, clinic2);
        await db.SaveChangesAsync();

        var doc1 = new Doctor
        {
            ClinicId = clinic1.Id,
            SpecialtyId = dental.Id,
            FullNameAr = "د. شيماء محمد",
            TitleAr = "استشارية تجميل وتقويم الأسنان",
            ConsultationFeeJod = 25.00m,
            SlotDurationMinutes = 30,
            ExternalClinicDoctorId = "HIS-DOC-101",
            IsActive = true
        };

        var doc2 = new Doctor
        {
            ClinicId = clinic2.Id,
            SpecialtyId = internalMed.Id,
            FullNameAr = "د. أحمد الخالدي",
            TitleAr = "استشاري الأمراض الباطنية",
            ConsultationFeeJod = 20.00m,
            SlotDurationMinutes = 20,
            ExternalClinicDoctorId = "SHF-DOC-201",
            IsActive = true
        };

        db.Doctors.AddRange(doc1, doc2);
        await db.SaveChangesAsync();

        var workDays = new[] { DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday };
        foreach (var day in workDays)
        {
            db.DoctorSchedules.Add(new DoctorSchedule
            {
                DoctorId = doc1.Id,
                DayOfWeek = day,
                StartTime = new TimeSpan(10, 0, 0),
                EndTime = new TimeSpan(18, 0, 0),
                BreakStart = new TimeSpan(14, 0, 0),
                BreakEnd = new TimeSpan(15, 0, 0),
                IsWorkingDay = true
            });

            db.DoctorSchedules.Add(new DoctorSchedule
            {
                DoctorId = doc2.Id,
                DayOfWeek = day,
                StartTime = new TimeSpan(09, 0, 0),
                EndTime = new TimeSpan(16, 0, 0),
                BreakStart = new TimeSpan(12, 30, 0),
                BreakEnd = new TimeSpan(13, 0, 0),
                IsWorkingDay = true
            });
        }

        await db.SaveChangesAsync();
    }
}
