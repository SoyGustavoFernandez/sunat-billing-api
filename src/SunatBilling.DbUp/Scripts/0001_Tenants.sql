-- Tenants, SOL credentials, certificates, API keys and series counters
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'dbo.Tenants', N'U') IS NULL
        CREATE TABLE dbo.Tenants (
            Id uniqueidentifier NOT NULL CONSTRAINT PK_Tenants PRIMARY KEY,
            Ruc char(11) NOT NULL,
            LegalName nvarchar(200) NOT NULL,
            TradeName nvarchar(200) NULL,
            Ubigeo char(6) NOT NULL,
            Department nvarchar(60) NOT NULL,
            Province nvarchar(60) NOT NULL,
            District nvarchar(60) NOT NULL,
            Urbanization nvarchar(60) NULL,
            AddressLine nvarchar(200) NOT NULL,
            EstablishmentCode char(4) NOT NULL CONSTRAINT DF_Tenants_Establishment DEFAULT '0000',
            IsActive bit NOT NULL CONSTRAINT DF_Tenants_IsActive DEFAULT 1,
            CreatedAt datetime2(3) NOT NULL,
            UpdatedAt datetime2(3) NOT NULL,
            CONSTRAINT CK_Tenants_Ruc CHECK (Ruc NOT LIKE '%[^0-9]%' AND LEN(Ruc) = 11)
        );

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Tenants_Ruc' AND object_id = OBJECT_ID(N'dbo.Tenants'))
        CREATE UNIQUE INDEX UX_Tenants_Ruc ON dbo.Tenants (Ruc);

    IF OBJECT_ID(N'dbo.TenantCredentials', N'U') IS NULL
        CREATE TABLE dbo.TenantCredentials (
            TenantId uniqueidentifier NOT NULL CONSTRAINT PK_TenantCredentials PRIMARY KEY
                CONSTRAINT FK_TenantCredentials_Tenants REFERENCES dbo.Tenants (Id),
            SolUser nvarchar(20) NOT NULL,
            SolPasswordCipher varbinary(512) NOT NULL,
            Nonce binary(12) NOT NULL,
            Tag binary(16) NOT NULL,
            KeyId varchar(20) NOT NULL,
            UpdatedAt datetime2(3) NOT NULL
        );

    IF OBJECT_ID(N'dbo.TenantCertificates', N'U') IS NULL
        CREATE TABLE dbo.TenantCertificates (
            Id uniqueidentifier NOT NULL CONSTRAINT PK_TenantCertificates PRIMARY KEY,
            TenantId uniqueidentifier NOT NULL CONSTRAINT FK_TenantCertificates_Tenants REFERENCES dbo.Tenants (Id),
            PfxCipher varbinary(max) NOT NULL,
            PfxNonce binary(12) NOT NULL,
            PfxTag binary(16) NOT NULL,
            PasswordCipher varbinary(512) NOT NULL,
            PasswordNonce binary(12) NOT NULL,
            PasswordTag binary(16) NOT NULL,
            KeyId varchar(20) NOT NULL,
            Thumbprint char(40) NOT NULL,
            Subject nvarchar(300) NOT NULL,
            NotBefore datetime2(3) NOT NULL,
            NotAfter datetime2(3) NOT NULL,
            IsActive bit NOT NULL,
            CreatedAt datetime2(3) NOT NULL
        );

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_TenantCertificates_Active' AND object_id = OBJECT_ID(N'dbo.TenantCertificates'))
        CREATE UNIQUE INDEX UX_TenantCertificates_Active ON dbo.TenantCertificates (TenantId) WHERE IsActive = 1;

    IF OBJECT_ID(N'dbo.ApiKeys', N'U') IS NULL
        CREATE TABLE dbo.ApiKeys (
            Id uniqueidentifier NOT NULL CONSTRAINT PK_ApiKeys PRIMARY KEY,
            TenantId uniqueidentifier NOT NULL CONSTRAINT FK_ApiKeys_Tenants REFERENCES dbo.Tenants (Id),
            Prefix char(8) NOT NULL,
            KeyHash binary(32) NOT NULL,
            CreatedAt datetime2(3) NOT NULL,
            ExpiresAt datetime2(3) NULL,
            RevokedAt datetime2(3) NULL
        );

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ApiKeys_Prefix' AND object_id = OBJECT_ID(N'dbo.ApiKeys'))
        CREATE UNIQUE INDEX UX_ApiKeys_Prefix ON dbo.ApiKeys (Prefix);

    IF OBJECT_ID(N'dbo.Series', N'U') IS NULL
        CREATE TABLE dbo.Series (
            TenantId uniqueidentifier NOT NULL CONSTRAINT FK_Series_Tenants REFERENCES dbo.Tenants (Id),
            DocumentType char(2) NOT NULL,
            Series varchar(8) NOT NULL,
            LastNumber int NOT NULL CONSTRAINT CK_Series_LastNumber CHECK (LastNumber >= 0),
            UpdatedAt datetime2(3) NOT NULL,
            CONSTRAINT PK_Series PRIMARY KEY (TenantId, DocumentType, Series)
        );

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
