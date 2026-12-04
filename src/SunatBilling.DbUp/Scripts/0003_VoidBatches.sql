-- Void communications and daily summaries
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'dbo.VoidBatches', N'U') IS NULL
        CREATE TABLE dbo.VoidBatches (
            Id uniqueidentifier NOT NULL CONSTRAINT PK_VoidBatches PRIMARY KEY,
            TenantId uniqueidentifier NOT NULL CONSTRAINT FK_VoidBatches_Tenants REFERENCES dbo.Tenants (Id),
            ExternalId nvarchar(64) NOT NULL,
            RequestHash binary(32) NOT NULL,
            Kind char(2) NOT NULL CONSTRAINT CK_VoidBatches_Kind CHECK (Kind IN ('RA', 'RC')),
            Identifier varchar(20) NOT NULL,
            IssueDate date NOT NULL,
            ReferenceDate date NOT NULL,
            Ticket varchar(50) NULL,
            TicketReceivedAt datetime2(3) NULL,
            Status varchar(20) NOT NULL CONSTRAINT CK_VoidBatches_Status
                CHECK (Status IN ('Pending', 'Sending', 'AwaitingTicket', 'Accepted', 'Rejected', 'Error', 'NeedsReview')),
            IsActive bit NOT NULL,
            SunatCode varchar(10) NULL,
            SunatDescription nvarchar(500) NULL,
            SunatNotesJson nvarchar(max) NULL,
            ErrorCategory varchar(20) NULL,
            AttemptCount int NOT NULL CONSTRAINT DF_VoidBatches_Attempts DEFAULT 0,
            NextAttemptAt datetime2(3) NULL,
            LockId uniqueidentifier NULL,
            LockedUntil datetime2(3) NULL,
            HasUnknownOutcome bit NOT NULL CONSTRAINT DF_VoidBatches_Unknown DEFAULT 0,
            CreatedAt datetime2(3) NOT NULL,
            UpdatedAt datetime2(3) NOT NULL,
            RowVersion rowversion NOT NULL,
            CONSTRAINT UX_VoidBatches_Tenant_Id UNIQUE (TenantId, Id)
        );

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VoidBatches_ExternalId' AND object_id = OBJECT_ID(N'dbo.VoidBatches'))
        CREATE INDEX IX_VoidBatches_ExternalId ON dbo.VoidBatches (TenantId, ExternalId);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_VoidBatches_Identifier' AND object_id = OBJECT_ID(N'dbo.VoidBatches'))
        CREATE UNIQUE INDEX UX_VoidBatches_Identifier ON dbo.VoidBatches (TenantId, Identifier);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_VoidBatches_Queue' AND object_id = OBJECT_ID(N'dbo.VoidBatches'))
        CREATE INDEX IX_VoidBatches_Queue ON dbo.VoidBatches (NextAttemptAt) INCLUDE (TenantId, LockedUntil, Status)
        WHERE NextAttemptAt IS NOT NULL;

    IF OBJECT_ID(N'dbo.VoidBatchItems', N'U') IS NULL
        CREATE TABLE dbo.VoidBatchItems (
            TenantId uniqueidentifier NOT NULL,
            VoidBatchId uniqueidentifier NOT NULL,
            DocumentId uniqueidentifier NOT NULL,
            LineNumber int NOT NULL,
            Reason nvarchar(100) NOT NULL,
            IsActive bit NOT NULL,
            CONSTRAINT PK_VoidBatchItems PRIMARY KEY (VoidBatchId, DocumentId),
            CONSTRAINT FK_VoidBatchItems_Batch FOREIGN KEY (TenantId, VoidBatchId) REFERENCES dbo.VoidBatches (TenantId, Id),
            CONSTRAINT FK_VoidBatchItems_Document FOREIGN KEY (TenantId, DocumentId) REFERENCES dbo.Documents (TenantId, Id)
        );

    -- A document can not take part in two live void requests
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_VoidBatchItems_Document' AND object_id = OBJECT_ID(N'dbo.VoidBatchItems'))
        CREATE UNIQUE INDEX UX_VoidBatchItems_Document ON dbo.VoidBatchItems (DocumentId) WHERE IsActive = 1;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
