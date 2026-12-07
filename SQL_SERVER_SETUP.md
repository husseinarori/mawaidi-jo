# SQL Server Setup Guide (`MawaidiDB`)

This document explains how to run **MawaidiClinics.Api** against **Microsoft SQL Server** (`MawaidiDB`) across **Development**, **Testing**, and **Production**.

---

## 1. Prerequisites

Install **one** of the following SQL Server runtimes on your machine:

1. **Docker Desktop (Recommended for cross-platform & isolated local dev):**
   Uses the included [`docker-compose.yml`](docker-compose.yml) at repository root (`mcr.microsoft.com/mssql/server:2022-latest`).
2. **SQL Server Express / Developer Edition (Windows Native):**
   ```powershell
   winget install Microsoft.SQLServer.2022.Developer
   # or Express:
   winget install Microsoft.SQLServer.2022.Express
   ```
3. **SQL Server LocalDB** (installed alongside Visual Studio 2022 Data Storage workload or SQL Server Express Custom Installer).

Also verify the EF Core CLI tool (`8.0.11`) is available:

```powershell
dotnet tool install --global dotnet-ef --version 8.0.11
```

---

## 2. Option A: Start SQL Server via Docker Compose

1. Copy `.env.example` to `.env` and set a strong `MSSQL_SA_PASSWORD`:
   ```powershell
   copy .env.example .env
   ```
2. Start the SQL Server container:
   ```powershell
   docker compose up -d sqlserver
   docker compose ps
   ```
   Wait until `mawaidi-sqlserver` reports `healthy` on port `1433`.

---

## 3. Configure Connection String & Secrets (Never Commit to Git)

### Development (User Secrets — Recommended)

`MawaidiClinics.Api` has `<UserSecretsId>mawaidi-clinics-api-2026</UserSecretsId>` configured. Run inside `MawaidiClinics.Api`:

```powershell
cd MawaidiClinics.Api

dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost,1433;Database=MawaidiDB;User Id=sa;Password=<YOUR_STRONG_PASSWORD>;TrustServerCertificate=True;MultipleActiveResultSets=True;"
dotnet user-secrets set "Jwt:Key" "<YOUR_RANDOM_32_CHAR_JWT_SECRET>"
dotnet user-secrets set "AdminApiKey" "<YOUR_ADMIN_API_KEY>"
dotnet user-secrets set "SuperAdmin:Username" "admin"
dotnet user-secrets set "SuperAdmin:Password" "<YOUR_SUPERADMIN_PASSWORD>"
```

If using Windows LocalDB with Integrated Security (`Trusted_Connection=True`), `appsettings.Development.json` (gitignored) can contain:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=(localdb)\\MSSQLLocalDB;Database=MawaidiDB;Trusted_Connection=True;MultipleActiveResultSets=True;TrustServerCertificate=True;"
  },
  "Database": {
    "AutoMigrateOnStartup": true,
    "SeedOnStartup": true
  }
}
```

### Testing (`MawaidiDB_Test`)

`appsettings.Testing.json` targets a **separate** `MawaidiDB_Test` database. You can also override it for integration tests via:

```powershell
$env:MAWAIDI_TEST_SQLSERVER_CONNECTION = "Server=localhost,1433;Database=MawaidiDB_Test;User Id=sa;Password=<YOUR_STRONG_PASSWORD>;TrustServerCertificate=True;MultipleActiveResultSets=True;"
```

### Production (Environment Variables / Secret Manager)

Set environment variables on the host (never edit `appsettings.Production.json` with credentials):

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Production"
$env:ConnectionStrings__DefaultConnection = "Server=<PROD_SQL_HOST>,1433;Database=MawaidiDB;User Id=<APP_USER>;Password=<SECRET>;Encrypt=True;TrustServerCertificate=False;MultipleActiveResultSets=True;"
$env:Jwt__Key = "<PROD_JWT_KEY_MIN_32_CHARS>"
$env:AdminApiKey = "<PROD_ADMIN_KEY>"
$env:SuperAdmin__Username = "<PROD_ADMIN_USER>"
$env:SuperAdmin__Password = "<PROD_ADMIN_PASS>"
```

Notice `Database:AutoMigrateOnStartup` and `Database:SeedOnStartup` default to `false` in `Production`.

---

## 4. Apply EF Core Migrations to `MawaidiDB`

```powershell
cd C:\Users\haror\OneDrive\Desktop\Mawaidi

# Verify migrations
dotnet ef migrations list --project MawaidiClinics.Api

# Create / update MawaidiDB schema
dotnet ef database update --project MawaidiClinics.Api
```

An idempotent T-SQL script is also pre-generated at `MawaidiClinics.Api/Migrations/InitialSqlServer.sql` for DBA review.

---

## 5. Verify Database Health

Start the API and probe the SQL Server connectivity endpoint:

```powershell
cd MawaidiClinics.Api
dotnet run --urls http://localhost:5190
```

Then check:
`GET http://localhost:5190/api/v1/health/db` -> expects `200 OK` with `"provider": "Microsoft.EntityFrameworkCore.SqlServer"` and `"database": "MawaidiDB"`.
