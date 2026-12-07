using MawaidiClinics.Migrator;

var mode = MigrationMode.DryRun;
string? sqlitePath = null;
string? sqlServerConn = Environment.GetEnvironmentVariable("MAWAIDI_SQLSERVER_CONNECTION");
string? reportPath = null;

for (var i = 0; i < args.Length; i++)
{
    var arg = args[i];
    if (arg.Equals("--execute", StringComparison.OrdinalIgnoreCase))
        mode = MigrationMode.Execute;
    else if (arg.Equals("--dry-run", StringComparison.OrdinalIgnoreCase))
        mode = MigrationMode.DryRun;
    else if (arg.Equals("--mode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
        mode = args[++i].Equals("execute", StringComparison.OrdinalIgnoreCase) ? MigrationMode.Execute : MigrationMode.DryRun;
    else if (arg.Equals("--sqlite", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
        sqlitePath = args[++i];
    else if (arg.Equals("--sqlserver", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
        sqlServerConn = args[++i];
    else if (arg.Equals("--report", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
        reportPath = args[++i];
}

sqlitePath ??= SqliteMigrationEngine.DiscoverDefaultSqlitePath(Directory.GetCurrentDirectory());
if (string.IsNullOrWhiteSpace(sqlitePath))
{
    Console.Error.WriteLine("ERROR: Could not locate SQLite database `mawaidi_clinics.db`. Pass `--sqlite <path>`.");
    return 1;
}

Console.WriteLine($"Mawaidi SQLite -> SQL Server Migrator");
Console.WriteLine($"Mode       : {mode}");
Console.WriteLine($"SQLite DB  : {sqlitePath}");
Console.WriteLine($"SQL Server : {(string.IsNullOrWhiteSpace(sqlServerConn) ? "<not provided>" : "<configured>")}");
Console.WriteLine();

var engine = new SqliteMigrationEngine();
MigrationReport report;
try
{
    report = await engine.RunAsync(sqlitePath, mode, sqlServerConn);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"MIGRATION FAILED: {ex.Message}");
    return 1;
}

Console.WriteLine(report.ToMarkdown());

if (!string.IsNullOrWhiteSpace(reportPath))
{
    await File.WriteAllTextAsync(reportPath, report.ToMarkdown());
    Console.WriteLine($"Report written to: {reportPath}");
}

return report.Success ? 0 : 2;
