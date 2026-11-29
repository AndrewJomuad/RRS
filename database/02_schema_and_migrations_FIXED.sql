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
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [Amenities] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(100) NOT NULL,
        [Icon] nvarchar(60) NOT NULL,
        [Category] nvarchar(60) NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_Amenities] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetRoles] (
        [Id] nvarchar(450) NOT NULL,
        [Description] nvarchar(300) NULL,
        [Name] nvarchar(256) NULL,
        [NormalizedName] nvarchar(256) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoles] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUsers] (
        [Id] nvarchar(450) NOT NULL,
        [FullName] nvarchar(200) NOT NULL,
        [Phone] nvarchar(40) NULL,
        [IsActive] bit NOT NULL,
        [IsStaff] bit NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [LastLoginUtc] datetime2 NULL,
        [DeactivatedUtc] datetime2 NULL,
        [DeactivationReason] nvarchar(max) NULL,
        [MustChangePassword] bit NOT NULL,
        [UserName] nvarchar(256) NULL,
        [NormalizedUserName] nvarchar(256) NULL,
        [Email] nvarchar(256) NULL,
        [NormalizedEmail] nvarchar(256) NULL,
        [EmailConfirmed] bit NOT NULL,
        [PasswordHash] nvarchar(max) NULL,
        [SecurityStamp] nvarchar(max) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        [PhoneNumber] nvarchar(max) NULL,
        [PhoneNumberConfirmed] bit NOT NULL,
        [TwoFactorEnabled] bit NOT NULL,
        [LockoutEnd] datetimeoffset NULL,
        [LockoutEnabled] bit NOT NULL,
        [AccessFailedCount] int NOT NULL,
        CONSTRAINT [PK_AspNetUsers] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [BackgroundJobRuns] (
        [Id] bigint NOT NULL IDENTITY,
        [JobName] nvarchar(80) NOT NULL,
        [StartedUtc] datetime2 NOT NULL,
        [CompletedUtc] datetime2 NULL,
        [Success] bit NOT NULL,
        [Message] nvarchar(1000) NULL,
        [ItemsProcessed] int NOT NULL,
        CONSTRAINT [PK_BackgroundJobRuns] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [IdempotencyKeys] (
        [Id] bigint NOT NULL IDENTITY,
        [Key] nvarchar(120) NOT NULL,
        [Scope] nvarchar(80) NOT NULL,
        [ResponseJson] nvarchar(max) NULL,
        [StatusCode] int NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [ExpiresUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_IdempotencyKeys] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [LoginHistories] (
        [Id] bigint NOT NULL IDENTITY,
        [UserId] nvarchar(max) NULL,
        [UserName] nvarchar(256) NOT NULL,
        [TimestampUtc] datetime2 NOT NULL,
        [Success] bit NOT NULL,
        [IpAddress] nvarchar(64) NULL,
        [UserAgent] nvarchar(400) NULL,
        [FailureReason] nvarchar(300) NULL,
        CONSTRAINT [PK_LoginHistories] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [NotificationLogs] (
        [Id] bigint NOT NULL IDENTITY,
        [Event] int NOT NULL,
        [Channel] int NOT NULL,
        [Recipient] nvarchar(256) NOT NULL,
        [Subject] nvarchar(300) NOT NULL,
        [Body] nvarchar(max) NOT NULL,
        [Status] int NOT NULL,
        [Attempts] int NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [NextAttemptUtc] datetime2 NULL,
        [SentUtc] datetime2 NULL,
        [LastError] nvarchar(1000) NULL,
        [ReservationId] int NULL,
        [AttachmentPath] nvarchar(400) NULL,
        CONSTRAINT [PK_NotificationLogs] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [NotificationTemplates] (
        [Id] int NOT NULL IDENTITY,
        [Event] int NOT NULL,
        [Channel] int NOT NULL,
        [Name] nvarchar(120) NOT NULL,
        [Subject] nvarchar(300) NOT NULL,
        [BodyHtml] nvarchar(max) NOT NULL,
        [BodyText] nvarchar(max) NOT NULL,
        [IsActive] bit NOT NULL,
        [UpdatedUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_NotificationTemplates] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [PaymentCallbacks] (
        [Id] bigint NOT NULL IDENTITY,
        [EventId] nvarchar(120) NOT NULL,
        [GatewayReference] nvarchar(120) NOT NULL,
        [Payload] nvarchar(max) NOT NULL,
        [Signature] nvarchar(400) NULL,
        [SignatureValid] bit NOT NULL,
        [Processed] bit NOT NULL,
        [ReceivedUtc] datetime2 NOT NULL,
        [ProcessedUtc] datetime2 NULL,
        [Result] nvarchar(300) NULL,
        CONSTRAINT [PK_PaymentCallbacks] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [ReconciliationRuns] (
        [Id] bigint NOT NULL IDENTITY,
        [BusinessDate] date NOT NULL,
        [RunUtc] datetime2 NOT NULL,
        [GatewayTotal] decimal(18,2) NOT NULL,
        [SystemTotal] decimal(18,2) NOT NULL,
        [Variance] decimal(18,2) NOT NULL,
        [TransactionCount] int NOT NULL,
        [MismatchCount] int NOT NULL,
        [Notes] nvarchar(1000) NULL,
        [RunByUserId] nvarchar(max) NULL,
        CONSTRAINT [PK_ReconciliationRuns] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [RoomTypes] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(120) NOT NULL,
        [Slug] nvarchar(140) NOT NULL,
        [ShortDescription] nvarchar(400) NOT NULL,
        [Description] nvarchar(4000) NOT NULL,
        [MaxAdults] int NOT NULL,
        [MaxChildren] int NOT NULL,
        [BedConfiguration] nvarchar(200) NOT NULL,
        [BaseRate] decimal(18,2) NOT NULL,
        [SizeSqm] int NOT NULL,
        [IsActive] bit NOT NULL,
        [SortOrder] int NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_RoomTypes] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_RoomType_Capacity] CHECK ([MaxAdults] >= 1 AND [MaxChildren] >= 0),
        CONSTRAINT [CK_RoomType_Rates] CHECK ([BaseRate] >= 0)
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [Settings] (
        [Id] int NOT NULL IDENTITY,
        [Key] nvarchar(120) NOT NULL,
        [Value] nvarchar(2000) NOT NULL,
        [Description] nvarchar(400) NULL,
        [Group] nvarchar(60) NOT NULL,
        [DataType] nvarchar(30) NOT NULL,
        [IsEditable] bit NOT NULL,
        [UpdatedUtc] datetime2 NOT NULL,
        [UpdatedByUserId] nvarchar(max) NULL,
        CONSTRAINT [PK_Settings] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetRoleClaims] (
        [Id] int NOT NULL IDENTITY,
        [RoleId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserClaims] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserLogins] (
        [LoginProvider] nvarchar(450) NOT NULL,
        [ProviderKey] nvarchar(450) NOT NULL,
        [ProviderDisplayName] nvarchar(max) NULL,
        [UserId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
        CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserRoles] (
        [UserId] nvarchar(450) NOT NULL,
        [RoleId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY ([UserId], [RoleId]),
        CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [AspNetUserTokens] (
        [UserId] nvarchar(450) NOT NULL,
        [LoginProvider] nvarchar(450) NOT NULL,
        [Name] nvarchar(450) NOT NULL,
        [Value] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
        CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [AuditLogs] (
        [Id] bigint NOT NULL IDENTITY,
        [UserId] nvarchar(450) NULL,
        [UserName] nvarchar(256) NOT NULL,
        [UserRole] nvarchar(60) NOT NULL,
        [Action] int NOT NULL,
        [Entity] nvarchar(80) NOT NULL,
        [EntityId] nvarchar(60) NULL,
        [TimestampUtc] datetime2 NOT NULL,
        [SourceIp] nvarchar(64) NULL,
        [OldValues] nvarchar(max) NULL,
        [NewValues] nvarchar(max) NULL,
        [Reason] nvarchar(500) NULL,
        [CorrelationId] nvarchar(60) NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AuditLogs_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE SET NULL
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [Guests] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [FirstName] nvarchar(100) NOT NULL,
        [LastName] nvarchar(100) NOT NULL,
        [Email] nvarchar(256) NOT NULL,
        [Phone] nvarchar(40) NOT NULL,
        [Country] nvarchar(100) NULL,
        [Address] nvarchar(300) NULL,
        [City] nvarchar(100) NULL,
        [PostalCode] nvarchar(30) NULL,
        [IdDocumentType] nvarchar(50) NULL,
        [IdDocumentNumber] nvarchar(80) NULL,
        [CreatedUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_Guests] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Guests_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [BlackoutDates] (
        [Id] int NOT NULL IDENTITY,
        [RoomTypeId] int NULL,
        [StartDate] date NOT NULL,
        [EndDate] date NOT NULL,
        [Reason] nvarchar(300) NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_BlackoutDates] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Blackout_Range] CHECK ([EndDate] >= [StartDate]),
        CONSTRAINT [FK_BlackoutDates_RoomTypes_RoomTypeId] FOREIGN KEY ([RoomTypeId]) REFERENCES [RoomTypes] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [RoomNightInventories] (
        [Id] bigint NOT NULL IDENTITY,
        [RoomTypeId] int NOT NULL,
        [Night] date NOT NULL,
        [Capacity] int NOT NULL,
        [Allocated] int NOT NULL,
        [UpdatedUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_RoomNightInventories] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Inventory_Counts] CHECK ([Allocated] >= 0 AND [Capacity] >= 0 AND [Allocated] <= [Capacity]),
        CONSTRAINT [FK_RoomNightInventories_RoomTypes_RoomTypeId] FOREIGN KEY ([RoomTypeId]) REFERENCES [RoomTypes] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [RoomPhotos] (
        [Id] int NOT NULL IDENTITY,
        [RoomTypeId] int NOT NULL,
        [Url] nvarchar(600) NOT NULL,
        [Caption] nvarchar(200) NULL,
        [IsPrimary] bit NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_RoomPhotos] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RoomPhotos_RoomTypes_RoomTypeId] FOREIGN KEY ([RoomTypeId]) REFERENCES [RoomTypes] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [Rooms] (
        [Id] int NOT NULL IDENTITY,
        [RoomNumber] nvarchar(20) NOT NULL,
        [RoomTypeId] int NOT NULL,
        [Floor] int NOT NULL,
        [Status] int NOT NULL,
        [IsActive] bit NOT NULL,
        [Notes] nvarchar(500) NULL,
        [CreatedUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_Rooms] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Rooms_RoomTypes_RoomTypeId] FOREIGN KEY ([RoomTypeId]) REFERENCES [RoomTypes] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [RoomTypeAmenities] (
        [RoomTypeId] int NOT NULL,
        [AmenityId] int NOT NULL,
        CONSTRAINT [PK_RoomTypeAmenities] PRIMARY KEY ([RoomTypeId], [AmenityId]),
        CONSTRAINT [FK_RoomTypeAmenities_Amenities_AmenityId] FOREIGN KEY ([AmenityId]) REFERENCES [Amenities] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_RoomTypeAmenities_RoomTypes_RoomTypeId] FOREIGN KEY ([RoomTypeId]) REFERENCES [RoomTypes] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [SeasonalRates] (
        [Id] int NOT NULL IDENTITY,
        [RoomTypeId] int NOT NULL,
        [Name] nvarchar(120) NOT NULL,
        [StartDate] date NOT NULL,
        [EndDate] date NOT NULL,
        [NightlyRate] decimal(18,2) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_SeasonalRates] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_SeasonalRate_Amount] CHECK ([NightlyRate] >= 0),
        CONSTRAINT [CK_SeasonalRate_Range] CHECK ([EndDate] >= [StartDate]),
        CONSTRAINT [FK_SeasonalRates_RoomTypes_RoomTypeId] FOREIGN KEY ([RoomTypeId]) REFERENCES [RoomTypes] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [Reservations] (
        [Id] int NOT NULL IDENTITY,
        [ConfirmationNumber] nvarchar(30) NOT NULL,
        [GuestId] int NULL,
        [GuestFirstName] nvarchar(100) NOT NULL,
        [GuestLastName] nvarchar(100) NOT NULL,
        [GuestEmail] nvarchar(256) NOT NULL,
        [GuestPhone] nvarchar(40) NOT NULL,
        [GuestCountry] nvarchar(100) NULL,
        [RoomTypeId] int NOT NULL,
        [AssignedRoomId] int NULL,
        [CheckInDate] date NOT NULL,
        [CheckOutDate] date NOT NULL,
        [Adults] int NOT NULL,
        [Children] int NOT NULL,
        [SpecialRequests] nvarchar(1000) NULL,
        [BookingSource] int NOT NULL,
        [Status] int NOT NULL,
        [PaymentStatus] int NOT NULL,
        [NightlyRateSnapshot] decimal(18,2) NOT NULL,
        [TaxRateSnapshot] decimal(18,2) NOT NULL,
        [ServiceChargeRateSnapshot] decimal(18,2) NOT NULL,
        [DepositRateSnapshot] decimal(18,2) NOT NULL,
        [CancellationPolicySnapshot] nvarchar(1000) NOT NULL,
        [CancellationCutoffHoursSnapshot] int NOT NULL,
        [RoomSubtotal] decimal(18,2) NOT NULL,
        [TaxAmount] decimal(18,2) NOT NULL,
        [ServiceChargeAmount] decimal(18,2) NOT NULL,
        [TotalAmount] decimal(18,2) NOT NULL,
        [AmountPaid] decimal(18,2) NOT NULL,
        [RefundedAmount] decimal(18,2) NOT NULL,
        [Currency] nvarchar(3) NOT NULL,
        [Nights] int NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [CreatedByUserId] nvarchar(max) NULL,
        [ConfirmedUtc] datetime2 NULL,
        [CancelledUtc] datetime2 NULL,
        [CancellationReason] nvarchar(500) NULL,
        [CancellationFee] decimal(18,2) NOT NULL,
        [CancelledByUserId] nvarchar(max) NULL,
        [CheckedInUtc] datetime2 NULL,
        [CheckedOutUtc] datetime2 NULL,
        [CheckedInByUserId] nvarchar(max) NULL,
        [CheckedOutByUserId] nvarchar(max) NULL,
        [IdVerifiedByUserId] nvarchar(max) NULL,
        [IdDocumentType] nvarchar(50) NULL,
        [IdDocumentNumber] nvarchar(80) NULL,
        [OverrideReason] nvarchar(500) NULL,
        [Notes] nvarchar(1000) NULL,
        CONSTRAINT [PK_Reservations] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Reservation_Amounts] CHECK ([TotalAmount] >= 0 AND [AmountPaid] >= 0 AND [RefundedAmount] >= 0),
        CONSTRAINT [CK_Reservation_Dates] CHECK ([CheckOutDate] > [CheckInDate]),
        CONSTRAINT [CK_Reservation_Guests] CHECK ([Adults] >= 1 AND [Children] >= 0),
        CONSTRAINT [FK_Reservations_Guests_GuestId] FOREIGN KEY ([GuestId]) REFERENCES [Guests] ([Id]) ON DELETE SET NULL,
        CONSTRAINT [FK_Reservations_RoomTypes_RoomTypeId] FOREIGN KEY ([RoomTypeId]) REFERENCES [RoomTypes] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Reservations_Rooms_AssignedRoomId] FOREIGN KEY ([AssignedRoomId]) REFERENCES [Rooms] ([Id]) ON DELETE SET NULL
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [RoomStatusHistories] (
        [Id] bigint NOT NULL IDENTITY,
        [RoomId] int NOT NULL,
        [FromStatus] int NOT NULL,
        [ToStatus] int NOT NULL,
        [ChangedByUserId] nvarchar(max) NULL,
        [Reason] nvarchar(300) NULL,
        [ChangedUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_RoomStatusHistories] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RoomStatusHistories_Rooms_RoomId] FOREIGN KEY ([RoomId]) REFERENCES [Rooms] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [CheckInRecords] (
        [Id] bigint NOT NULL IDENTITY,
        [ReservationId] int NOT NULL,
        [RoomId] int NOT NULL,
        [IdDocumentType] nvarchar(50) NOT NULL,
        [IdDocumentNumber] nvarchar(80) NOT NULL,
        [IdVerified] bit NOT NULL,
        [VerifiedByUserId] nvarchar(max) NULL,
        [CheckedInUtc] datetime2 NOT NULL,
        [Notes] nvarchar(500) NULL,
        CONSTRAINT [PK_CheckInRecords] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CheckInRecords_Reservations_ReservationId] FOREIGN KEY ([ReservationId]) REFERENCES [Reservations] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_CheckInRecords_Rooms_RoomId] FOREIGN KEY ([RoomId]) REFERENCES [Rooms] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [CheckOutRecords] (
        [Id] bigint NOT NULL IDENTITY,
        [ReservationId] int NOT NULL,
        [RoomId] int NOT NULL,
        [OutstandingAtCheckout] decimal(18,2) NOT NULL,
        [OverrideApplied] bit NOT NULL,
        [OverrideReason] nvarchar(500) NULL,
        [ApprovedByUserId] nvarchar(max) NULL,
        [CheckedOutUtc] datetime2 NOT NULL,
        [ProcessedByUserId] nvarchar(max) NULL,
        CONSTRAINT [PK_CheckOutRecords] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CheckOutRecords_Reservations_ReservationId] FOREIGN KEY ([ReservationId]) REFERENCES [Reservations] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_CheckOutRecords_Rooms_RoomId] FOREIGN KEY ([RoomId]) REFERENCES [Rooms] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [Payments] (
        [Id] int NOT NULL IDENTITY,
        [ReservationId] int NOT NULL,
        [PaymentReference] nvarchar(40) NOT NULL,
        [Kind] int NOT NULL,
        [Method] int NOT NULL,
        [Status] int NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [Currency] nvarchar(3) NOT NULL,
        [GatewayName] nvarchar(60) NULL,
        [GatewayReference] nvarchar(120) NULL,
        [GatewayToken] nvarchar(200) NULL,
        [CardBrand] nvarchar(30) NULL,
        [CardLast4] nvarchar(4) NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [CompletedUtc] datetime2 NULL,
        [FailureReason] nvarchar(500) NULL,
        [RecordedByUserId] nvarchar(max) NULL,
        [IsSandbox] bit NOT NULL,
        [Notes] nvarchar(500) NULL,
        CONSTRAINT [PK_Payments] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Payment_Amount] CHECK ([Amount] >= 0),
        CONSTRAINT [FK_Payments_Reservations_ReservationId] FOREIGN KEY ([ReservationId]) REFERENCES [Reservations] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [ReservationGuests] (
        [Id] int NOT NULL IDENTITY,
        [ReservationId] int NOT NULL,
        [FullName] nvarchar(200) NOT NULL,
        [IsAdult] bit NOT NULL,
        [Age] int NULL,
        CONSTRAINT [PK_ReservationGuests] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ReservationGuests_Reservations_ReservationId] FOREIGN KEY ([ReservationId]) REFERENCES [Reservations] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [ReservationHolds] (
        [Id] int NOT NULL IDENTITY,
        [HoldToken] nvarchar(64) NOT NULL,
        [RoomTypeId] int NOT NULL,
        [CheckInDate] date NOT NULL,
        [CheckOutDate] date NOT NULL,
        [Quantity] int NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [ExpiresUtc] datetime2 NOT NULL,
        [IsReleased] bit NOT NULL,
        [ReleasedUtc] datetime2 NULL,
        [ReservationId] int NULL,
        [SessionKey] nvarchar(max) NULL,
        CONSTRAINT [PK_ReservationHolds] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ReservationHolds_Reservations_ReservationId] FOREIGN KEY ([ReservationId]) REFERENCES [Reservations] ([Id]) ON DELETE SET NULL,
        CONSTRAINT [FK_ReservationHolds_RoomTypes_RoomTypeId] FOREIGN KEY ([RoomTypeId]) REFERENCES [RoomTypes] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [ReservationModifications] (
        [Id] bigint NOT NULL IDENTITY,
        [ReservationId] int NOT NULL,
        [OldCheckIn] date NOT NULL,
        [OldCheckOut] date NOT NULL,
        [NewCheckIn] date NOT NULL,
        [NewCheckOut] date NOT NULL,
        [OldTotal] decimal(18,2) NOT NULL,
        [NewTotal] decimal(18,2) NOT NULL,
        [PriceDifference] decimal(18,2) NOT NULL,
        [Reason] nvarchar(500) NULL,
        [ChangedByUserId] nvarchar(max) NULL,
        [ChangedUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_ReservationModifications] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ReservationModifications_Reservations_ReservationId] FOREIGN KEY ([ReservationId]) REFERENCES [Reservations] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [ReservationRateSnapshots] (
        [Id] int NOT NULL IDENTITY,
        [ReservationId] int NOT NULL,
        [Night] date NOT NULL,
        [NightlyRate] decimal(18,2) NOT NULL,
        [RateSource] nvarchar(60) NULL,
        [SeasonalRateId] int NULL,
        CONSTRAINT [PK_ReservationRateSnapshots] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ReservationRateSnapshots_Reservations_ReservationId] FOREIGN KEY ([ReservationId]) REFERENCES [Reservations] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [RoomAssignments] (
        [Id] bigint NOT NULL IDENTITY,
        [ReservationId] int NOT NULL,
        [RoomId] int NOT NULL,
        [AssignedUtc] datetime2 NOT NULL,
        [AssignedByUserId] nvarchar(max) NULL,
        [ReleasedUtc] datetime2 NULL,
        [Reason] nvarchar(300) NULL,
        CONSTRAINT [PK_RoomAssignments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RoomAssignments_Reservations_ReservationId] FOREIGN KEY ([ReservationId]) REFERENCES [Reservations] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_RoomAssignments_Rooms_RoomId] FOREIGN KEY ([RoomId]) REFERENCES [Rooms] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [PaymentTransactions] (
        [Id] bigint NOT NULL IDENTITY,
        [PaymentId] int NOT NULL,
        [GatewayReference] nvarchar(120) NOT NULL,
        [Status] int NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [RawStatus] nvarchar(60) NULL,
        [Message] nvarchar(500) NULL,
        [CreatedUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_PaymentTransactions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PaymentTransactions_Payments_PaymentId] FOREIGN KEY ([PaymentId]) REFERENCES [Payments] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE TABLE [Refunds] (
        [Id] int NOT NULL IDENTITY,
        [ReservationId] int NOT NULL,
        [PaymentId] int NULL,
        [RefundReference] nvarchar(40) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [FeeWithheld] decimal(18,2) NOT NULL,
        [Status] int NOT NULL,
        [Reason] nvarchar(500) NOT NULL,
        [GatewayReference] nvarchar(120) NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [ProcessedUtc] datetime2 NULL,
        [ProcessedByUserId] nvarchar(max) NULL,
        [Notes] nvarchar(500) NULL,
        CONSTRAINT [PK_Refunds] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Refund_Amount] CHECK ([Amount] >= 0),
        CONSTRAINT [FK_Refunds_Payments_PaymentId] FOREIGN KEY ([PaymentId]) REFERENCES [Payments] ([Id]) ON DELETE SET NULL,
        CONSTRAINT [FK_Refunds_Reservations_ReservationId] FOREIGN KEY ([ReservationId]) REFERENCES [Reservations] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Amenities_Name] ON [Amenities] ([Name]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetRoleClaims_RoleId] ON [AspNetRoleClaims] ([RoleId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [RoleNameIndex] ON [AspNetRoles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUserClaims_UserId] ON [AspNetUserClaims] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUserLogins_UserId] ON [AspNetUserLogins] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUserRoles_RoleId] ON [AspNetUserRoles] ([RoleId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [EmailIndex] ON [AspNetUsers] ([NormalizedEmail]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AspNetUsers_IsActive] ON [AspNetUsers] ([IsActive]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UserNameIndex] ON [AspNetUsers] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_Entity_EntityId] ON [AuditLogs] ([Entity], [EntityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_TimestampUtc] ON [AuditLogs] ([TimestampUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_UserId] ON [AuditLogs] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_BackgroundJobRuns_JobName_StartedUtc] ON [BackgroundJobRuns] ([JobName], [StartedUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_BlackoutDates_RoomTypeId] ON [BlackoutDates] ([RoomTypeId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_BlackoutDates_StartDate_EndDate] ON [BlackoutDates] ([StartDate], [EndDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CheckInRecords_ReservationId] ON [CheckInRecords] ([ReservationId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CheckInRecords_RoomId] ON [CheckInRecords] ([RoomId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CheckOutRecords_ReservationId] ON [CheckOutRecords] ([ReservationId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CheckOutRecords_RoomId] ON [CheckOutRecords] ([RoomId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Guests_Email] ON [Guests] ([Email]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Guests_UserId] ON [Guests] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_IdempotencyKeys_ExpiresUtc] ON [IdempotencyKeys] ([ExpiresUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_IdempotencyKeys_Key_Scope] ON [IdempotencyKeys] ([Key], [Scope]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_LoginHistories_TimestampUtc] ON [LoginHistories] ([TimestampUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_LoginHistories_UserName] ON [LoginHistories] ([UserName]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_NotificationLogs_CreatedUtc] ON [NotificationLogs] ([CreatedUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_NotificationLogs_Status_NextAttemptUtc] ON [NotificationLogs] ([Status], [NextAttemptUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_NotificationTemplates_Event_Channel] ON [NotificationTemplates] ([Event], [Channel]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PaymentCallbacks_EventId] ON [PaymentCallbacks] ([EventId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_PaymentCallbacks_GatewayReference] ON [PaymentCallbacks] ([GatewayReference]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payments_CreatedUtc] ON [Payments] ([CreatedUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payments_GatewayReference] ON [Payments] ([GatewayReference]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Payments_PaymentReference] ON [Payments] ([PaymentReference]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payments_ReservationId_Status] ON [Payments] ([ReservationId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_PaymentTransactions_GatewayReference] ON [PaymentTransactions] ([GatewayReference]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_PaymentTransactions_PaymentId] ON [PaymentTransactions] ([PaymentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReconciliationRuns_BusinessDate] ON [ReconciliationRuns] ([BusinessDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Refunds_PaymentId] ON [Refunds] ([PaymentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Refunds_RefundReference] ON [Refunds] ([RefundReference]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Refunds_ReservationId] ON [Refunds] ([ReservationId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Refunds_Status_CreatedUtc] ON [Refunds] ([Status], [CreatedUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReservationGuests_ReservationId] ON [ReservationGuests] ([ReservationId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ReservationHolds_HoldToken] ON [ReservationHolds] ([HoldToken]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReservationHolds_IsReleased_ExpiresUtc] ON [ReservationHolds] ([IsReleased], [ExpiresUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReservationHolds_ReservationId] ON [ReservationHolds] ([ReservationId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReservationHolds_RoomTypeId_CheckInDate_CheckOutDate] ON [ReservationHolds] ([RoomTypeId], [CheckInDate], [CheckOutDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReservationModifications_ReservationId] ON [ReservationModifications] ([ReservationId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ReservationRateSnapshots_ReservationId_Night] ON [ReservationRateSnapshots] ([ReservationId], [Night]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reservations_AssignedRoomId] ON [Reservations] ([AssignedRoomId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Reservations_ConfirmationNumber] ON [Reservations] ([ConfirmationNumber]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reservations_CreatedUtc] ON [Reservations] ([CreatedUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reservations_GuestId_CreatedUtc] ON [Reservations] ([GuestId], [CreatedUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reservations_RoomTypeId_CheckInDate_CheckOutDate] ON [Reservations] ([RoomTypeId], [CheckInDate], [CheckOutDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Reservations_Status_CheckInDate] ON [Reservations] ([Status], [CheckInDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RoomAssignments_ReservationId_ReleasedUtc] ON [RoomAssignments] ([ReservationId], [ReleasedUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RoomAssignments_RoomId] ON [RoomAssignments] ([RoomId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RoomNightInventories_RoomTypeId_Night] ON [RoomNightInventories] ([RoomTypeId], [Night]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RoomPhotos_RoomTypeId_SortOrder] ON [RoomPhotos] ([RoomTypeId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Rooms_RoomNumber] ON [Rooms] ([RoomNumber]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Rooms_RoomTypeId_IsActive] ON [Rooms] ([RoomTypeId], [IsActive]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RoomStatusHistories_RoomId_ChangedUtc] ON [RoomStatusHistories] ([RoomId], [ChangedUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RoomTypeAmenities_AmenityId] ON [RoomTypeAmenities] ([AmenityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RoomTypes_Name] ON [RoomTypes] ([Name]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RoomTypes_Slug] ON [RoomTypes] ([Slug]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_SeasonalRates_RoomTypeId_StartDate_EndDate] ON [SeasonalRates] ([RoomTypeId], [StartDate], [EndDate]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Settings_Key] ON [Settings] ([Key]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128132002_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261128132002_InitialCreate', N'8.0.11');
END;
GO

COMMIT;
GO

