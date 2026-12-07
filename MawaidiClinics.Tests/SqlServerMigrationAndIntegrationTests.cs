using System.Data;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Models;
using MawaidiClinics.Api.Services;
using MawaidiClinics.Migrator;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace MawaidiClinics.Tests;

[Collection("SqlServerDatabase")]
public class SqlServerMigrationAndIntegrationTests
{
    private static string FindApiRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir != null; i++)
        {
            var candidate = Path.Combine(dir.FullName, "MawaidiClinics.Api");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate MawaidiClinics.Api directory.");
    }

    private static AppDbContext CreateDesignTimeSqlServerContext(string? connectionString = null)
    {
        var conn = connectionString
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=MawaidiDB_Test;Trusted_Connection=True;MultipleActiveResultSets=True;TrustServerCertificate=True;";
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(conn, sql => sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName))
            .Options;
        return new AppDbContext(opts);
    }

    [Fact]
    [Trait("Category", "ModelAndSchema")]
    public void AppDbContext_UsesSqlServer_And_HasNoPendingModelChanges()
    {
        using var db = CreateDesignTimeSqlServerContext();
        Assert.Equal("Microsoft.EntityFrameworkCore.SqlServer", db.Database.ProviderName);

        var migrationsAssembly = db.GetService<IMigrationsAssembly>();
        Assert.NotEmpty(migrationsAssembly.Migrations);
        Assert.NotNull(migrationsAssembly.ModelSnapshot);

        var designModel = db.GetService<IDesignTimeModel>().Model;
        var modelDiffer = db.GetService<IMigrationsModelDiffer>();
        var snapshotModel = db.GetService<IModelRuntimeInitializer>().Initialize(migrationsAssembly.ModelSnapshot.Model);

        var diffs = modelDiffer.GetDifferences(
            snapshotModel.GetRelationalModel(),
            designModel.GetRelationalModel());

        Assert.Empty(diffs);
    }

    [Fact]
    [Trait("Category", "ModelAndSchema")]
    public void EntityConfigurations_Enforce_Precision_Indexes_And_SafeCascadePaths()
    {
        using var db = CreateDesignTimeSqlServerContext();
        var model = db.Model;

        // 1. All 16 tables registered
        var entityTables = model.GetEntityTypes().Select(e => e.GetTableName()).ToHashSet();
        foreach (var table in SqliteMigrationEngine.OrderedTables)
        {
            Assert.Contains(table, entityTables);
        }

        // 2. Decimal precision (10,2)
        var docFee = model.FindEntityType(typeof(Doctor))!.FindProperty(nameof(Doctor.ConsultationFeeJod))!;
        Assert.Equal(10, docFee.GetPrecision());
        Assert.Equal(2, docFee.GetScale());

        var trPrice = model.FindEntityType(typeof(ClinicTreatment))!.FindProperty(nameof(ClinicTreatment.PriceJod))!;
        Assert.Equal(10, trPrice.GetPrecision());
        Assert.Equal(2, trPrice.GetScale());

        // 3. Multiple cascade path prevention on SQL Server
        var apptEntity = model.FindEntityType(typeof(Appointment))!;
        var apptFks = apptEntity.GetForeignKeys().ToList();
        Assert.All(apptFks, fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));

        var webhookEntity = model.FindEntityType(typeof(WebhookDeliveryLog))!;
        var webhookClinicFk = webhookEntity.GetForeignKeys().First(fk => fk.PrincipalEntityType.ClrType == typeof(Clinic));
        Assert.Equal(DeleteBehavior.Restrict, webhookClinicFk.DeleteBehavior);

        var reviewEntity = model.FindEntityType(typeof(ClinicReview))!;
        var reviewDocFk = reviewEntity.GetForeignKeys().First(fk => fk.PrincipalEntityType.ClrType == typeof(Doctor));
        Assert.Equal(DeleteBehavior.NoAction, reviewDocFk.DeleteBehavior);

        // 4. Key performance indexes present on Appointments
        var apptIndexNames = apptEntity.GetIndexes().Select(i => i.GetDatabaseName()).ToHashSet();
        Assert.Contains("UX_Appointments_BookingReference", apptIndexNames);
        Assert.Contains("IX_Appointments_DoctorId_Date_StartTime", apptIndexNames);
        Assert.Contains("IX_Appointments_ClinicId_Date_StartTime", apptIndexNames);
        Assert.Contains("IX_Appointments_ClinicId_Status_Date", apptIndexNames);
        Assert.Contains("IX_Appointments_PatientPhone_Date", apptIndexNames);
        Assert.Contains("IX_Appointments_CreatedAt", apptIndexNames);
    }

    [Fact]
    [Trait("Category", "MigratorDryRun")]
    public void Migrator_ValueConverter_Handles_DateOnly_TimeSpan_Decimal_Bool_And_Nulls()
    {
        var dateObj = SqliteMigrationEngine.ConvertSqliteValue(
            "2026-12-10",
            new SqliteMigrationEngine.ColumnSpec("AppointmentDate", SqliteMigrationEngine.ColumnKind.Date, false));
        Assert.Equal(new DateTime(2026, 12, 10), dateObj);

        var timeObj = SqliteMigrationEngine.ConvertSqliteValue(
            "09:30:00",
            new SqliteMigrationEngine.ColumnSpec("StartTime", SqliteMigrationEngine.ColumnKind.Time, false));
        Assert.Equal(new TimeSpan(9, 30, 0), timeObj);

        var decObj = SqliteMigrationEngine.ConvertSqliteValue(
            "25.50",
            new SqliteMigrationEngine.ColumnSpec("PriceJod", SqliteMigrationEngine.ColumnKind.Decimal, true));
        Assert.Equal(25.50m, decObj);

        var nullObj = SqliteMigrationEngine.ConvertSqliteValue(
            DBNull.Value,
            new SqliteMigrationEngine.ColumnSpec("Comment", SqliteMigrationEngine.ColumnKind.String, true));
        Assert.Null(nullObj);

        var boolTrue = SqliteMigrationEngine.ConvertSqliteValue(
            1L,
            new SqliteMigrationEngine.ColumnSpec("IsActive", SqliteMigrationEngine.ColumnKind.Bool, false));
        Assert.Equal(true, boolTrue);
    }

    [Fact]
    [Trait("Category", "MigratorDryRun")]
    public async Task Migrator_DryRun_On_Original_Sqlite_Succeeds_Without_Orphans_Or_Modifications()
    {
        var apiRoot = FindApiRoot();
        var sqlitePath = Path.Combine(apiRoot, "mawaidi_clinics.db");
        Assert.True(File.Exists(sqlitePath), $"Expected SQLite DB at {sqlitePath}");

        var sizeBefore = new FileInfo(sqlitePath).Length;

        var engine = new SqliteMigrationEngine();
        var report = await engine.RunAsync(sqlitePath, MigrationMode.DryRun, null);

        Assert.True(report.Success, string.Join(" | ", report.Messages));
        Assert.Equal(0, report.OrphanCount);
        Assert.Equal(0, report.DuplicateKeyCount);
        Assert.Equal(16, report.Tables.Count);

        Assert.True(report.Tables.First(t => t.TableName == "CityAreas").SourceRows > 0);
        Assert.True(report.Tables.First(t => t.TableName == "Clinics").SourceRows > 0);
        Assert.True(report.Tables.First(t => t.TableName == "Doctors").SourceRows > 0);
        Assert.True(report.Tables.First(t => t.TableName == "Appointments").SourceRows > 0);

        Assert.Equal(sizeBefore, new FileInfo(sqlitePath).Length);
    }

    [Fact]
    [Trait("Category", "SqlServerIntegration")]
    public async Task SqlServer_Migrate_Seed_Crud_Booking_And_Idempotent_SqliteTransfer_Work_EndToEnd()
    {
        var connStr = Environment.GetEnvironmentVariable("MAWAIDI_TEST_SQLSERVER_CONNECTION")
            ?? "Server=.\\SQLEXPRESS;Database=MawaidiDB_Test;Trusted_Connection=True;MultipleActiveResultSets=True;TrustServerCertificate=True;";

        await using var db = CreateDesignTimeSqlServerContext(connStr);

        var canConnect = false;
        string? connError = null;
        try
        {
            canConnect = await db.Database.CanConnectAsync();
            if (!canConnect)
            {
                await db.Database.MigrateAsync();
                canConnect = true;
            }
        }
        catch (Exception ex)
        {
            connError = ex.Message;
        }

        Assert.True(canConnect, $"Live SQL Server is required for SqlServerIntegration test but failed to connect: {connError}");

        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();

        // Migrate real SQLite dataset into MawaidiDB_Test and verify idempotency
        var apiRoot = FindApiRoot();
        var sqlitePath = Path.Combine(apiRoot, "mawaidi_clinics.db");
        var engine = new SqliteMigrationEngine();

        var exec1 = await engine.RunAsync(sqlitePath, MigrationMode.Execute, connStr);
        Assert.True(exec1.Success, string.Join(" | ", exec1.Messages));
        Assert.Equal(0, exec1.OrphanCount);

        var exec2 = await engine.RunAsync(sqlitePath, MigrationMode.Execute, connStr);
        Assert.True(exec2.Success);
        Assert.All(exec2.Tables, t => Assert.Equal(0, t.InsertedRows));

        // CRUD & Appointment Booking verification against real SQL Server
        var clinicCount = await db.Clinics.CountAsync();
        Assert.True(clinicCount > 0);

        var doctor = await db.Doctors
            .Include(d => d.Clinic)
            .Include(d => d.Schedules)
            .FirstAsync(d => d.IsActive && d.Clinic != null && d.Clinic.IsActive);
        var slotService = new SlotEngineService(db);
        var targetDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3));
        while (targetDate.DayOfWeek == DayOfWeek.Friday || targetDate.DayOfWeek == DayOfWeek.Saturday)
            targetDate = targetDate.AddDays(1);

        var slots = await slotService.GetSlotsForDoctorAsync(doctor.Id, targetDate);
        Assert.NotEmpty(slots);

        var firstAvailable = slots.First(s => s.IsAvailable);
        var startTs = TimeSpan.Parse(firstAvailable.StartTime);

        var appt = new Appointment
        {
            BookingReference = $"MWD-TEST-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            ClinicId = doctor.ClinicId,
            DoctorId = doctor.Id,
            PatientName = "اختبار SQL Server",
            PatientPhone = "0790009988",
            VisitType = VisitType.NewVisit,
            AppointmentDate = targetDate,
            StartTime = startTs,
            EndTime = startTs.Add(TimeSpan.FromMinutes(Math.Max(10, doctor.SlotDurationMinutes))),
            Status = AppointmentStatus.Confirmed
        };
        db.Appointments.Add(appt);
        await db.SaveChangesAsync();

        var loaded = await db.Appointments
            .AsNoTracking()
            .Include(a => a.Clinic)
            .Include(a => a.Doctor)
            .FirstOrDefaultAsync(a => a.BookingReference == appt.BookingReference);
        Assert.NotNull(loaded);
        Assert.Equal("اختبار SQL Server", loaded!.PatientName);
    }
}
