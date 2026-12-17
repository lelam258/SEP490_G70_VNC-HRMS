-- Repair columns missing from databases whose older migrations are already recorded.
-- Apply after normal migrations. Take a verified backup first.
-- Does not overwrite existing values or remove any table/column.
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH('dbo.contract_salary_histories', 'created_by') IS NULL
    ALTER TABLE dbo.contract_salary_histories ADD created_by uniqueidentifier NULL;

IF COL_LENGTH('dbo.staff_allowances', 'calc_method') IS NULL
    ALTER TABLE dbo.staff_allowances ADD calc_method nvarchar(30) NULL
        CONSTRAINT DF_staff_allowances_calc_method_repair DEFAULT ('fixed');

IF COL_LENGTH('dbo.staff_commission_overrides', 'service_category') IS NULL
    ALTER TABLE dbo.staff_commission_overrides ADD service_category nvarchar(100) NULL;

IF COL_LENGTH('dbo.staff_commission_overrides', 'time_condition') IS NULL
    ALTER TABLE dbo.staff_commission_overrides ADD time_condition nvarchar(20) NOT NULL
        CONSTRAINT DF_staff_commission_time_condition_repair DEFAULT ('all') WITH VALUES;

COMMIT;
