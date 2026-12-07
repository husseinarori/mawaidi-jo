# Database Schema Reference — `MawaidiDB` (Microsoft SQL Server)

**EF Core Migration:** `20261206214338_InitialSqlServer`  
**DDL Script:** `MawaidiClinics.Api/Migrations/InitialSqlServer.sql`  
**Configurations:** `MawaidiClinics.Api/Data/Configurations/`

---

## 1. Tables, Types & Constraints

| Table | Key Columns & SQL Server Types | Foreign Keys & Delete Behavior | Indexes |
| :--- | :--- | :--- | :--- |
| `CityAreas` | `Id` (`int IDENTITY`), `GovernorateAr` (`nvarchar(100)`), `AreaAr` (`nvarchar(100)`) | Referenced by `Clinics` | `PK_CityAreas`, `UX_CityAreas_GovernorateAr_AreaAr` (Unique) |
| `Specialties` | `Id` (`int IDENTITY`), `NameAr` (`nvarchar(120)`), `NameEn` (`nvarchar(120)`), `IconName` (`nvarchar(60)`) | Referenced by `Doctors` | `PK_Specialties` |
| `Clinics` | `Id` (`int IDENTITY`), `ClinicCode` (`nvarchar(50)`), `PasswordHash` (`nvarchar(200)`), `AutoApproveBookings` (`bit`), `MaxPatientsPerHour` (`int`), `NameAr`/`NameEn` (`nvarchar(200)`), `BioAr` (`nvarchar(1000)`), `AddressAr` (`nvarchar(300)`), `GoogleMapsUrl` (`nvarchar(500)`), `Phone` (`nvarchar(30)`), `Rating` (`float`), `IsActive` (`bit`), `ApiKey` (`nvarchar(120)`), `WebhookUrl` (`nvarchar(500)`), `WebhookSecret` (`nvarchar(128)`), `CreatedAt` (`datetime2`) | `CityAreaId -> CityAreas.Id` (`Restrict`) | `UX(ClinicCode)`, `UX(ApiKey)`, `IX_Clinics_CityAreaId_IsActive`, `IX_Clinics_IsActive_Rating` |
| `ClinicUsers` | `Id` (`int IDENTITY`), `ClinicId`, `FullName` (`nvarchar(150)`), `UsernameOrEmail` (`nvarchar(150)`), `PasswordHash` (`nvarchar(200)`), `Role` (`nvarchar(30)`), `IsActive` (`bit`), `CreatedAt` (`datetime2`) | `ClinicId -> Clinics.Id` (`Cascade`) | `UX_ClinicUsers_UsernameOrEmail`, `IX_ClinicUsers_ClinicId_IsActive` |
| `Doctors` | `Id` (`int IDENTITY`), `ClinicId`, `SpecialtyId`, `FullNameAr` (`nvarchar(150)`), `TitleAr` (`nvarchar(150)`), `ConsultationFeeJod` (`decimal(10,2)`), `SlotDurationMinutes` (`int`), `ExternalClinicDoctorId` (`nvarchar(100)`), `BioAr` (`nvarchar(1000)`), `ExperienceYears` (`int?`), `PhotoUrl` (`nvarchar(500)`), `IsActive` (`bit`) | `ClinicId -> Clinics.Id` (`Cascade`), `SpecialtyId -> Specialties.Id` (`Restrict`) | `IX_Doctors_ClinicId_IsActive`, `IX_Doctors_SpecialtyId_IsActive` |
| `DoctorSchedules` | `Id` (`int IDENTITY`), `DoctorId`, `DayOfWeek` (`int`), `StartTime`/`EndTime`/`BreakStart`/`BreakEnd` (`time`), `IsWorkingDay` (`bit`) | `DoctorId -> Doctors.Id` (`Cascade`) | `UX_DoctorSchedules_DoctorId_DayOfWeek` (Unique) |
| `DoctorTimeOffs` | `Id` (`int IDENTITY`), `DoctorId`, `Date` (`date`), `StartTime`/`EndTime` (`time`), `ReasonAr` (`nvarchar(250)`) | `DoctorId -> Doctors.Id` (`Cascade`) | `IX_DoctorTimeOffs_DoctorId_Date` |
| `Appointments` | `Id` (`int IDENTITY`), `BookingReference` (`nvarchar(40)`), `ClinicId`, `DoctorId`, `PatientName` (`nvarchar(150)`), `PatientPhone` (`nvarchar(20)`), `VisitType` (`int`), `PatientNotes` (`nvarchar(500)`), `ClinicDecisionNote` (`nvarchar(400)`), `ProposedDate`/`AppointmentDate` (`date`), `ProposedStartTime`/`StartTime`/`EndTime` (`time`), `Status` (`int`), `ExternalClinicAppointmentId` (`nvarchar(100)`), `CreatedAt`/`UpdatedAt` (`datetime2`) | `ClinicId -> Clinics.Id` (`Restrict`), `DoctorId -> Doctors.Id` (`Restrict`) | `UX_Appointments_BookingReference`, `IX_Appointments_DoctorId_Date_StartTime`, `IX_Appointments_ClinicId_Date_StartTime`, `IX_Appointments_ClinicId_Status_Date`, `IX_Appointments_PatientPhone_Date`, `IX_Appointments_CreatedAt` |
| `AppointmentStatusHistories` | `Id` (`int IDENTITY`), `AppointmentId`, `PreviousStatus` (`int`), `NewStatus` (`int`), `ChangedBy` (`nvarchar(120)`), `ChangedAt` (`datetime2`), `Reason` (`nvarchar(300)`), `Notes` (`nvarchar(600)`) | `AppointmentId -> Appointments.Id` (`Cascade`) | `IX_AppointmentStatusHistories_AppointmentId_ChangedAt` |
| `BlockedPatients` | `Id` (`int IDENTITY`), `PatientPhone` (`nvarchar(20)`), `ReasonAr` (`nvarchar(300)`), `BlockedAtUtc` (`datetime2`) | None | `UX_BlockedPatients_PatientPhone` |
| `WebhookDeliveryLogs` | `Id` (`int IDENTITY`), `ClinicId`, `AppointmentId`, `EventType` (`nvarchar(80)`), `PayloadJson` (`nvarchar(max)`), `ResponseStatusCode` (`int?`), `ResponseBody` (`nvarchar(1000)`), `IsSuccess` (`bit`), `AttemptCount` (`int`), `SentAt` (`datetime2`) | `ClinicId -> Clinics.Id` (`Restrict`), `AppointmentId -> Appointments.Id` (`Cascade`) | `IX_WebhookDeliveryLogs_ClinicId_SentAt`, `IX_WebhookDeliveryLogs_IsSuccess_SentAt`, `IX_WebhookDeliveryLogs_AppointmentId` |
| `PatientAccounts` | `Id` (`int IDENTITY`), `FullName` (`nvarchar(150)`), `Phone` (`nvarchar(20)`), `Email` (`nvarchar(180)`), `PasswordHash` (`nvarchar(200)`), `PreferredLanguage` (`nvarchar(10)`), `NotificationsEnabled` (`bit`), `CreatedAt`/`UpdatedAt` (`datetime2`) | None | `UX_PatientAccounts_Phone` |
| `PatientFavorites` | `Id` (`int IDENTITY`), `PatientPhone` (`nvarchar(20)`), `ClinicId`, `CreatedAt` (`datetime2`) | `ClinicId -> Clinics.Id` (`Cascade`) | `UX_PatientFavorites_PatientPhone_ClinicId` |
| `PatientNotifications` | `Id` (`int IDENTITY`), `PatientPhone` (`nvarchar(20)`), `AppointmentId` (`int?`), `Type` (`nvarchar(60)`), `TitleAr`/`TitleEn` (`nvarchar(200)`), `BodyAr`/`BodyEn` (`nvarchar(600)`), `BookingReference` (`nvarchar(40)`), `IsRead` (`bit`), `CreatedAt` (`datetime2`) | Loose reference (`AppointmentId`) | `IX_PatientNotifications_Phone_IsRead_CreatedAt`, `IX_PatientNotifications_AppointmentId` |
| `ClinicReviews` | `Id` (`int IDENTITY`), `ClinicId`, `DoctorId` (`int?`), `PatientAccountId` (`int?`), `ReviewerName` (`nvarchar(150)`), `PatientPhone` (`nvarchar(20)`), `Rating` (`int`), `Comment` (`nvarchar(1000)`), `CreatedAt`/`UpdatedAt` (`datetime2`) | `ClinicId -> Clinics.Id` (`Cascade`), `DoctorId -> Doctors.Id` (`NoAction`) | `IX_ClinicReviews_ClinicId_CreatedAt`, `IX_ClinicReviews_DoctorId_CreatedAt`, `IX_ClinicReviews_Clinic_Doctor_Phone` |
| `ClinicTreatments` | `Id` (`int IDENTITY`), `ClinicId`, `NameAr`/`NameEn` (`nvarchar(150)`), `CategoryAr`/`CategoryEn` (`nvarchar(120)`), `DescriptionAr`/`DescriptionEn` (`nvarchar(600)`), `PriceJod` (`decimal(10,2)`), `DurationMinutes` (`int?`), `IsAvailable` (`bit`), `CreatedAt` (`datetime2`) | `ClinicId -> Clinics.Id` (`Cascade`) | `IX_ClinicTreatments_ClinicId_IsAvailable` |

---

## 2. Cascade Safety Design (SQL Server Msg 1785 Prevention)

To avoid multiple cascade paths on SQL Server:
- `Clinics -> Appointments` and `Doctors -> Appointments` use `DeleteBehavior.Restrict`.
- `Clinics -> WebhookDeliveryLogs` uses `DeleteBehavior.Restrict` (keeping `Appointments -> WebhookDeliveryLogs` as `Cascade`).
- `Doctors -> ClinicReviews` uses `DeleteBehavior.NoAction` (keeping `Clinics -> ClinicReviews` as `Cascade`).
