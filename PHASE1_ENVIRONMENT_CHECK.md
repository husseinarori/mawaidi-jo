# PHASE 1 ENVIRONMENT CHECK — Mawaidi (مواعيدي الأردن)

**Checked At:** 2026-12-07 01:06 (+03:00)  
**Host OS:** Windows 10/11 (`IsAdmin: False` — non-elevated user session)

---

## 1. Runtime & Tooling Inventory

| Tool / Service | Status | Observed Details |
| :--- | :--- | :--- |
| **.NET SDK** | Installed | `8.0.428`, `10.0.404` (`C:\Program Files\dotnet\sdk`) |
| **EF Core CLI (`dotnet-ef`)** | Installed | Global tool `8.0.11` |
| **Flutter / Dart** | Installed | Flutter `3.24.5` (`C:\flutter`), Dart `3.5.4` |
| **Docker / Docker Compose** | **Missing** | `where.exe docker` not found; `C:\Program Files\Docker\Docker\Docker Desktop.exe` = `False`; `%LOCALAPPDATA%\Docker` = `False` |
| **Microsoft SQL Server (Native)** | **Missing** | `Get-Service *SQL*` returned 0 services; `C:\Program Files\Microsoft SQL Server` = `False` |
| **SQL Server LocalDB** | **Missing** | `where.exe sqllocaldb` not found; `HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server Local DB\Installed Versions` absent |
| **`sqlcmd` CLI** | **Missing** | `where.exe sqlcmd` not found |
| **Network Port `1433` (SQL Server)** | **Closed** | `netstat -ano | findstr ":1433"` returned no listeners |
| **Network Port `5190` (API)** | **Closed** | `netstat -ano | findstr ":5190"` returned no listeners (safe, no stale process conflict) |
| **Disk Space** | Available | `C:\` = `12.01 GB` free, `D:\` = `140.88 GB` free |

---

## 2. Configuration & Backup Verification

- **`docker-compose.yml`:** Verified present at repo root (`mcr.microsoft.com/mssql/server:2022-latest`, `ACCEPT_EULA: "Y"`, `MSSQL_PID: "Developer"`, persistent volume `mawaidi_mssql_data:/var/opt/mssql`, `${MSSQL_SA_PASSWORD}` from gitignored `.env`, port `1433:1433`, SQL healthcheck).
- **`.env.example`:** Verified present at repo root with placeholder variables and no hardcoded production secrets.
- **Original SQLite DB (`MawaidiClinics.Api/mawaidi_clinics.db`):** Present (`233,472` bytes), `PRAGMA integrity_check` = `ok`, `16` tables, `27` appointments. Untouched.
- **Pre-Migration Backup (`MawaidiClinics.Api/backups/mawaidi_clinics_pre_sqlserver_backup.db`):** Present (`233,472` bytes), `PRAGMA integrity_check` = `ok`. Untouched.
- **Additional Finalize-Phase Backup (`MawaidiClinics.Api/backups/mawaidi_clinics_finalize_backup.db`):** Created independently via SQLite online backup API (`233,472` bytes), `PRAGMA integrity_check` = `ok`.

---

## 3. Environment Readiness Conclusion

- All **.NET / EF Core / Migrator / Test / Flutter** project files are healthy and ready.
- **Blocker Identified (`Stage B`):** No SQL Server engine (Docker Desktop, SQL Server Express/Developer, or LocalDB) exists on the host, and installing SQL Server or Docker Desktop requires Windows Administrator elevation (`IsAdmin: False`). Therefore, live `MawaidiDB` creation, `dotnet ef database update`, live `--execute` data transfer, and `SqlServerIntegration` tests are **BLOCKED** until SQL Server or Docker is installed/started with administrator rights.
