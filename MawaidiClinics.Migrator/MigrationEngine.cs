using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace MawaidiClinics.Migrator;

public enum MigrationMode
{
    DryRun,
    Execute
}

public sealed record TableMigrationSummary(
    string TableName,
    int SourceRows,
    int AlreadyInTarget,
    int InsertedRows,
    int TargetRowsAfter,
    List<string> Warnings
);

public sealed record MigrationReport(
    MigrationMode Mode,
    string SqlitePath,
    string? TargetDatabase,
    DateTime ExecutedAtUtc,
    bool Success,
    int OrphanCount,
    int DuplicateKeyCount,
    List<TableMigrationSummary> Tables,
    List<string> Messages
)
{
    public string ToMarkdown()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# SQLite -> SQL Server Migration Report ({Mode})");
        sb.AppendLine();
        sb.AppendLine($"- **Executed At (UTC):** `{ExecutedAtUtc:yyyy-MM-dd HH:mm:ss}Z`");
        sb.AppendLine($"- **Mode:** `{Mode}`");
        sb.AppendLine($"- **SQLite Source:** `{SqlitePath}`");
        if (!string.IsNullOrWhiteSpace(TargetDatabase))
            sb.AppendLine($"- **Target SQL Server Database:** `{TargetDatabase}`");
        sb.AppendLine($"- **Status:** `{(Success ? "SUCCESS" : "FAILED / BLOCKED")}`");
        sb.AppendLine($"- **Referential Integrity Orphans Found:** `{OrphanCount}`");
        sb.AppendLine($"- **Unique Key Collisions Found:** `{DuplicateKeyCount}`");
        sb.AppendLine();
        sb.AppendLine("## Table Summary");
        sb.AppendLine();
        sb.AppendLine("| Table | Source Rows | Existing in Target | Inserted | Target Total After | Warnings |");
        sb.AppendLine("| :--- | ---: | ---: | ---: | ---: | :--- |");
        foreach (var t in Tables)
        {
            var warnText = t.Warnings.Count == 0 ? "None" : string.Join("; ", t.Warnings);
            sb.AppendLine($"| `{t.TableName}` | {t.SourceRows} | {t.AlreadyInTarget} | {t.InsertedRows} | {t.TargetRowsAfter} | {warnText} |");
        }
        if (Messages.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Diagnostics & Execution Notes");
            foreach (var m in Messages)
                sb.AppendLine($"- {m}");
        }
        return sb.ToString();
    }
}

public sealed class SqliteMigrationEngine
{
    public static readonly string[] OrderedTables =
    {
        "CityAreas",
        "Specialties",
        "Clinics",
        "ClinicUsers",
        "Doctors",
        "DoctorSchedules",
        "DoctorTimeOffs",
        "Appointments",
        "AppointmentStatusHistories",
        "BlockedPatients",
        "WebhookDeliveryLogs",
        "PatientAccounts",
        "PatientFavorites",
        "PatientNotifications",
        "ClinicReviews",
        "ClinicTreatments"
    };

