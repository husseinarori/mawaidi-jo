IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [BlockedPatients] (
        [Id] int NOT NULL IDENTITY,
        [PatientPhone] nvarchar(20) NOT NULL,
        [ReasonAr] nvarchar(300) NULL,
        [BlockedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_BlockedPatients] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [CityAreas] (
        [Id] int NOT NULL IDENTITY,
        [GovernorateAr] nvarchar(100) NOT NULL,
        [AreaAr] nvarchar(100) NOT NULL,
        CONSTRAINT [PK_CityAreas] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [PatientAccounts] (
        [Id] int NOT NULL IDENTITY,
        [FullName] nvarchar(150) NOT NULL,
        [Phone] nvarchar(20) NOT NULL,
        [Email] nvarchar(180) NULL,
        [PasswordHash] nvarchar(200) NOT NULL,
        [PreferredLanguage] nvarchar(10) NOT NULL DEFAULT N'ar',
        [NotificationsEnabled] bit NOT NULL DEFAULT CAST(1 AS bit),
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [PK_PatientAccounts] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [PatientNotifications] (
        [Id] int NOT NULL IDENTITY,
        [PatientPhone] nvarchar(20) NOT NULL,
        [AppointmentId] int NULL,
        [Type] nvarchar(60) NOT NULL,
        [TitleAr] nvarchar(200) NOT NULL,
        [TitleEn] nvarchar(200) NOT NULL,
        [BodyAr] nvarchar(600) NOT NULL,
        [BodyEn] nvarchar(600) NOT NULL,
        [BookingReference] nvarchar(40) NULL,
        [IsRead] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_PatientNotifications] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [Specialties] (
        [Id] int NOT NULL IDENTITY,
        [NameAr] nvarchar(120) NOT NULL,
        [NameEn] nvarchar(120) NOT NULL,
        [IconName] nvarchar(60) NOT NULL DEFAULT N'medical_services',
        CONSTRAINT [PK_Specialties] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [Clinics] (
        [Id] int NOT NULL IDENTITY,
        [ClinicCode] nvarchar(50) NOT NULL,
        [PasswordHash] nvarchar(200) NOT NULL,
        [AutoApproveBookings] bit NOT NULL DEFAULT CAST(1 AS bit),
        [MaxPatientsPerHour] int NOT NULL DEFAULT 4,
        [NameAr] nvarchar(200) NOT NULL,
        [NameEn] nvarchar(200) NOT NULL DEFAULT N'',
        [BioAr] nvarchar(1000) NOT NULL DEFAULT N'',
        [CityAreaId] int NOT NULL,
        [AddressAr] nvarchar(300) NOT NULL,
        [GoogleMapsUrl] nvarchar(500) NULL,
        [Phone] nvarchar(30) NOT NULL,
        [Rating] float NOT NULL DEFAULT 4.7999999999999998E0,
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        [ApiKey] nvarchar(120) NOT NULL,
        [WebhookUrl] nvarchar(500) NULL,
        [WebhookSecret] nvarchar(128) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Clinics] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Clinics_CityAreas_CityAreaId] FOREIGN KEY ([CityAreaId]) REFERENCES [CityAreas] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [ClinicTreatments] (
        [Id] int NOT NULL IDENTITY,
        [ClinicId] int NOT NULL,
        [NameAr] nvarchar(150) NOT NULL,
        [NameEn] nvarchar(150) NULL,
        [CategoryAr] nvarchar(120) NULL,
        [CategoryEn] nvarchar(120) NULL,
        [DescriptionAr] nvarchar(600) NULL,
        [DescriptionEn] nvarchar(600) NULL,
        [PriceJod] decimal(10,2) NULL,
        [DurationMinutes] int NULL,
        [IsAvailable] bit NOT NULL DEFAULT CAST(1 AS bit),
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ClinicTreatments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ClinicTreatments_Clinics_ClinicId] FOREIGN KEY ([ClinicId]) REFERENCES [Clinics] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [ClinicUsers] (
        [Id] int NOT NULL IDENTITY,
        [ClinicId] int NOT NULL,
        [FullName] nvarchar(150) NOT NULL,
        [UsernameOrEmail] nvarchar(150) NOT NULL,
        [PasswordHash] nvarchar(200) NOT NULL,
        [Role] nvarchar(30) NOT NULL DEFAULT N'Receptionist',
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ClinicUsers] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ClinicUsers_Clinics_ClinicId] FOREIGN KEY ([ClinicId]) REFERENCES [Clinics] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [Doctors] (
        [Id] int NOT NULL IDENTITY,
        [ClinicId] int NOT NULL,
        [SpecialtyId] int NOT NULL,
        [FullNameAr] nvarchar(150) NOT NULL,
        [TitleAr] nvarchar(150) NOT NULL DEFAULT N'',
        [ConsultationFeeJod] decimal(10,2) NOT NULL,
        [SlotDurationMinutes] int NOT NULL DEFAULT 30,
        [ExternalClinicDoctorId] nvarchar(100) NULL,
        [BioAr] nvarchar(1000) NULL,
        [ExperienceYears] int NULL,
        [PhotoUrl] nvarchar(500) NULL,
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        CONSTRAINT [PK_Doctors] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Doctors_Clinics_ClinicId] FOREIGN KEY ([ClinicId]) REFERENCES [Clinics] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Doctors_Specialties_SpecialtyId] FOREIGN KEY ([SpecialtyId]) REFERENCES [Specialties] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [PatientFavorites] (
        [Id] int NOT NULL IDENTITY,
        [PatientPhone] nvarchar(20) NOT NULL,
        [ClinicId] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_PatientFavorites] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PatientFavorites_Clinics_ClinicId] FOREIGN KEY ([ClinicId]) REFERENCES [Clinics] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [Appointments] (
        [Id] int NOT NULL IDENTITY,
        [BookingReference] nvarchar(40) NOT NULL,
        [ClinicId] int NOT NULL,
        [DoctorId] int NOT NULL,
        [PatientName] nvarchar(150) NOT NULL,
        [PatientPhone] nvarchar(20) NOT NULL,
        [VisitType] int NOT NULL,
        [PatientNotes] nvarchar(500) NULL,
        [ClinicDecisionNote] nvarchar(400) NULL,
        [ProposedDate] date NULL,
        [ProposedStartTime] time NULL,
        [AppointmentDate] date NOT NULL,
        [StartTime] time NOT NULL,
        [EndTime] time NOT NULL,
        [Status] int NOT NULL,
        [ExternalClinicAppointmentId] nvarchar(100) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [PK_Appointments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Appointments_Clinics_ClinicId] FOREIGN KEY ([ClinicId]) REFERENCES [Clinics] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Appointments_Doctors_DoctorId] FOREIGN KEY ([DoctorId]) REFERENCES [Doctors] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [ClinicReviews] (
        [Id] int NOT NULL IDENTITY,
        [ClinicId] int NOT NULL,
        [DoctorId] int NULL,
        [PatientAccountId] int NULL,
        [ReviewerName] nvarchar(150) NOT NULL,
        [PatientPhone] nvarchar(20) NOT NULL,
        [Rating] int NOT NULL,
        [Comment] nvarchar(1000) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [PK_ClinicReviews] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ClinicReviews_Clinics_ClinicId] FOREIGN KEY ([ClinicId]) REFERENCES [Clinics] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_ClinicReviews_Doctors_DoctorId] FOREIGN KEY ([DoctorId]) REFERENCES [Doctors] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [DoctorSchedules] (
        [Id] int NOT NULL IDENTITY,
        [DoctorId] int NOT NULL,
        [DayOfWeek] int NOT NULL,
        [StartTime] time NOT NULL,
        [EndTime] time NOT NULL,
        [BreakStart] time NULL,
        [BreakEnd] time NULL,
        [IsWorkingDay] bit NOT NULL DEFAULT CAST(1 AS bit),
        CONSTRAINT [PK_DoctorSchedules] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DoctorSchedules_Doctors_DoctorId] FOREIGN KEY ([DoctorId]) REFERENCES [Doctors] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [DoctorTimeOffs] (
        [Id] int NOT NULL IDENTITY,
        [DoctorId] int NOT NULL,
        [Date] date NOT NULL,
        [StartTime] time NULL,
        [EndTime] time NULL,
        [ReasonAr] nvarchar(250) NULL,
        CONSTRAINT [PK_DoctorTimeOffs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DoctorTimeOffs_Doctors_DoctorId] FOREIGN KEY ([DoctorId]) REFERENCES [Doctors] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [AppointmentStatusHistories] (
        [Id] int NOT NULL IDENTITY,
        [AppointmentId] int NOT NULL,
        [PreviousStatus] int NOT NULL,
        [NewStatus] int NOT NULL,
        [ChangedBy] nvarchar(120) NOT NULL,
        [ChangedAt] datetime2 NOT NULL,
        [Reason] nvarchar(300) NULL,
        [Notes] nvarchar(600) NULL,
        CONSTRAINT [PK_AppointmentStatusHistories] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AppointmentStatusHistories_Appointments_AppointmentId] FOREIGN KEY ([AppointmentId]) REFERENCES [Appointments] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE TABLE [WebhookDeliveryLogs] (
        [Id] int NOT NULL IDENTITY,
        [ClinicId] int NOT NULL,
        [AppointmentId] int NOT NULL,
        [EventType] nvarchar(80) NOT NULL,
        [PayloadJson] nvarchar(max) NOT NULL,
        [ResponseStatusCode] int NULL,
        [ResponseBody] nvarchar(1000) NULL,
        [IsSuccess] bit NOT NULL,
        [AttemptCount] int NOT NULL,
        [SentAt] datetime2 NOT NULL,
        CONSTRAINT [PK_WebhookDeliveryLogs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_WebhookDeliveryLogs_Appointments_AppointmentId] FOREIGN KEY ([AppointmentId]) REFERENCES [Appointments] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_WebhookDeliveryLogs_Clinics_ClinicId] FOREIGN KEY ([ClinicId]) REFERENCES [Clinics] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_Appointments_ClinicId_Date_StartTime] ON [Appointments] ([ClinicId], [AppointmentDate], [StartTime]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_Appointments_ClinicId_Status_Date] ON [Appointments] ([ClinicId], [Status], [AppointmentDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_Appointments_CreatedAt] ON [Appointments] ([CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_Appointments_DoctorId_Date_StartTime] ON [Appointments] ([DoctorId], [AppointmentDate], [StartTime]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_Appointments_PatientPhone_Date] ON [Appointments] ([PatientPhone], [AppointmentDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Appointments_BookingReference] ON [Appointments] ([BookingReference]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_AppointmentStatusHistories_AppointmentId_ChangedAt] ON [AppointmentStatusHistories] ([AppointmentId], [ChangedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE UNIQUE INDEX [UX_BlockedPatients_PatientPhone] ON [BlockedPatients] ([PatientPhone]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE UNIQUE INDEX [UX_CityAreas_GovernorateAr_AreaAr] ON [CityAreas] ([GovernorateAr], [AreaAr]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_ClinicReviews_Clinic_Doctor_Phone] ON [ClinicReviews] ([ClinicId], [DoctorId], [PatientPhone]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_ClinicReviews_ClinicId_CreatedAt] ON [ClinicReviews] ([ClinicId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_ClinicReviews_DoctorId_CreatedAt] ON [ClinicReviews] ([DoctorId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Clinics_ApiKey] ON [Clinics] ([ApiKey]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_Clinics_CityAreaId_IsActive] ON [Clinics] ([CityAreaId], [IsActive]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Clinics_ClinicCode] ON [Clinics] ([ClinicCode]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_Clinics_IsActive_Rating] ON [Clinics] ([IsActive], [Rating]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_ClinicTreatments_ClinicId_IsAvailable] ON [ClinicTreatments] ([ClinicId], [IsAvailable]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_ClinicUsers_ClinicId_IsActive] ON [ClinicUsers] ([ClinicId], [IsActive]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE UNIQUE INDEX [UX_ClinicUsers_UsernameOrEmail] ON [ClinicUsers] ([UsernameOrEmail]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_Doctors_ClinicId_IsActive] ON [Doctors] ([ClinicId], [IsActive]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_Doctors_SpecialtyId_IsActive] ON [Doctors] ([SpecialtyId], [IsActive]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE UNIQUE INDEX [UX_DoctorSchedules_DoctorId_DayOfWeek] ON [DoctorSchedules] ([DoctorId], [DayOfWeek]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_DoctorTimeOffs_DoctorId_Date] ON [DoctorTimeOffs] ([DoctorId], [Date]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE UNIQUE INDEX [UX_PatientAccounts_Phone] ON [PatientAccounts] ([Phone]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_PatientFavorites_ClinicId] ON [PatientFavorites] ([ClinicId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE UNIQUE INDEX [UX_PatientFavorites_PatientPhone_ClinicId] ON [PatientFavorites] ([PatientPhone], [ClinicId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_PatientNotifications_AppointmentId] ON [PatientNotifications] ([AppointmentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_PatientNotifications_Phone_IsRead_CreatedAt] ON [PatientNotifications] ([PatientPhone], [IsRead], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_WebhookDeliveryLogs_AppointmentId] ON [WebhookDeliveryLogs] ([AppointmentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_WebhookDeliveryLogs_ClinicId_SentAt] ON [WebhookDeliveryLogs] ([ClinicId], [SentAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    CREATE INDEX [IX_WebhookDeliveryLogs_IsSuccess_SentAt] ON [WebhookDeliveryLogs] ([IsSuccess], [SentAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206214338_InitialSqlServer'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206214338_InitialSqlServer', N'8.0.11');
END;
GO

COMMIT;
GO

