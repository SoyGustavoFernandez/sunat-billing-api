-- Documents, which also act as the submission queue
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'dbo.Documents', N'U') IS NULL
        CREATE TABLE dbo.Documents (
            Id uniqueidentifier NOT NULL CONSTRAINT PK_Documents PRIMARY KEY,
            TenantId uniqueidentifier NOT NULL CONSTRAINT FK_Documents_Tenants REFERENCES dbo.Tenants (Id),
            ExternalId nvarchar(64) NOT NULL,
            RequestHash binary(32) NOT NULL,
            DocumentType char(2) NOT NULL CONSTRAINT CK_Documents_Type CHECK (DocumentType IN ('01', '03', '07', '08')),
            Series char(4) NOT NULL,
            Number int NOT NULL CONSTRAINT CK_Documents_Number CHECK (Number BETWEEN 1 AND 99999999),
            IssueDate date NOT NULL,
            IssueTime time(0) NOT NULL,
            Currency char(3) NOT NULL CONSTRAINT CK_Documents_Currency CHECK (Currency IN ('PEN', 'USD')),
            CustomerDocType char(1) NOT NULL,
            CustomerDocNumber nvarchar(15) NOT NULL,
            CustomerName nvarchar(200) NOT NULL,
            TaxableAmount decimal(18,2) NOT NULL,
            ExemptAmount decimal(18,2) NOT NULL,
            UnaffectedAmount decimal(18,2) NOT NULL,
            FreeAmount decimal(18,2) NOT NULL,
            IgvAmount decimal(18,2) NOT NULL,
            TotalAmount decimal(18,2) NOT NULL,
            AffectedDocumentId uniqueidentifier NULL,
            NoteReasonCode char(2) NULL,
            PayloadJson nvarchar(max) NOT NULL,
            DigestValue varchar(100) NOT NULL,
            Status varchar(20) NOT NULL CONSTRAINT CK_Documents_Status
                CHECK (Status IN ('Pending', 'Sending', 'Accepted', 'Rejected', 'Error', 'NeedsReview', 'Voiding', 'Voided')),
            SunatCode varchar(10) NULL,
            SunatDescription nvarchar(500) NULL,
            SunatNotesJson nvarchar(max) NULL,
            ErrorCategory varchar(20) NULL,
            AttemptCount int NOT NULL CONSTRAINT DF_Documents_Attempts DEFAULT 0,
            NextAttemptAt datetime2(3) NULL,
            LockId uniqueidentifier NULL,
            LockedUntil datetime2(3) NULL,
            HasUnknownOutcome bit NOT NULL CONSTRAINT DF_Documents_Unknown DEFAULT 0,
            AcceptedAt datetime2(3) NULL,
            CreatedAt datetime2(3) NOT NULL,
            UpdatedAt datetime2(3) NOT NULL,
            RowVersion rowversion NOT NULL,
            CONSTRAINT UX_Documents_Tenant_Id UNIQUE (TenantId, Id),
            CONSTRAINT FK_Documents_Affected FOREIGN KEY (TenantId, AffectedDocumentId) REFERENCES dbo.Documents (TenantId, Id)
        );

    -- A rejected document keeps its number but frees the externalId for a corrected one
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Documents_ExternalId' AND object_id = OBJECT_ID(N'dbo.Documents'))
        CREATE UNIQUE INDEX UX_Documents_ExternalId ON dbo.Documents (TenantId, ExternalId) WHERE Status <> 'Rejected';

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Documents_ExternalId_All' AND object_id = OBJECT_ID(N'dbo.Documents'))
        CREATE INDEX IX_Documents_ExternalId_All ON dbo.Documents (TenantId, ExternalId);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Documents_Number' AND object_id = OBJECT_ID(N'dbo.Documents'))
        CREATE UNIQUE INDEX UX_Documents_Number ON dbo.Documents (TenantId, DocumentType, Series, Number);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Documents_Affected' AND object_id = OBJECT_ID(N'dbo.Documents'))
        CREATE INDEX IX_Documents_Affected ON dbo.Documents (TenantId, AffectedDocumentId);

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Documents_Queue' AND object_id = OBJECT_ID(N'dbo.Documents'))
        CREATE INDEX IX_Documents_Queue ON dbo.Documents (NextAttemptAt) INCLUDE (TenantId, LockedUntil, Status)
        WHERE NextAttemptAt IS NOT NULL;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