    private static readonly Dictionary<string, ColumnSpec[]> TableSpecs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CityAreas"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("GovernorateAr", ColumnKind.String),
            Col("AreaAr", ColumnKind.String)
        },
        ["Specialties"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("NameAr", ColumnKind.String),
            Col("NameEn", ColumnKind.String),
            Col("IconName", ColumnKind.String)
        },
        ["Clinics"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("ClinicCode", ColumnKind.String),
            Col("PasswordHash", ColumnKind.String),
            Col("AutoApproveBookings", ColumnKind.Bool),
            Col("MaxPatientsPerHour", ColumnKind.Int),
            Col("NameAr", ColumnKind.String),
            Col("NameEn", ColumnKind.String),
            Col("BioAr", ColumnKind.String),
            Col("CityAreaId", ColumnKind.Int),
            Col("AddressAr", ColumnKind.String),
            Col("GoogleMapsUrl", ColumnKind.String, nullable: true),
            Col("Phone", ColumnKind.String),
            Col("Rating", ColumnKind.Double),
            Col("IsActive", ColumnKind.Bool),
            Col("ApiKey", ColumnKind.String),
            Col("WebhookUrl", ColumnKind.String, nullable: true),
            Col("WebhookSecret", ColumnKind.String),
            Col("CreatedAt", ColumnKind.DateTime)
        },
        ["ClinicUsers"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("ClinicId", ColumnKind.Int),
            Col("FullName", ColumnKind.String),
            Col("UsernameOrEmail", ColumnKind.String),
            Col("PasswordHash", ColumnKind.String),
            Col("Role", ColumnKind.String),
            Col("IsActive", ColumnKind.Bool),
            Col("CreatedAt", ColumnKind.DateTime)
        },
        ["Doctors"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("ClinicId", ColumnKind.Int),
            Col("SpecialtyId", ColumnKind.Int),
            Col("FullNameAr", ColumnKind.String),
            Col("TitleAr", ColumnKind.String),
            Col("ConsultationFeeJod", ColumnKind.Decimal),
            Col("SlotDurationMinutes", ColumnKind.Int),
            Col("ExternalClinicDoctorId", ColumnKind.String, nullable: true),
            Col("BioAr", ColumnKind.String, nullable: true),
            Col("ExperienceYears", ColumnKind.Int, nullable: true),
            Col("PhotoUrl", ColumnKind.String, nullable: true),
            Col("IsActive", ColumnKind.Bool)
        },
        ["DoctorSchedules"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("DoctorId", ColumnKind.Int),
            Col("DayOfWeek", ColumnKind.Int),
            Col("StartTime", ColumnKind.Time),
            Col("EndTime", ColumnKind.Time),
            Col("BreakStart", ColumnKind.Time, nullable: true),
            Col("BreakEnd", ColumnKind.Time, nullable: true),
            Col("IsWorkingDay", ColumnKind.Bool)
        },
        ["DoctorTimeOffs"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("DoctorId", ColumnKind.Int),
            Col("Date", ColumnKind.Date),
            Col("StartTime", ColumnKind.Time, nullable: true),
            Col("EndTime", ColumnKind.Time, nullable: true),
            Col("ReasonAr", ColumnKind.String, nullable: true)
        },
        ["Appointments"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("BookingReference", ColumnKind.String),
            Col("ClinicId", ColumnKind.Int),
            Col("DoctorId", ColumnKind.Int),
            Col("PatientName", ColumnKind.String),
            Col("PatientPhone", ColumnKind.String),
            Col("VisitType", ColumnKind.Int),
            Col("PatientNotes", ColumnKind.String, nullable: true),
            Col("ClinicDecisionNote", ColumnKind.String, nullable: true),
            Col("ProposedDate", ColumnKind.Date, nullable: true),
            Col("ProposedStartTime", ColumnKind.Time, nullable: true),
            Col("AppointmentDate", ColumnKind.Date),
            Col("StartTime", ColumnKind.Time),
            Col("EndTime", ColumnKind.Time),
            Col("Status", ColumnKind.Int),
            Col("ExternalClinicAppointmentId", ColumnKind.String, nullable: true),
            Col("CreatedAt", ColumnKind.DateTime),
            Col("UpdatedAt", ColumnKind.DateTime, nullable: true)
        },
        ["AppointmentStatusHistories"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("AppointmentId", ColumnKind.Int),
            Col("PreviousStatus", ColumnKind.Int),
            Col("NewStatus", ColumnKind.Int),
            Col("ChangedBy", ColumnKind.String),
            Col("ChangedAt", ColumnKind.DateTime),
            Col("Reason", ColumnKind.String, nullable: true),
            Col("Notes", ColumnKind.String, nullable: true)
        },
        ["BlockedPatients"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("PatientPhone", ColumnKind.String),
            Col("ReasonAr", ColumnKind.String, nullable: true),
            Col("BlockedAtUtc", ColumnKind.DateTime)
        },
        ["WebhookDeliveryLogs"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("ClinicId", ColumnKind.Int),
            Col("AppointmentId", ColumnKind.Int),
            Col("EventType", ColumnKind.String),
            Col("PayloadJson", ColumnKind.String),
            Col("ResponseStatusCode", ColumnKind.Int, nullable: true),
            Col("ResponseBody", ColumnKind.String, nullable: true),
            Col("IsSuccess", ColumnKind.Bool),
            Col("AttemptCount", ColumnKind.Int),
            Col("SentAt", ColumnKind.DateTime)
        },
        ["PatientAccounts"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("FullName", ColumnKind.String),
            Col("Phone", ColumnKind.String),
            Col("Email", ColumnKind.String, nullable: true),
            Col("PasswordHash", ColumnKind.String),
            Col("PreferredLanguage", ColumnKind.String),
            Col("NotificationsEnabled", ColumnKind.Bool),
            Col("CreatedAt", ColumnKind.DateTime),
            Col("UpdatedAt", ColumnKind.DateTime, nullable: true)
        },
        ["PatientFavorites"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("PatientPhone", ColumnKind.String),
            Col("ClinicId", ColumnKind.Int),
            Col("CreatedAt", ColumnKind.DateTime)
        },
        ["PatientNotifications"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("PatientPhone", ColumnKind.String),
            Col("AppointmentId", ColumnKind.Int, nullable: true),
            Col("Type", ColumnKind.String),
            Col("TitleAr", ColumnKind.String),
            Col("TitleEn", ColumnKind.String),
            Col("BodyAr", ColumnKind.String),
            Col("BodyEn", ColumnKind.String),
            Col("BookingReference", ColumnKind.String, nullable: true),
            Col("IsRead", ColumnKind.Bool),
            Col("CreatedAt", ColumnKind.DateTime)
        },
        ["ClinicReviews"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("ClinicId", ColumnKind.Int),
            Col("DoctorId", ColumnKind.Int, nullable: true),
            Col("PatientAccountId", ColumnKind.Int, nullable: true),
            Col("ReviewerName", ColumnKind.String),
            Col("PatientPhone", ColumnKind.String),
            Col("Rating", ColumnKind.Int),
            Col("Comment", ColumnKind.String, nullable: true),
            Col("CreatedAt", ColumnKind.DateTime),
            Col("UpdatedAt", ColumnKind.DateTime, nullable: true)
        },
        ["ClinicTreatments"] = new[]
        {
            Col("Id", ColumnKind.Int),
            Col("ClinicId", ColumnKind.Int),
            Col("NameAr", ColumnKind.String),
            Col("NameEn", ColumnKind.String, nullable: true),
            Col("CategoryAr", ColumnKind.String, nullable: true),
            Col("CategoryEn", ColumnKind.String, nullable: true),
            Col("DescriptionAr", ColumnKind.String, nullable: true),
            Col("DescriptionEn", ColumnKind.String, nullable: true),
            Col("PriceJod", ColumnKind.Decimal, nullable: true),
            Col("DurationMinutes", ColumnKind.Int, nullable: true),
            Col("IsAvailable", ColumnKind.Bool),
            Col("CreatedAt", ColumnKind.DateTime)
        }
    };

    public static string? DiscoverDefaultSqlitePath(string startDirectory)
    {
        var dir = new DirectoryInfo(startDirectory);
        for (var i = 0; i < 6 && dir != null; i++)
        {
            var direct = Path.Combine(dir.FullName, "mawaidi_clinics.db");
            if (File.Exists(direct) && new FileInfo(direct).Length > 0)
                return direct;

            var nested = Path.Combine(dir.FullName, "MawaidiClinics.Api", "mawaidi_clinics.db");
            if (File.Exists(nested) && new FileInfo(nested).Length > 0)
                return nested;

            dir = dir.Parent;
        }
        return null;
    }

    public async Task<MigrationReport> RunAsync(
        string sqlitePath,
        MigrationMode mode,
        string? sqlServerConnectionString,
        CancellationToken ct = default)
    {
        if (!File.Exists(sqlitePath))
            throw new FileNotFoundException($"SQLite database file not found: {sqlitePath}");

        var extracted = new Dictionary<string, List<Dictionary<string, object?>>>(StringComparer.OrdinalIgnoreCase);
        var messages = new List<string>();
        var summaries = new List<TableMigrationSummary>();

        var sqliteConnStr = new SqliteConnectionStringBuilder
        {
            DataSource = sqlitePath,
            Mode = SqliteOpenMode.ReadOnly
        }.ToString();

        await using (var sqlite = new SqliteConnection(sqliteConnStr))
        {
            await sqlite.OpenAsync(ct);

            foreach (var table in OrderedTables)
            {
                if (!await SqliteTableExistsAsync(sqlite, table, ct))
                {
                    extracted[table] = new List<Dictionary<string, object?>>();
                    messages.Add($"Source table `{table}` does not exist in SQLite file; treating as 0 rows.");
                    continue;
                }

                extracted[table] = await ReadSqliteTableAsync(sqlite, table, TableSpecs[table], ct);
            }
        }

        // Referential integrity & uniqueness audit
        var (orphanCount, duplicateCount, tableWarnings) = ValidateDataset(extracted, messages);

        if (mode == MigrationMode.DryRun)
        {
            string? targetDbName = null;
            var existingCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(sqlServerConnectionString))
            {
                try
                {
                    await using var sql = new SqlConnection(sqlServerConnectionString);
                    await sql.OpenAsync(ct);
                    targetDbName = sql.Database;
                    foreach (var table in OrderedTables)
                    {
                        existingCounts[table] = await GetSqlServerRowCountIfExistsAsync(sql, table, ct);
                    }
                    messages.Add($"Connected read-only to SQL Server target `{targetDbName}` for pre-flight check.");
                }
                catch (Exception ex)
                {
                    messages.Add($"Target SQL Server not reachable during Dry Run ({ex.Message}). Showing source audit only.");
                }
            }
            else
            {
                messages.Add("No SQL Server connection string supplied for Dry Run; ran full SQLite extraction, type conversion, and integrity verification only.");
            }

            foreach (var table in OrderedTables)
            {
                var srcRows = extracted[table].Count;
                var existing = existingCounts.GetValueOrDefault(table, 0);
                summaries.Add(new TableMigrationSummary(
                    TableName: table,
                    SourceRows: srcRows,
                    AlreadyInTarget: existing,
                    InsertedRows: 0,
                    TargetRowsAfter: existing,
                    Warnings: tableWarnings.GetValueOrDefault(table, new List<string>())
                ));
            }

            var ok = orphanCount == 0 && duplicateCount == 0;
            return new MigrationReport(
                Mode: MigrationMode.DryRun,
                SqlitePath: sqlitePath,
                TargetDatabase: targetDbName,
                ExecutedAtUtc: DateTime.UtcNow,
                Success: ok,
                OrphanCount: orphanCount,
                DuplicateKeyCount: duplicateCount,
                Tables: summaries,
                Messages: messages
            );
        }

        // Execute Mode
        if (string.IsNullOrWhiteSpace(sqlServerConnectionString))
        {
            throw new InvalidOperationException(
                "Execute mode requires a valid SQL Server connection string via `--sqlserver` or `MAWAIDI_SQLSERVER_CONNECTION`.");
        }

        if (orphanCount > 0 || duplicateCount > 0)
        {
            foreach (var table in OrderedTables)
            {
                summaries.Add(new TableMigrationSummary(
                    table,
                    extracted[table].Count,
                    0,
                    0,
                    0,
                    tableWarnings.GetValueOrDefault(table, new List<string>())));
            }
            messages.Add("Aborted Execute mode before modifying SQL Server because source integrity checks found orphans or duplicate keys.");
            return new MigrationReport(mode, sqlitePath, null, DateTime.UtcNow, false, orphanCount, duplicateCount, summaries, messages);
        }

        await using var targetSql = new SqlConnection(sqlServerConnectionString);
        await targetSql.OpenAsync(ct);
        var dbName = targetSql.Database;

        await using var tx = (SqlTransaction)await targetSql.BeginTransactionAsync(ct);
        try
        {
            foreach (var table in OrderedTables)
            {
                if (!await SqlServerTableExistsAsync(targetSql, tx, table, ct))
                    throw new InvalidOperationException($"Target SQL Server table `[dbo].[{table}]` does not exist. Run `dotnet ef database update` first.");

                var existingIds = await GetSqlServerIdsAsync(targetSql, tx, table, ct);
                var rowsToInsert = extracted[table]
                    .Where(r => !existingIds.Contains((int)r["Id"]!))
                    .ToList();

                var inserted = 0;
                if (rowsToInsert.Count > 0)
                {
                    await ExecuteNonQueryAsync(targetSql, tx, $"SET IDENTITY_INSERT [dbo].[{table}] ON;", ct);
                    try
                    {
                        var specs = TableSpecs[table];
                        foreach (var row in rowsToInsert)
                        {
                            await InsertRowAsync(targetSql, tx, table, specs, row, ct);
                            inserted++;
                        }
                    }
                    finally
                    {
                        await ExecuteNonQueryAsync(targetSql, tx, $"SET IDENTITY_INSERT [dbo].[{table}] OFF;", ct);
                    }
                }

                var afterCount = await GetSqlServerCountInTxAsync(targetSql, tx, table, ct);
                summaries.Add(new TableMigrationSummary(
                    TableName: table,
                    SourceRows: extracted[table].Count,
                    AlreadyInTarget: existingIds.Count,
                    InsertedRows: inserted,
                    TargetRowsAfter: afterCount,
                    Warnings: tableWarnings.GetValueOrDefault(table, new List<string>())
                ));
            }

            await tx.CommitAsync(ct);
            messages.Add($"Successfully migrated and committed all 16 tables to SQL Server database `{dbName}`.");
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            messages.Add($"Transaction rolled back due to error: {ex.Message}");
            return new MigrationReport(mode, sqlitePath, dbName, DateTime.UtcNow, false, orphanCount, duplicateCount, summaries, messages);
        }

        // Post-migration verification outside transaction
        var postOrphans = await VerifySqlServerPostMigrationOrphansAsync(targetSql, ct);
        messages.Add($"Post-migration SQL Server FK integrity check: {postOrphans} orphan rows detected.");

        return new MigrationReport(
            Mode: mode,
            SqlitePath: sqlitePath,
            TargetDatabase: dbName,
            ExecutedAtUtc: DateTime.UtcNow,
            Success: postOrphans == 0,
            OrphanCount: postOrphans,
            DuplicateKeyCount: duplicateCount,
            Tables: summaries,
            Messages: messages
        );
    }

    private static (int OrphanCount, int DuplicateCount, Dictionary<string, List<string>> Warnings) ValidateDataset(
        Dictionary<string, List<Dictionary<string, object?>>> data,
        List<string> messages)
    {
        var warnings = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        void Warn(string t, string msg)
        {
            if (!warnings.TryGetValue(t, out var list))
                warnings[t] = list = new List<string>();
            list.Add(msg);
            messages.Add($"[{t}] {msg}");
        }

        int orphans = 0;
        int dups = 0;

        HashSet<int> IdSet(string t) => data[t].Select(r => (int)r["Id"]!).ToHashSet();

        var cityAreaIds = IdSet("CityAreas");
        var specialtyIds = IdSet("Specialties");
        var clinicIds = IdSet("Clinics");
        var doctorIds = IdSet("Doctors");
        var apptIds = IdSet("Appointments");

        void CheckFk(string childTable, string fkCol, HashSet<int> parentIds, bool nullable = false)
        {
            foreach (var row in data[childTable])
            {
                var raw = row[fkCol];
                if (raw == null)
                {
                    if (!nullable)
                    {
                        orphans++;
                        Warn(childTable, $"Null non-nullable FK `{fkCol}` on Id={row["Id"]}");
                    }
                    continue;
                }
                if (!parentIds.Contains((int)raw))
                {
                    orphans++;
                    Warn(childTable, $"Orphan FK `{fkCol}={raw}` on Id={row["Id"]}");
                }
            }
        }

        CheckFk("Clinics", "CityAreaId", cityAreaIds);
        CheckFk("ClinicUsers", "ClinicId", clinicIds);
        CheckFk("Doctors", "ClinicId", clinicIds);
        CheckFk("Doctors", "SpecialtyId", specialtyIds);
        CheckFk("DoctorSchedules", "DoctorId", doctorIds);
        CheckFk("DoctorTimeOffs", "DoctorId", doctorIds);
        CheckFk("Appointments", "ClinicId", clinicIds);
        CheckFk("Appointments", "DoctorId", doctorIds);
        CheckFk("AppointmentStatusHistories", "AppointmentId", apptIds);
        CheckFk("WebhookDeliveryLogs", "ClinicId", clinicIds);
        CheckFk("WebhookDeliveryLogs", "AppointmentId", apptIds);
        CheckFk("PatientFavorites", "ClinicId", clinicIds);
        CheckFk("ClinicReviews", "ClinicId", clinicIds);
        CheckFk("ClinicReviews", "DoctorId", doctorIds, nullable: true);
        CheckFk("ClinicTreatments", "ClinicId", clinicIds);

        void CheckUnique(string table, Func<Dictionary<string, object?>, string> keySelector, string label)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in data[table])
            {
                var k = keySelector(row);
                if (!seen.Add(k))
                {
                    dups++;
                    Warn(table, $"Duplicate unique key `{label}` = `{k}`");
                }
            }
        }

        CheckUnique("Clinics", r => (string)r["ClinicCode"]!, "ClinicCode");
        CheckUnique("Clinics", r => (string)r["ApiKey"]!, "ApiKey");
        CheckUnique("ClinicUsers", r => (string)r["UsernameOrEmail"]!, "UsernameOrEmail");
        CheckUnique("Appointments", r => (string)r["BookingReference"]!, "BookingReference");
        CheckUnique("BlockedPatients", r => (string)r["PatientPhone"]!, "PatientPhone");
        CheckUnique("PatientAccounts", r => (string)r["Phone"]!, "Phone");
        CheckUnique("PatientFavorites", r => $"{r["PatientPhone"]}|{r["ClinicId"]}", "PatientPhone+ClinicId");
        CheckUnique("DoctorSchedules", r => $"{r["DoctorId"]}|{r["DayOfWeek"]}", "DoctorId+DayOfWeek");

        return (orphans, dups, warnings);
    }

    private static async Task<bool> SqliteTableExistsAsync(SqliteConnection conn, string table, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@name;";
        cmd.Parameters.AddWithValue("@name", table);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    private static async Task<List<Dictionary<string, object?>>> ReadSqliteTableAsync(
        SqliteConnection conn,
        string table,
        ColumnSpec[] specs,
        CancellationToken ct)
    {
        var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var pragma = conn.CreateCommand())
        {
            pragma.CommandText = $"PRAGMA table_info(\"{table}\");";
            await using var pr = await pragma.ExecuteReaderAsync(ct);
            while (await pr.ReadAsync(ct))
                cols.Add(pr.GetString(1));
        }

        var rows = new List<Dictionary<string, object?>>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT * FROM \"{table}\" ORDER BY Id;";
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var spec in specs)
            {
                if (!cols.Contains(spec.Name))
                {
                    dict[spec.Name] = null;
                    continue;
                }
                var ordinal = reader.GetOrdinal(spec.Name);
                var raw = await reader.IsDBNullAsync(ordinal, ct) ? null : reader.GetValue(ordinal);
                dict[spec.Name] = ConvertSqliteValue(raw, spec);
            }
            rows.Add(dict);
        }
        return rows;
    }

    public static object? ConvertSqliteValue(object? raw, ColumnSpec spec)
    {
        if (raw == null || raw == DBNull.Value)
        {
            if (spec.Nullable) return null;
            return spec.Kind switch
            {
                ColumnKind.String => string.Empty,
                ColumnKind.Int => 0,
                ColumnKind.Bool => false,
                ColumnKind.Double => 0.0,
                ColumnKind.Decimal => 0m,
                ColumnKind.DateTime => DateTime.UtcNow,
                ColumnKind.Date => new DateTime(2000, 1, 1),
                ColumnKind.Time => TimeSpan.Zero,
                _ => null
            };
        }

        return spec.Kind switch
        {
            ColumnKind.Int => Convert.ToInt32(raw, CultureInfo.InvariantCulture),
            ColumnKind.Bool => raw is bool b ? b : Convert.ToInt64(raw, CultureInfo.InvariantCulture) != 0,
            ColumnKind.Double => Convert.ToDouble(raw, CultureInfo.InvariantCulture),
            ColumnKind.Decimal => raw is decimal d ? d : decimal.Parse(Convert.ToString(raw, CultureInfo.InvariantCulture)!, CultureInfo.InvariantCulture),
            ColumnKind.String => Convert.ToString(raw, CultureInfo.InvariantCulture) ?? string.Empty,
            ColumnKind.DateTime => DateTime.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt)
                ? dt
                : DateTime.Parse(Convert.ToString(raw, CultureInfo.InvariantCulture)!, CultureInfo.InvariantCulture),
            ColumnKind.Date => DateOnly.Parse(Convert.ToString(raw, CultureInfo.InvariantCulture)!.Split('T', ' ')[0], CultureInfo.InvariantCulture).ToDateTime(TimeOnly.MinValue),
            ColumnKind.Time => TimeSpan.Parse(Convert.ToString(raw, CultureInfo.InvariantCulture)!, CultureInfo.InvariantCulture),
            _ => raw
        };
    }

    private static async Task<int> GetSqlServerRowCountIfExistsAsync(SqlConnection conn, string table, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT CASE WHEN OBJECT_ID(@obj, 'U') IS NOT NULL THEN 1 ELSE 0 END;";
        cmd.Parameters.AddWithValue("@obj", $"[dbo].[{table}]");
        if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 0)
            return 0;

        await using var cnt = conn.CreateCommand();
        cnt.CommandText = $"SELECT COUNT(*) FROM [dbo].[{table}];";
        return Convert.ToInt32(await cnt.ExecuteScalarAsync(ct));
    }

    private static async Task<bool> SqlServerTableExistsAsync(SqlConnection conn, SqlTransaction tx, string table, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT CASE WHEN OBJECT_ID(@obj, 'U') IS NOT NULL THEN 1 ELSE 0 END;";
        cmd.Parameters.AddWithValue("@obj", $"[dbo].[{table}]");
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    private static async Task<HashSet<int>> GetSqlServerIdsAsync(SqlConnection conn, SqlTransaction tx, string table, CancellationToken ct)
    {
        var ids = new HashSet<int>();
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"SELECT [Id] FROM [dbo].[{table}];";
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            ids.Add(reader.GetInt32(0));
        return ids;
    }

    private static async Task<int> GetSqlServerCountInTxAsync(SqlConnection conn, SqlTransaction tx, string table, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"SELECT COUNT(*) FROM [dbo].[{table}];";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    private static async Task ExecuteNonQueryAsync(SqlConnection conn, SqlTransaction tx, string sqlText, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sqlText;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertRowAsync(
        SqlConnection conn,
        SqlTransaction tx,
        string table,
        ColumnSpec[] specs,
        Dictionary<string, object?> row,
        CancellationToken ct)
    {
        var colList = string.Join(", ", specs.Select(s => $"[{s.Name}]"));
        var paramList = string.Join(", ", specs.Select(s => $"@{s.Name}"));

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"INSERT INTO [dbo].[{table}] ({colList}) VALUES ({paramList});";

        foreach (var spec in specs)
        {
            var val = row[spec.Name];
            var p = cmd.CreateParameter();
            p.ParameterName = $"@{spec.Name}";
            p.Value = val ?? DBNull.Value;
            if (spec.Kind == ColumnKind.Date) p.SqlDbType = SqlDbType.Date;
            else if (spec.Kind == ColumnKind.Time) p.SqlDbType = SqlDbType.Time;
            else if (spec.Kind == ColumnKind.DateTime) p.SqlDbType = SqlDbType.DateTime2;
            else if (spec.Kind == ColumnKind.Decimal)
            {
                p.SqlDbType = SqlDbType.Decimal;
                p.Precision = 10;
                p.Scale = 2;
            }
            cmd.Parameters.Add(p);
        }

        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<int> VerifySqlServerPostMigrationOrphansAsync(SqlConnection conn, CancellationToken ct)
    {
        const string sql = @"
            SELECT
                (SELECT COUNT(*) FROM [dbo].[Clinics] c LEFT JOIN [dbo].[CityAreas] a ON c.CityAreaId = a.Id WHERE a.Id IS NULL) +
                (SELECT COUNT(*) FROM [dbo].[ClinicUsers] u LEFT JOIN [dbo].[Clinics] c ON u.ClinicId = c.Id WHERE c.Id IS NULL) +
                (SELECT COUNT(*) FROM [dbo].[Doctors] d LEFT JOIN [dbo].[Clinics] c ON d.ClinicId = c.Id LEFT JOIN [dbo].[Specialties] s ON d.SpecialtyId = s.Id WHERE c.Id IS NULL OR s.Id IS NULL) +
                (SELECT COUNT(*) FROM [dbo].[DoctorSchedules] ds LEFT JOIN [dbo].[Doctors] d ON ds.DoctorId = d.Id WHERE d.Id IS NULL) +
                (SELECT COUNT(*) FROM [dbo].[DoctorTimeOffs] dto LEFT JOIN [dbo].[Doctors] d ON dto.DoctorId = d.Id WHERE d.Id IS NULL) +
                (SELECT COUNT(*) FROM [dbo].[Appointments] a LEFT JOIN [dbo].[Clinics] c ON a.ClinicId = c.Id LEFT JOIN [dbo].[Doctors] d ON a.DoctorId = d.Id WHERE c.Id IS NULL OR d.Id IS NULL) +
                (SELECT COUNT(*) FROM [dbo].[AppointmentStatusHistories] h LEFT JOIN [dbo].[Appointments] a ON h.AppointmentId = a.Id WHERE a.Id IS NULL) +
                (SELECT COUNT(*) FROM [dbo].[WebhookDeliveryLogs] w LEFT JOIN [dbo].[Clinics] c ON w.ClinicId = c.Id LEFT JOIN [dbo].[Appointments] a ON w.AppointmentId = a.Id WHERE c.Id IS NULL OR a.Id IS NULL) +
                (SELECT COUNT(*) FROM [dbo].[PatientFavorites] pf LEFT JOIN [dbo].[Clinics] c ON pf.ClinicId = c.Id WHERE c.Id IS NULL) +
                (SELECT COUNT(*) FROM [dbo].[ClinicReviews] cr LEFT JOIN [dbo].[Clinics] c ON cr.ClinicId = c.Id WHERE c.Id IS NULL) +
                (SELECT COUNT(*) FROM [dbo].[ClinicReviews] cr LEFT JOIN [dbo].[Doctors] d ON cr.DoctorId = d.Id WHERE cr.DoctorId IS NOT NULL AND d.Id IS NULL) +
                (SELECT COUNT(*) FROM [dbo].[ClinicTreatments] ct LEFT JOIN [dbo].[Clinics] c ON ct.ClinicId = c.Id WHERE c.Id IS NULL);";

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    private static ColumnSpec Col(string name, ColumnKind kind, bool nullable = false) => new(name, kind, nullable);

    public enum ColumnKind { Int, Bool, Double, Decimal, String, DateTime, Date, Time }
    public sealed record ColumnSpec(string Name, ColumnKind Kind, bool Nullable);
}
