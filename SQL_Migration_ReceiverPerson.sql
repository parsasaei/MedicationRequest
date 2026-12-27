-- اسکریپت افزودن ستون‌های شخص تحویل‌گیرنده و لاگ تحویل به جدول gen.MedicationRequest
-- این اسکریپت به صورت ایمن (Idempotent) طراحی شده است.

IF COL_LENGTH('gen.MedicationRequest', 'ReceiverPersonId') IS NULL
BEGIN
    ALTER TABLE [gen].[MedicationRequest]
    ADD [ReceiverPersonId] INT NULL;
END
GO

IF COL_LENGTH('gen.MedicationRequest', 'ReceiverFullName') IS NULL
BEGIN
    ALTER TABLE [gen].[MedicationRequest]
    ADD [ReceiverFullName] NVARCHAR(200) NULL;
END
GO

IF COL_LENGTH('gen.MedicationRequest', 'ReceiverPersonelCode') IS NULL
BEGIN
    ALTER TABLE [gen].[MedicationRequest]
    ADD [ReceiverPersonelCode] INT NULL;
END
GO

IF COL_LENGTH('gen.MedicationRequest', 'DeliveryLog') IS NULL
BEGIN
    ALTER TABLE [gen].[MedicationRequest]
    ADD [DeliveryLog] NVARCHAR(1000) NULL;
END
GO

-- در صورت تمایل به ایجاد کلید خارجی به جدول Person (نام جدول/اسکیمای Person را در صورت تفاوت تنظیم کنید):
-- IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_MedicationRequest_ReceiverPerson')
-- BEGIN
--     ALTER TABLE [gen].[MedicationRequest]
--     ADD CONSTRAINT [FK_MedicationRequest_ReceiverPerson]
--         FOREIGN KEY ([ReceiverPersonId]) REFERENCES [gen].[Person]([PersonId]);
-- END
-- GO
