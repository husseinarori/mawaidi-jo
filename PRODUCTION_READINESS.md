# Production Readiness Checklist — Mawaidi (مواعيدي الأردن)

## 1. Completed & Verified in Environment

- **Database Engine:** Microsoft SQL Server (`MawaidiDB`), all 4 EF Core migrations applied cleanly (`InitialSqlServer`, `Phase2BookingConcurrencyAndLifecycle`, `Phase3SecurityAuthRbacAndAudit`, `Phase4OutboxAndNotificationProviders`).
- **Concurrency & Data Integrity:** SQL Server `sp_getapplock` hierarchies, `RowVersion` optimistic concurrency, `X-Idempotency-Key` filtered unique index, atomic `OutboxMessages` claiming (`ROWLOCK, READPAST` + `sp_getapplock`).
- **Authentication & Authorization:** BCrypt (cost `12`), account lockout (`5` failures / `15` minutes), short-lived JWTs with live `OnTokenValidated` session/account revocation checks, SHA-256 Refresh Tokens with reuse-detection family compromise, `SuperAdminAccounts`, legacy `X-Admin-Key` removed, Multi-Tenant EF Core Global Query Filters.
- **Timezone:** Centralized `IJordanTimeProvider` (`Asia/Amman`) across scheduling, dashboards, and appointment reminders.
- **Clients:** Single-flight refresh rotation in Flutter (`ApiClient` + `FlutterSecureStorage`), Clinic Portal (`portalFetch`), and Super Admin (`apiFetch`), plus Web Release bundle compiled (`flutter build web --release`).

---

## 2. External Requirements Before Production Cutover

1. **Secrets & Configuration Management:**
   - Supply production `ConnectionStrings__DefaultConnection`, `Jwt__Key` (`>= 32` chars random), and `Cors__AllowedOrigins` via Azure Key Vault / Environment Variables / Managed Identity (never in `appsettings.json` or Git).
   - Configure strong credentials / password rotation for seeded `SuperAdminAccounts` (`MustChangePassword` recommended for initial login).
2. **External Notification Provider Credentials (Optional Channels Currently Disabled):**
   - **FCM:** Set `Notifications:Fcm:Enabled=true`, `ProjectId`, `AccessToken` / service-account token supplier, and persist patient device push tokens in a device-registration table if push delivery is desired.
   - **SMS:** Set `Notifications:Sms:Enabled=true`, `Endpoint`, `ApiKey`, `SenderId` to a contracted Jordanian/regional SMS gateway.
   - **WhatsApp Business API:** Set `Notifications:Whatsapp:Enabled=true`, `PhoneNumberId`, `AccessToken`, `TemplateName` and obtain Meta approved Arabic/English templates.
   - **SMTP Email:** Set `Notifications:Email:Enabled=true`, `SmtpHost`, `SmtpPort`, `Username`, `Password`, `FromAddress`.
3. **Android Release Build Toolchain:**
   - Install Android SDK + Android Studio (`ANDROID_HOME`) on the CI/build agent before running `flutter build apk --release --dart-define=API_BASE_URL=https://<api-domain>/api/v1` and code-signing the release APK/AAB.
4. **HTTPS / Reverse Proxy & Rate Limiting:**
   - Terminate TLS 1.2/1.3 at IIS/Nginx/Azure App Service/YARP with `ForwardedHeadersOptions` enabled if behind a reverse proxy so `RemoteIpAddress` rate-limit partitioning tracks real client IPs.
5. **SQL Server Backups & Maintenance:**
   - Schedule automated full/differential SQL Server backups of `MawaidiDB`, monitor `GET /api/v1/admin/outbox` for `failedCount` / `oldestPendingAgeSeconds`, and periodically archive aged `Processed` Outbox and `AuditLogs` rows.
