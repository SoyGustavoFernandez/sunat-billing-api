-- Consultation page of each tenant, printed on the PDF
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'dbo.Tenants', N'ConsultationUrl') IS NULL
        ALTER TABLE dbo.Tenants ADD ConsultationUrl nvarchar(200) NULL;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
