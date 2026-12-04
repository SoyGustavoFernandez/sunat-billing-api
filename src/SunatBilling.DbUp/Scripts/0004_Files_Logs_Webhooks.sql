-- Stored XML, ZIP and CDR files, submission log and webhook outbox
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'dbo.DocumentFiles', N'U') IS NULL
        CREATE TABLE dbo.DocumentFiles (
            Id uniqueidentifier NOT NULL CONSTRAINT PK_DocumentFiles PRIMARY KEY,
            TenantId uniqueidentifier NOT NULL,
            DocumentId uniqueidentifier NULL,
            VoidBatchId uniqueidentifier NULL,
            Kind varchar(10) NOT NULL CONSTRAINT CK_DocumentFiles_Kind CHECK (Kind IN ('Xml', 'Zip', 'Cdr')),
            FileName varchar(100) NOT NULL,
            Content varbinary(max) NOT NULL,
            Sha256 binary(32) NOT NULL,
            CreatedAt datetime2(3) NOT NULL,
            CONSTRAINT CK_DocumentFiles_Owner CHECK ((DocumentId IS NULL AND VoidBatchId IS NOT NULL) OR (DocumentId IS NOT NULL AND VoidBatchId IS NULL)),
            CONSTRAINT FK_DocumentFiles_Document FOREIGN KEY (TenantId, DocumentId) REFERENCES dbo.Documents (TenantId, Id),
            CONSTRAINT FK_DocumentFiles_Batch FOREIGN KEY (TenantId, VoidBatchId) REFERENCES dbo.VoidBatches (TenantId, Id)
        );

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_DocumentFiles_Document' AND object_id = OBJECT_ID(N'dbo.DocumentFiles'))
        CREATE UNIQUE INDEX UX_DocumentFiles_Document ON dbo.DocumentFiles (DocumentId, Kind) WHERE DocumentId IS NOT NULL;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_DocumentFiles_Batch' AND object_id = OBJECT_ID(N'dbo.DocumentFiles'))
        CREATE UNIQUE INDEX UX_DocumentFiles_Batch ON dbo.DocumentFiles (VoidBatchId, Kind) WHERE VoidBatchId IS NOT NULL;

    IF OBJECT_ID(N'dbo.SubmissionLogs', N'U') IS NULL
        CREATE TABLE dbo.SubmissionLogs (
            Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_SubmissionLogs PRIMARY KEY,
            TenantId uniqueidentifier NOT NULL CONSTRAINT FK_SubmissionLogs_Tenants REFERENCES dbo.Tenants (Id),
            DocumentId uniqueidentifier NULL,
            VoidBatchId uniqueidentifier NULL,
            Operation varchar(20) NOT NULL,
            AttemptNumber int NOT NULL,
            StartedAt datetime2(3) NOT NULL,
            DurationMs int NOT NULL,
            HttpStatus int NULL,
            Outcome varchar(20) NOT NULL,
            SunatCode varchar(10) NULL,
            Message nvarchar(1000) NULL
        );

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SubmissionLogs_Document' AND object_id = OBJECT_ID(N'dbo.SubmissionLogs'))
        CREATE INDEX IX_SubmissionLogs_Document ON dbo.SubmissionLogs (TenantId, DocumentId);

    IF OBJECT_ID(N'dbo.WebhookEndpoints', N'U') IS NULL
        CREATE TABLE dbo.WebhookEndpoints (
            Id uniqueidentifier NOT NULL CONSTRAINT PK_WebhookEndpoints PRIMARY KEY,
            TenantId uniqueidentifier NOT NULL CONSTRAINT FK_WebhookEndpoints_Tenants REFERENCES dbo.Tenants (Id),
            Url nvarchar(500) NOT NULL,
            SecretCipher varbinary(256) NOT NULL,
            Nonce binary(12) NOT NULL,
            Tag binary(16) NOT NULL,
            KeyId varchar(20) NOT NULL,
            EventsCsv varchar(300) NOT NULL,
            IsActive bit NOT NULL,
            CreatedAt datetime2(3) NOT NULL,
            CONSTRAINT UX_WebhookEndpoints_Tenant_Id UNIQUE (TenantId, Id)
        );

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_WebhookEndpoints_Url' AND object_id = OBJECT_ID(N'dbo.WebhookEndpoints'))
        CREATE UNIQUE INDEX UX_WebhookEndpoints_Url ON dbo.WebhookEndpoints (TenantId, Url) WHERE IsActive = 1;

    IF OBJECT_ID(N'dbo.WebhookDeliveries', N'U') IS NULL
        CREATE TABLE dbo.WebhookDeliveries (
            Id uniqueidentifier NOT NULL CONSTRAINT PK_WebhookDeliveries PRIMARY KEY,
            TenantId uniqueidentifier NOT NULL,
            EndpointId uniqueidentifier NOT NULL,
            EventType varchar(40) NOT NULL,
            Payload nvarchar(max) NOT NULL,
            Status varchar(12) NOT NULL CONSTRAINT CK_WebhookDeliveries_Status CHECK (Status IN ('Pending', 'Delivered', 'Failed')),
            AttemptCount int NOT NULL,
            NextAttemptAt datetime2(3) NULL,
            LockedUntil datetime2(3) NULL,
            LastHttpStatus int NULL,
            LastError nvarchar(500) NULL,
            CreatedAt datetime2(3) NOT NULL,
            DeliveredAt datetime2(3) NULL,
            CONSTRAINT FK_WebhookDeliveries_Endpoint FOREIGN KEY (TenantId, EndpointId) REFERENCES dbo.WebhookEndpoints (TenantId, Id)
        );

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WebhookDeliveries_Pending' AND object_id = OBJECT_ID(N'dbo.WebhookDeliveries'))
        CREATE INDEX IX_WebhookDeliveries_Pending ON dbo.WebhookDeliveries (NextAttemptAt) WHERE Status = 'Pending';

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
