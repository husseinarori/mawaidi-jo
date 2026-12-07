# Mawaidi — Jordan Timezone (`Asia/Amman`) Policy

## 1. Policy Overview

Mawaidi operates exclusively for clinics in Jordan under **`Asia/Amman`** (Windows ID: `Jordan Standard Time`, IANA ID: `Asia/Amman`).

### Storage vs. Presentation Rules

| Data Category | Storage Format | Interpretation |
|---|---|---|
| Audit / System Timestamps (`CreatedAt`, `UpdatedAt`, `ChangedAt`, `SentAt`, `BlockedAtUtc`) | SQL Server `datetime2` in **UTC** | Always stored as UTC; serialized via `UtcDateTimeJsonConverter` with explicit ISO-8601 `Z` suffix; formatted in portals with `timeZone: "Asia/Amman"`. |
| Clinic Schedule & Slot Windows (`DoctorSchedule.StartTime`, `DoctorTimeOff.Date`, `Appointment.AppointmentDate`, `StartTime`, `EndTime`) | SQL Server `date` and `time` | Clinic **Jordan wall-clock time** (`Asia/Amman`). Never offset-shifted or interpreted as UTC. |

---

## 2. Backend Implementation (`IJordanTimeProvider` / `JordanTimeService`)

Located at `MawaidiClinics.Api/Services/JordanTimeService.cs` and registered as a Singleton:
- Resolves `"Asia/Amman"` / `"Jordan Standard Time"` via `TimeZoneInfo.FindSystemTimeZoneById` without silent fixed `+3` arithmetic fallbacks.
- Provides `UtcNow`, `JordanNow`, `JordanToday`, `JordanTimeOfDay`, `ToJordanLocal(DateTime)`, `ToUtcFromJordan(DateOnly, TimeSpan)`, and `IsPastSlot(...)`.
- Used consistently across `SlotEngineService`, `BookingLifecycleService`, `BookingTransactionService`, `PatientBookingController`, `ClinicPortalController`, and `PatientAuthAndPortalController`.

---

## 3. Portal Frontend Consistency

- `MawaidiClinics.Api/wwwroot/js/mawaidi-ui.js` (`formatDateTimeIso`) normalizes ISO UTC strings and renders with `timeZone: "Asia/Amman"`.
- `MawaidiClinics.Api/wwwroot/js/clinic-portal-app.js` (`formatLocalIso`) and `MawaidiClinics.Api/wwwroot/super-admin.html` (`formatJordanIsoDate`) derive default calendar dates using `Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Amman" })` instead of host-browser local midnight or UTC `.toISOString().slice(0, 10)`.
