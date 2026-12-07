# Development Setup Guide — Mawaidi (مواعيدي الأردن)

## 1. Repository Projects

- **`Mawaidi.sln`**: Root .NET 8 solution containing:
  - `MawaidiClinics.Api` — ASP.NET Core 8 REST API + Static Admin/Clinic Portals (`wwwroot/`)
  - `MawaidiClinics.Migrator` — SQLite -> SQL Server data migration & audit CLI (`--dry-run` / `--execute`)
  - `MawaidiClinics.Tests` — xUnit schema, migrator, and SQL Server integration tests
- **`mawaidi_mobile_app/`**: Flutter `3.24.5` mobile & web client (`http://localhost:5190/api/v1`)

---

## 2. Environment Separation

| Environment | Config File | Database Target | AutoMigrate / Seed |
| :--- | :--- | :--- | :--- |
| **Development** | `appsettings.Development.json` + `dotnet user-secrets` | `MawaidiDB` | `true` / `true` |
| **Testing** | `appsettings.Testing.json` / `MAWAIDI_TEST_SQLSERVER_CONNECTION` | `MawaidiDB_Test` | `true` / `true` |
| **Production** | Environment Variables / Secret Manager + `appsettings.Production.json` | Production `MawaidiDB` | `false` / `false` |

All local `.env`, `appsettings.Development.json`, `appsettings.Testing.json`, `appsettings.Production.json`, `backups/`, and `*.db` files are excluded from Git via `.gitignore`.

---

## 3. Running Backend & Tests

```powershell
cd C:\Users\haror\OneDrive\Desktop\Mawaidi

# 1. Start SQL Server (Docker or LocalDB / Express) — see SQL_SERVER_SETUP.md

# 2. Restore & Build
dotnet restore Mawaidi.sln
dotnet build Mawaidi.sln --no-restore

# 3. Apply EF Core Migrations & Migrate existing SQLite data
dotnet ef database update --project MawaidiClinics.Api
dotnet run --project MawaidiClinics.Migrator -- --dry-run
dotnet run --project MawaidiClinics.Migrator -- --execute --sqlserver "<ConnectionString>"

# 4. Run Backend Tests
dotnet test MawaidiClinics.Tests\MawaidiClinics.Tests.csproj --no-build

# 5. Start API
dotnet run --project MawaidiClinics.Api --urls http://localhost:5190
```

---

## 4. Running Flutter Client

```powershell
cd C:\Users\haror\OneDrive\Desktop\Mawaidi\mawaidi_mobile_app
flutter pub get
flutter analyze
flutter test
flutter run -d chrome
```
