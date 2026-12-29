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
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    IF SCHEMA_ID(N'payroll') IS NULL EXEC(N'CREATE SCHEMA [payroll];');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    IF SCHEMA_ID(N'attendance') IS NULL EXEC(N'CREATE SCHEMA [attendance];');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    IF SCHEMA_ID(N'iam') IS NULL EXEC(N'CREATE SCHEMA [iam];');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    IF SCHEMA_ID(N'compliance') IS NULL EXEC(N'CREATE SCHEMA [compliance];');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    IF SCHEMA_ID(N'hr') IS NULL EXEC(N'CREATE SCHEMA [hr];');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    IF SCHEMA_ID(N'notification') IS NULL EXEC(N'CREATE SCHEMA [notification];');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[allowance_types] (
        [allowance_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [code] nvarchar(30) NOT NULL,
        [name] nvarchar(100) NOT NULL,
        [value_type] nvarchar(20) NOT NULL,
        [default_value] decimal(15,2) NULL,
        [applies_to] nvarchar(50) NULL DEFAULT ('all'),
        [is_taxable] bit NULL DEFAULT (0),
        [is_insurance_basis] bit NULL DEFAULT (0),
        [status] nvarchar(20) NULL DEFAULT ('active'),
        [created_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_allowance_types] PRIMARY KEY ([allowance_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [attendance].[attendance_imports] (
        [import_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [file_name] nvarchar(255) NOT NULL,
        [file_url] nvarchar(500) NULL,
        [imported_by] uniqueidentifier NOT NULL,
        [import_date] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        [pay_month] nvarchar(7) NULL,
        [total_rows] int NULL DEFAULT (0),
        [success_rows] int NULL DEFAULT (0),
        [error_rows] int NULL DEFAULT (0),
        [status] nvarchar(20) NULL DEFAULT ('pending'),
        [error_log] nvarchar(max) NULL,
        [column_mapping] nvarchar(max) NULL,
        CONSTRAINT [PK_attendance_imports] PRIMARY KEY ([import_id]),
        CONSTRAINT [CK_attendance_imports_1] CHECK ([total_rows] >= 0 AND [success_rows] >= 0 AND [error_rows] >= 0)
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [iam].[audit_logs] (
        [log_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [user_id] uniqueidentifier NULL,
        [username] nvarchar(50) NULL,
        [action] nvarchar(100) NOT NULL,
        [entity_type] nvarchar(50) NULL,
        [entity_id] uniqueidentifier NULL,
        [old_value] nvarchar(max) NULL,
        [new_value] nvarchar(max) NULL,
        [ip_address] nvarchar(45) NULL,
        [user_agent] nvarchar(300) NULL,
        [created_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_audit_logs] PRIMARY KEY ([log_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[bank_exports] (
        [export_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [pay_month] nvarchar(7) NOT NULL,
        [file_name] nvarchar(255) NOT NULL,
        [file_url] nvarchar(500) NULL,
        [exported_by] uniqueidentifier NOT NULL,
        [exported_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [status] nvarchar(20) NOT NULL DEFAULT ('completed'),
        [row_count] int NOT NULL DEFAULT (0),
        [notes] nvarchar(max) NULL,
        CONSTRAINT [PK_bank_exports] PRIMARY KEY ([export_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [compliance].[certificates] (
        [certificate_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_id] uniqueidentifier NOT NULL,
        [department_id] uniqueidentifier NULL,
        [certificate_number] nvarchar(100) NULL,
        [certificate_type] nvarchar(100) NOT NULL,
        [issuing_authority] nvarchar(200) NULL,
        [issue_date] date NULL,
        [expiry_date] date NULL,
        [scope_of_practice] nvarchar(200) NULL,
        [cme_cycle_months] int NULL,
        [cme_required_credits] decimal(6,2) NULL,
        [status] nvarchar(20) NULL DEFAULT ('active'),
        [file_url] nvarchar(500) NULL,
        [uploaded_by] uniqueidentifier NULL,
        [created_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_certificates] PRIMARY KEY ([certificate_id]),
        CONSTRAINT [CK_certificates_1] CHECK ([expiry_date] IS NULL OR [issue_date] IS NULL OR [expiry_date] >= [issue_date])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [attendance].[leave_requests] (
        [request_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_id] uniqueidentifier NOT NULL,
        [department_id] uniqueidentifier NOT NULL,
        [leave_type] nvarchar(50) NOT NULL,
        [start_date] date NOT NULL,
        [end_date] date NOT NULL,
        [total_days] decimal(4,1) NULL,
        [reason] nvarchar(max) NULL,
        [attachment_url] nvarchar(500) NULL,
        [status] nvarchar(20) NULL DEFAULT ('pending'),
        [approved_by] uniqueidentifier NULL,
        [approved_at] datetime2(0) NULL,
        [rejected_reason] nvarchar(max) NULL,
        [created_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_leave_requests] PRIMARY KEY ([request_id]),
        CONSTRAINT [CK_leave_requests_1] CHECK ([end_date] >= [start_date]),
        CONSTRAINT [CK_leave_requests_2] CHECK ([total_days] IS NULL OR [total_days] > 0)
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[maternity_cases] (
        [maternity_case_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_id] uniqueidentifier NOT NULL,
        [leave_request_id] uniqueidentifier NULL,
        [expected_due_date] date NULL,
        [actual_birth_date] date NULL,
        [leave_start_date] date NOT NULL,
        [leave_end_date] date NOT NULL,
        [insurance_eligible] bit NOT NULL DEFAULT CAST(0 AS bit),
        [contribution_months] int NULL,
        [average_insurance_salary] decimal(15,2) NULL,
        [benefit_amount] decimal(15,2) NOT NULL DEFAULT (0),
        [additional_benefit_amount] decimal(15,2) NOT NULL DEFAULT (0),
        [total_benefit_amount] AS [benefit_amount] + [additional_benefit_amount] PERSISTED,
        [status] nvarchar(20) NOT NULL DEFAULT ('pending'),
        [supporting_document_url] nvarchar(500) NULL,
        [notes] nvarchar(max) NULL,
        [reviewed_by] uniqueidentifier NULL,
        [reviewed_at] datetime2(0) NULL,
        [paid_at] datetime2(0) NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_maternity_cases] PRIMARY KEY ([maternity_case_id]),
        CONSTRAINT [CK_maternity_cases_1] CHECK ([leave_end_date] >= [leave_start_date]),
        CONSTRAINT [CK_maternity_cases_2] CHECK ([benefit_amount] >= 0 AND [additional_benefit_amount] >= 0)
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [attendance].[monthly_timesheets] (
        [timesheet_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [pay_month] nvarchar(7) NOT NULL,
        [status] nvarchar(20) NOT NULL DEFAULT ('draft'),
        [locked_by] uniqueidentifier NULL,
        [locked_at] datetime2(0) NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_monthly_timesheets] PRIMARY KEY ([timesheet_id]),
        CONSTRAINT [CK_monthly_timesheets_1] CHECK ([pay_month] LIKE '[12][0-9][0-9][0-9]-[01][0-9]' AND TRY_CONVERT(date, [pay_month] + '-01', 23) IS NOT NULL)
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [notification].[notifications] (
        [notification_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [recipient_id] uniqueidentifier NOT NULL,
        [sender_service] nvarchar(50) NOT NULL,
        [type] nvarchar(50) NOT NULL,
        [title] nvarchar(200) NOT NULL,
        [body] nvarchar(max) NULL,
        [action_url] nvarchar(500) NULL,
        [entity_type] nvarchar(50) NULL,
        [entity_id] uniqueidentifier NULL,
        [channel] nvarchar(20) NULL DEFAULT ('in_app'),
        [is_read] bit NULL DEFAULT (0),
        [read_at] datetime2(0) NULL,
        [created_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_notifications] PRIMARY KEY ([notification_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [attendance].[on_call_shifts] (
        [shift_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_id] uniqueidentifier NOT NULL,
        [department_id] uniqueidentifier NOT NULL,
        [shift_date] date NOT NULL,
        [shift_category] nvarchar(30) NOT NULL,
        [shift_start] datetime2(0) NULL,
        [shift_end] datetime2(0) NULL,
        [recorded_by] uniqueidentifier NOT NULL,
        [confirmed_by] uniqueidentifier NULL,
        [confirmed_at] datetime2(0) NULL,
        [status] nvarchar(20) NULL DEFAULT ('pending'),
        [rejected_reason] nvarchar(max) NULL,
        [note] nvarchar(max) NULL,
        [created_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_on_call_shifts] PRIMARY KEY ([shift_id]),
        CONSTRAINT [CK_on_call_shifts_1] CHECK ([shift_end] IS NULL OR [shift_start] IS NULL OR [shift_end] > [shift_start])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[payroll_insurance_configs] (
        [config_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [insurance_type] nvarchar(20) NOT NULL,
        [payer] nvarchar(20) NOT NULL,
        [rate_percent] decimal(5,2) NOT NULL,
        [applies_to] nvarchar(50) NULL DEFAULT ('all'),
        [effective_from] date NOT NULL,
        [effective_to] date NULL,
        [status] nvarchar(20) NULL DEFAULT ('active'),
        CONSTRAINT [PK_payroll_insurance_configs] PRIMARY KEY ([config_id]),
        CONSTRAINT [CK_payroll_insurance_configs_1] CHECK ([rate_percent] BETWEEN 0 AND 100),
        CONSTRAINT [CK_payroll_insurance_configs_2] CHECK ([effective_to] IS NULL OR [effective_to] >= [effective_from])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[payroll_locks] (
        [lock_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [pay_month] nvarchar(7) NOT NULL,
        [status] nvarchar(20) NULL DEFAULT ('open'),
        [locked_by] uniqueidentifier NULL,
        [locked_at] datetime2(0) NULL,
        [exported_by] uniqueidentifier NULL,
        [exported_at] datetime2(0) NULL,
        [export_file_url] nvarchar(500) NULL,
        [created_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_payroll_locks] PRIMARY KEY ([lock_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[payroll_tax_brackets] (
        [bracket_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [income_from] decimal(15,2) NOT NULL,
        [income_to] decimal(15,2) NULL,
        [tax_rate_percent] decimal(5,2) NOT NULL,
        [effective_from] date NOT NULL,
        [effective_to] date NULL,
        [status] nvarchar(20) NULL DEFAULT ('active'),
        CONSTRAINT [PK_payroll_tax_brackets] PRIMARY KEY ([bracket_id]),
        CONSTRAINT [CK_payroll_tax_brackets_1] CHECK ([income_from] >= 0 AND ([income_to] IS NULL OR [income_to] > [income_from])),
        CONSTRAINT [CK_payroll_tax_brackets_2] CHECK ([tax_rate_percent] BETWEEN 0 AND 100),
        CONSTRAINT [CK_payroll_tax_brackets_3] CHECK ([effective_to] IS NULL OR [effective_to] >= [effective_from])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [hr].[positions] (
        [position_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [name] nvarchar(100) NOT NULL,
        [scope_tag] nvarchar(50) NULL,
        [status] nvarchar(20) NOT NULL DEFAULT N'active',
        CONSTRAINT [PK_positions] PRIMARY KEY ([position_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[procedure_services] (
        [service_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [service_code] nvarchar(30) NOT NULL,
        [service_name] nvarchar(200) NOT NULL,
        [category] nvarchar(100) NULL,
        [status] nvarchar(20) NULL DEFAULT ('active'),
        CONSTRAINT [PK_procedure_services] PRIMARY KEY ([service_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [iam].[users] (
        [user_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [username] nvarchar(50) NOT NULL,
        [normalized_username] nvarchar(50) NOT NULL,
        [email] nvarchar(100) NULL,
        [employee_id] uniqueidentifier NULL,
        [is_provisioned] bit NOT NULL,
        [security_version] int NOT NULL,
        [version] rowversion NOT NULL,
        [full_name] nvarchar(100) NULL,
        [role] nvarchar(30) NOT NULL,
        [account_status] nvarchar(20) NOT NULL DEFAULT N'active',
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_users] PRIMARY KEY ([user_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [attendance].[work_schedule_templates] (
        [template_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [name] nvarchar(100) NOT NULL,
        [shift_start] time NOT NULL,
        [shift_end] time NOT NULL,
        [break_minutes] int NULL DEFAULT (0),
        [standard_hours] decimal(4,2) NULL,
        [description] nvarchar(max) NULL,
        [status] nvarchar(20) NULL DEFAULT ('active'),
        CONSTRAINT [PK_work_schedule_templates] PRIMARY KEY ([template_id]),
        CONSTRAINT [CK_work_schedule_templates_1] CHECK ([break_minutes] >= 0)
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[staff_allowances] (
        [staff_allowance_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_id] uniqueidentifier NOT NULL,
        [allowance_id] uniqueidentifier NOT NULL,
        [value_type] nvarchar(20) NOT NULL,
        [amount_value] decimal(15,2) NOT NULL,
        [effective_from] date NOT NULL,
        [effective_to] date NULL,
        [status] nvarchar(20) NOT NULL DEFAULT ('active'),
        [approved_by] uniqueidentifier NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_staff_allowances] PRIMARY KEY ([staff_allowance_id]),
        CONSTRAINT [CK_staff_allowances_1] CHECK ([effective_to] IS NULL OR [effective_to] >= [effective_from]),
        CONSTRAINT [CK_staff_allowances_2] CHECK ([amount_value] >= 0),
        CONSTRAINT [FK_staff_allowances_allowance_types_allowance_id] FOREIGN KEY ([allowance_id]) REFERENCES [payroll].[allowance_types] ([allowance_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[payslips] (
        [payslip_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_id] uniqueidentifier NOT NULL,
        [staff_name] nvarchar(100) NULL,
        [department_id] uniqueidentifier NULL,
        [contract_id] uniqueidentifier NULL,
        [contract_type] nvarchar(50) NULL,
        [pay_month] nvarchar(7) NOT NULL,
        [work_days] decimal(5,2) NULL,
        [on_call_days] decimal(5,2) NULL,
        [maternity_leave_days] decimal(5,2) NULL DEFAULT (0),
        [base_pay] decimal(15,2) NULL DEFAULT (0),
        [allowance_total] decimal(15,2) NULL DEFAULT (0),
        [commission_total] decimal(15,2) NULL DEFAULT (0),
        [maternity_allowance] decimal(15,2) NULL DEFAULT (0),
        [gross_pay] decimal(15,2) NULL,
        [insurance_salary_base] decimal(15,2) NULL DEFAULT (0),
        [insurance_deduction] decimal(15,2) NULL DEFAULT (0),
        [dependent_count] int NULL DEFAULT (0),
        [personal_deduction] decimal(15,2) NULL DEFAULT (0),
        [dependent_deduction] decimal(15,2) NULL DEFAULT (0),
        [taxable_income] decimal(15,2) NULL DEFAULT (0),
        [tax_deduction] decimal(15,2) NULL DEFAULT (0),
        [other_deduction] decimal(15,2) NULL DEFAULT (0),
        [net_pay] decimal(15,2) NULL,
        [status] nvarchar(30) NULL DEFAULT ('draft'),
        [dept_approved_by] uniqueidentifier NULL,
        [dept_approved_at] datetime2(0) NULL,
        [dept_rejected_reason] nvarchar(max) NULL,
        [finalized_by] uniqueidentifier NULL,
        [finalized_at] datetime2(0) NULL,
        [payment_date] date NULL,
        [bank_export_id] uniqueidentifier NULL,
        [is_locked] bit NULL DEFAULT (0),
        [locked_at] datetime2(0) NULL,
        [created_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_payslips] PRIMARY KEY ([payslip_id]),
        CONSTRAINT [CK_payslips_1] CHECK ([pay_month] LIKE '[12][0-9][0-9][0-9]-[01][0-9]' AND TRY_CONVERT(date, [pay_month] + '-01', 23) IS NOT NULL),
        CONSTRAINT [FK_payslips_bank_exports_bank_export_id] FOREIGN KEY ([bank_export_id]) REFERENCES [payroll].[bank_exports] ([export_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [compliance].[cme_cycles] (
        [cycle_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [certificate_id] uniqueidentifier NOT NULL,
        [cycle_number] int NOT NULL,
        [cycle_start] date NOT NULL,
        [cycle_end] date NOT NULL,
        [required_credits] decimal(6,2) NOT NULL,
        [earned_credits] decimal(6,2) NULL DEFAULT (0),
        [status] nvarchar(20) NULL DEFAULT ('active'),
        CONSTRAINT [PK_cme_cycles] PRIMARY KEY ([cycle_id]),
        CONSTRAINT [CK_cme_cycles_1] CHECK ([cycle_end] >= [cycle_start]),
        CONSTRAINT [CK_cme_cycles_2] CHECK ([cycle_number] > 0 AND [required_credits] >= 0 AND [earned_credits] >= 0),
        CONSTRAINT [FK_cme_cycles_certificates_certificate_id] FOREIGN KEY ([certificate_id]) REFERENCES [compliance].[certificates] ([certificate_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [compliance].[compliance_scans] (
        [scan_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_id] uniqueidentifier NOT NULL,
        [department_id] uniqueidentifier NULL,
        [certificate_id] uniqueidentifier NULL,
        [scan_date] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        [expiry_date] date NULL,
        [days_remaining] int NULL,
        [cme_credits_earned] decimal(6,2) NULL,
        [cme_credits_needed] decimal(6,2) NULL,
        [compliance_status] nvarchar(30) NOT NULL,
        [alert_sent] bit NULL DEFAULT (0),
        [alert_sent_at] datetime2(0) NULL,
        CONSTRAINT [PK_compliance_scans] PRIMARY KEY ([scan_id]),
        CONSTRAINT [FK_compliance_scans_certificates_certificate_id] FOREIGN KEY ([certificate_id]) REFERENCES [compliance].[certificates] ([certificate_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [attendance].[attendance_records] (
        [attendance_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_id] uniqueidentifier NOT NULL,
        [staff_code] nvarchar(20) NOT NULL,
        [department_id] uniqueidentifier NULL,
        [import_id] uniqueidentifier NULL,
        [on_call_shift_id] uniqueidentifier NULL,
        [work_date] date NOT NULL,
        [shift_type] nvarchar(30) NULL,
        [check_in] datetime2(0) NULL,
        [check_out] datetime2(0) NULL,
        [actual_hours] decimal(5,2) NULL,
        [source] nvarchar(20) NULL DEFAULT ('fingerprint'),
        [validation_status] nvarchar(20) NULL DEFAULT ('pending'),
        [note] nvarchar(max) NULL,
        [reconciled_by] uniqueidentifier NULL,
        [reconciled_at] datetime2(0) NULL,
        [reconcile_note] nvarchar(max) NULL,
        [confirmed_by] uniqueidentifier NULL,
        [confirmed_at] datetime2(0) NULL,
        [payslip_id] uniqueidentifier NULL,
        [created_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_attendance_records] PRIMARY KEY ([attendance_id]),
        CONSTRAINT [CK_attendance_records_1] CHECK ([check_out] IS NULL OR [check_in] IS NULL OR [check_out] >= [check_in]),
        CONSTRAINT [CK_attendance_records_2] CHECK ([actual_hours] IS NULL OR [actual_hours] >= 0),
        CONSTRAINT [FK_attendance_records_attendance_imports_import_id] FOREIGN KEY ([import_id]) REFERENCES [attendance].[attendance_imports] ([import_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_attendance_records_on_call_shifts_on_call_shift_id] FOREIGN KEY ([on_call_shift_id]) REFERENCES [attendance].[on_call_shifts] ([shift_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[commission_rules] (
        [rule_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [service_id] uniqueidentifier NOT NULL,
        [role] nvarchar(50) NOT NULL,
        [value_type] nvarchar(20) NOT NULL,
        [commission_value] decimal(15,4) NOT NULL,
        [effective_from] date NOT NULL,
        [effective_to] date NULL,
        [status] nvarchar(20) NULL DEFAULT ('active'),
        [created_by] uniqueidentifier NULL,
        [created_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_commission_rules] PRIMARY KEY ([rule_id]),
        CONSTRAINT [CK_commission_rules_1] CHECK ([effective_to] IS NULL OR [effective_to] >= [effective_from]),
        CONSTRAINT [CK_commission_rules_2] CHECK ([commission_value] >= 0),
        CONSTRAINT [FK_commission_rules_procedure_services_service_id] FOREIGN KEY ([service_id]) REFERENCES [payroll].[procedure_services] ([service_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[procedure_slips] (
        [slip_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [service_id] uniqueidentifier NOT NULL,
        [department_id] uniqueidentifier NULL,
        [slip_number] nvarchar(50) NOT NULL,
        [procedure_date] date NOT NULL,
        [patient_code] nvarchar(50) NULL,
        [status] nvarchar(20) NULL DEFAULT ('pending'),
        [recorded_by] uniqueidentifier NULL,
        [verified_by] uniqueidentifier NULL,
        [verified_at] datetime2(0) NULL,
        [rejected_reason] nvarchar(max) NULL,
        [created_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_procedure_slips] PRIMARY KEY ([slip_id]),
        CONSTRAINT [FK_procedure_slips_procedure_services_service_id] FOREIGN KEY ([service_id]) REFERENCES [payroll].[procedure_services] ([service_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [iam].[credentials] (
        [user_id] uniqueidentifier NOT NULL,
        [password_hash] nvarchar(255) NOT NULL,
        [version] rowversion NOT NULL,
        [failed_login_count] int NOT NULL,
        [locked_until] datetime2(0) NULL,
        [last_login] datetime2(0) NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_credentials] PRIMARY KEY ([user_id]),
        CONSTRAINT [FK_credentials_users_user_id] FOREIGN KEY ([user_id]) REFERENCES [iam].[users] ([user_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [iam].[system_policies] (
        [policy_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [policy_key] nvarchar(100) NOT NULL,
        [policy_value] nvarchar(500) NOT NULL,
        [value_type] nvarchar(20) NULL DEFAULT ('string'),
        [description] nvarchar(max) NULL,
        [updated_by] uniqueidentifier NULL,
        [updated_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_system_policies] PRIMARY KEY ([policy_id]),
        CONSTRAINT [FK_system_policies_users_updated_by] FOREIGN KEY ([updated_by]) REFERENCES [iam].[users] ([user_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[complaints] (
        [complaint_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_id] uniqueidentifier NOT NULL,
        [department_id] uniqueidentifier NULL,
        [payslip_id] uniqueidentifier NULL,
        [inquiry_type] nvarchar(30) NOT NULL,
        [subject] nvarchar(200) NOT NULL,
        [description] nvarchar(max) NOT NULL,
        [response] nvarchar(max) NULL,
        [replied_by] uniqueidentifier NULL,
        [replied_at] datetime2(0) NULL,
        [status] nvarchar(20) NULL DEFAULT ('open'),
        [submitted_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        [resolved_at] datetime2(0) NULL,
        CONSTRAINT [PK_complaints] PRIMARY KEY ([complaint_id]),
        CONSTRAINT [FK_complaints_payslips_payslip_id] FOREIGN KEY ([payslip_id]) REFERENCES [payroll].[payslips] ([payslip_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[payslip_allowances] (
        [id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [payslip_id] uniqueidentifier NOT NULL,
        [allowance_id] uniqueidentifier NULL,
        [name] nvarchar(100) NOT NULL,
        [amount] decimal(15,2) NOT NULL,
        CONSTRAINT [PK_payslip_allowances] PRIMARY KEY ([id]),
        CONSTRAINT [FK_payslip_allowances_allowance_types_allowance_id] FOREIGN KEY ([allowance_id]) REFERENCES [payroll].[allowance_types] ([allowance_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_payslip_allowances_payslips_payslip_id] FOREIGN KEY ([payslip_id]) REFERENCES [payroll].[payslips] ([payslip_id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[payslip_deductions] (
        [payslip_deduction_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [payslip_id] uniqueidentifier NOT NULL,
        [deduction_type] nvarchar(30) NOT NULL,
        [deduction_name] nvarchar(100) NOT NULL,
        [calculation_base] decimal(15,2) NOT NULL DEFAULT (0),
        [rate_percent] decimal(7,4) NULL,
        [amount] decimal(15,2) NOT NULL DEFAULT (0),
        [payer] nvarchar(20) NOT NULL DEFAULT ('employee'),
        [config_reference_id] uniqueidentifier NULL,
        [notes] nvarchar(max) NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_payslip_deductions] PRIMARY KEY ([payslip_deduction_id]),
        CONSTRAINT [FK_payslip_deductions_payslips_payslip_id] FOREIGN KEY ([payslip_id]) REFERENCES [payroll].[payslips] ([payslip_id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [compliance].[cme_records] (
        [cme_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [certificate_id] uniqueidentifier NOT NULL,
        [cme_cycle_id] uniqueidentifier NULL,
        [course_name] nvarchar(200) NOT NULL,
        [provider] nvarchar(200) NULL,
        [completed_date] date NOT NULL,
        [credits] decimal(5,2) NOT NULL,
        [file_url] nvarchar(500) NULL,
        [verified] bit NULL DEFAULT (0),
        [verified_by] uniqueidentifier NULL,
        [verified_at] datetime2(0) NULL,
        [created_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_cme_records] PRIMARY KEY ([cme_id]),
        CONSTRAINT [CK_cme_records_1] CHECK ([credits] >= 0),
        CONSTRAINT [FK_cme_records_certificates_certificate_id] FOREIGN KEY ([certificate_id]) REFERENCES [compliance].[certificates] ([certificate_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_cme_records_cme_cycles_cme_cycle_id] FOREIGN KEY ([cme_cycle_id]) REFERENCES [compliance].[cme_cycles] ([cycle_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[procedure_assignments] (
        [assignment_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [slip_id] uniqueidentifier NOT NULL,
        [staff_id] uniqueidentifier NOT NULL,
        [role] nvarchar(50) NOT NULL,
        [rule_id] uniqueidentifier NULL,
        [commission_amount] decimal(15,2) NULL,
        [payslip_id] uniqueidentifier NULL,
        [status] nvarchar(20) NULL DEFAULT ('pending'),
        CONSTRAINT [PK_procedure_assignments] PRIMARY KEY ([assignment_id]),
        CONSTRAINT [FK_procedure_assignments_commission_rules_rule_id] FOREIGN KEY ([rule_id]) REFERENCES [payroll].[commission_rules] ([rule_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_procedure_assignments_payslips_payslip_id] FOREIGN KEY ([payslip_id]) REFERENCES [payroll].[payslips] ([payslip_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_procedure_assignments_procedure_slips_slip_id] FOREIGN KEY ([slip_id]) REFERENCES [payroll].[procedure_slips] ([slip_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [iam].[password_reset_tokens] (
        [id] uniqueidentifier NOT NULL,
        [user_id] uniqueidentifier NOT NULL,
        [token_hash] nvarchar(64) NOT NULL,
        [password_stamp] nvarchar(64) NOT NULL,
        [email] nvarchar(100) NOT NULL,
        [created_at] datetime2(0) NOT NULL,
        [expires_at] datetime2(0) NOT NULL,
        [used_at] datetime2(0) NULL,
        [attempts] int NOT NULL,
        [max_attempts] int NOT NULL,
        [code_length] int NOT NULL,
        CONSTRAINT [PK_password_reset_tokens] PRIMARY KEY ([id]),
        CONSTRAINT [FK_password_reset_tokens_credentials_user_id] FOREIGN KEY ([user_id]) REFERENCES [iam].[credentials] ([user_id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [iam].[refresh_tokens] (
        [token_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [user_id] uniqueidentifier NOT NULL,
        [account_version] int NOT NULL,
        [token_hash] nvarchar(255) NOT NULL,
        [device_info] nvarchar(200) NULL,
        [expires_at] datetime2(0) NOT NULL,
        [revoked] bit NOT NULL,
        [revoked_at] datetime2(0) NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_refresh_tokens] PRIMARY KEY ([token_id]),
        CONSTRAINT [FK_refresh_tokens_credentials_user_id] FOREIGN KEY ([user_id]) REFERENCES [iam].[credentials] ([user_id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [payroll].[complaint_attachments] (
        [attachment_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [complaint_id] uniqueidentifier NOT NULL,
        [file_url] nvarchar(500) NOT NULL,
        [file_name] nvarchar(255) NULL,
        [uploaded_by] uniqueidentifier NOT NULL,
        [uploaded_at] datetime2(0) NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_complaint_attachments] PRIMARY KEY ([attachment_id]),
        CONSTRAINT [FK_complaint_attachments_complaints_complaint_id] FOREIGN KEY ([complaint_id]) REFERENCES [payroll].[complaints] ([complaint_id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [hr].[contracts] (
        [contract_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_id] uniqueidentifier NOT NULL,
        [contract_code] nvarchar(30) NULL,
        [contract_type] nvarchar(50) NOT NULL,
        [daily_rate] decimal(15,2) NOT NULL,
        [effective_from] date NOT NULL,
        [effective_to] date NULL,
        [is_insurance_eligible] bit NOT NULL DEFAULT CAST(1 AS bit),
        [insurance_salary_basis] decimal(15,2) NULL,
        [status] nvarchar(20) NOT NULL DEFAULT N'active',
        [file_url] nvarchar(500) NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_contracts] PRIMARY KEY ([contract_id]),
        CONSTRAINT [CK_contracts_1] CHECK ([effective_to] IS NULL OR [effective_to] >= [effective_from]),
        CONSTRAINT [CK_contracts_2] CHECK ([daily_rate] >= 0 AND ([insurance_salary_basis] IS NULL OR [insurance_salary_basis] >= 0))
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [hr].[degrees] (
        [degree_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_id] uniqueidentifier NOT NULL,
        [degree_type] nvarchar(50) NULL,
        [degree_name] nvarchar(200) NULL,
        [issued_by] nvarchar(200) NULL,
        [issued_at] date NULL,
        [file_url] nvarchar(500) NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_degrees] PRIMARY KEY ([degree_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [hr].[departments] (
        [department_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [dept_code] nvarchar(20) NOT NULL,
        [name] nvarchar(100) NOT NULL,
        [manager_id] uniqueidentifier NULL,
        [status] nvarchar(20) NOT NULL DEFAULT N'active',
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_departments] PRIMARY KEY ([department_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE TABLE [hr].[staff] (
        [staff_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [user_id] uniqueidentifier NULL,
        [staff_code] nvarchar(20) NOT NULL,
        [device_enroll_id] nvarchar(50) NULL,
        [full_name] nvarchar(100) NOT NULL,
        [date_of_birth] date NULL,
        [gender] nvarchar(10) NULL,
        [phone] nvarchar(20) NULL,
        [email] nvarchar(100) NULL,
        [id_card_number] nvarchar(20) NULL,
        [avatar_url] nvarchar(500) NULL,
        [department_id] uniqueidentifier NULL,
        [position_id] uniqueidentifier NULL,
        [scope_of_practice] nvarchar(200) NULL,
        [date_joined] date NOT NULL,
        [date_left] date NULL,
        [dependent_count] int NOT NULL,
        [status] nvarchar(20) NOT NULL DEFAULT N'active',
        [created_by] uniqueidentifier NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_staff] PRIMARY KEY ([staff_id]),
        CONSTRAINT [CK_staff_1] CHECK ([date_left] IS NULL OR [date_left] >= [date_joined]),
        CONSTRAINT [CK_staff_2] CHECK ([dependent_count] >= 0),
        CONSTRAINT [FK_staff_departments_department_id] FOREIGN KEY ([department_id]) REFERENCES [hr].[departments] ([department_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_staff_positions_position_id] FOREIGN KEY ([position_id]) REFERENCES [hr].[positions] ([position_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_allowance_types_code] ON [payroll].[allowance_types] ([code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_attendance_records_import_id] ON [attendance].[attendance_records] ([import_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_attendance_records_on_call_shift_id] ON [attendance].[attendance_records] ([on_call_shift_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_attendance_records_staff_code_work_date] ON [attendance].[attendance_records] ([staff_code], [work_date]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_attendance_records_staff_id_work_date_shift_type] ON [attendance].[attendance_records] ([staff_id], [work_date], [shift_type]) WHERE [shift_type] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_attendance_records_work_date] ON [attendance].[attendance_records] ([work_date], [department_id], [validation_status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_certificates_certificate_number] ON [compliance].[certificates] ([certificate_number]) WHERE [certificate_number] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_certificates_expiry_date] ON [compliance].[certificates] ([expiry_date], [status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_cme_cycles_certificate_id_cycle_number] ON [compliance].[cme_cycles] ([certificate_id], [cycle_number]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_cme_cycles_cycle_end] ON [compliance].[cme_cycles] ([cycle_end], [status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_cme_records_certificate_id] ON [compliance].[cme_records] ([certificate_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_cme_records_cme_cycle_id] ON [compliance].[cme_records] ([cme_cycle_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_commission_rules_service_id] ON [payroll].[commission_rules] ([service_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_complaint_attachments_complaint_id] ON [payroll].[complaint_attachments] ([complaint_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_complaints_payslip_id] ON [payroll].[complaints] ([payslip_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_compliance_scans_certificate_id] ON [compliance].[compliance_scans] ([certificate_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_contracts_contract_code] ON [hr].[contracts] ([contract_code]) WHERE [contract_code] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_contracts_staff_id] ON [hr].[contracts] ([staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_degrees_staff_id] ON [hr].[degrees] ([staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_departments_dept_code] ON [hr].[departments] ([dept_code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_departments_manager_id] ON [hr].[departments] ([manager_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_departments_name] ON [hr].[departments] ([name]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_monthly_timesheets_pay_month] ON [attendance].[monthly_timesheets] ([pay_month]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_notifications_recipient_unread] ON [notification].[notifications] ([recipient_id], [is_read], [created_at] DESC);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_password_reset_tokens_token_hash] ON [iam].[password_reset_tokens] ([token_hash]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_password_reset_tokens_user_id] ON [iam].[password_reset_tokens] ([user_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_payroll_locks_pay_month] ON [payroll].[payroll_locks] ([pay_month]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_payslip_allowances_allowance_id] ON [payroll].[payslip_allowances] ([allowance_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_payslip_allowances_payslip_id] ON [payroll].[payslip_allowances] ([payslip_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_payslip_deductions_payslip] ON [payroll].[payslip_deductions] ([payslip_id], [deduction_type]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_payslips_bank_export_id] ON [payroll].[payslips] ([bank_export_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_payslips_pay_month_status] ON [payroll].[payslips] ([pay_month], [status], [department_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_payslips_staff_id_pay_month] ON [payroll].[payslips] ([staff_id], [pay_month]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_positions_name] ON [hr].[positions] ([name]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_procedure_assignments_payslip_id] ON [payroll].[procedure_assignments] ([payslip_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_procedure_assignments_rule_id] ON [payroll].[procedure_assignments] ([rule_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_procedure_assignments_slip_id] ON [payroll].[procedure_assignments] ([slip_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_procedure_services_service_code] ON [payroll].[procedure_services] ([service_code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_procedure_slips_service_id] ON [payroll].[procedure_slips] ([service_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_procedure_slips_slip_number] ON [payroll].[procedure_slips] ([slip_number]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_refresh_tokens_token_hash] ON [iam].[refresh_tokens] ([token_hash]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_refresh_tokens_user_id] ON [iam].[refresh_tokens] ([user_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_staff_department_id] ON [hr].[staff] ([department_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_staff_device_enroll_id] ON [hr].[staff] ([device_enroll_id]) WHERE [device_enroll_id] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_staff_email] ON [hr].[staff] ([email]) WHERE [email] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_staff_id_card_number] ON [hr].[staff] ([id_card_number]) WHERE [id_card_number] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_staff_position_id] ON [hr].[staff] ([position_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_staff_staff_code] ON [hr].[staff] ([staff_code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_staff_user_id] ON [hr].[staff] ([user_id]) WHERE [user_id] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_staff_allowances_allowance_id] ON [payroll].[staff_allowances] ([allowance_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_staff_allowances_staff_effective] ON [payroll].[staff_allowances] ([staff_id], [status], [effective_from], [effective_to]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_system_policies_policy_key] ON [iam].[system_policies] ([policy_key]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE INDEX [IX_system_policies_updated_by] ON [iam].[system_policies] ([updated_by]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_users_email] ON [iam].[users] ([email]) WHERE [email] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_users_employee_id] ON [iam].[users] ([employee_id]) WHERE [employee_id] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_users_normalized_username] ON [iam].[users] ([normalized_username]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_users_username] ON [iam].[users] ([username]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    ALTER TABLE [hr].[contracts] ADD CONSTRAINT [FK_contracts_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [hr].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    ALTER TABLE [hr].[degrees] ADD CONSTRAINT [FK_degrees_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [hr].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    ALTER TABLE [hr].[departments] ADD CONSTRAINT [FK_departments_staff_manager_id] FOREIGN KEY ([manager_id]) REFERENCES [hr].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023105410_InitialApplication'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261023105410_InitialApplication', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [iam].[password_reset_tokens] DROP CONSTRAINT [FK_password_reset_tokens_credentials_user_id];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [iam].[refresh_tokens] DROP CONSTRAINT [FK_refresh_tokens_credentials_user_id];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    DROP INDEX [IX_users_employee_id] ON [iam].[users];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    DROP INDEX [IX_staff_user_id] ON [hr].[staff];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [attendance].[work_schedule_templates];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [iam].[users];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [iam].[system_policies];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[staff_allowances];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [hr].[staff];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [iam].[refresh_tokens];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[procedure_slips];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[procedure_services];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[procedure_assignments];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [hr].[positions];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[payslips];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[payslip_deductions];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[payslip_allowances];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[payroll_tax_brackets];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[payroll_locks];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[payroll_insurance_configs];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [iam].[password_reset_tokens];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [attendance].[on_call_shifts];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [notification].[notifications];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [attendance].[monthly_timesheets];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[maternity_cases];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [attendance].[leave_requests];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [hr].[departments];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [hr].[degrees];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [hr].[contracts];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [compliance].[compliance_scans];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[complaints];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[complaint_attachments];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[commission_rules];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [compliance].[cme_records];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [compliance].[cme_cycles];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [compliance].[certificates];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[bank_exports];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [iam].[audit_logs];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [attendance].[attendance_records];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [attendance].[attendance_imports];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER SCHEMA [dbo] TRANSFER [payroll].[allowance_types];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[users] ADD [failed_login_count] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[users] ADD [last_login] datetime2(0) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[users] ADD [locked_until] datetime2(0) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[users] ADD [password_hash] nvarchar(255) NOT NULL DEFAULT N'';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    IF EXISTS (SELECT 1 FROM dbo.users u LEFT JOIN iam.credentials c ON c.user_id=u.user_id
               WHERE u.is_provisioned=1 AND c.user_id IS NULL)
        THROW 51100, 'A provisioned account has no credential. Resolve before migrating.', 1;
    IF EXISTS (SELECT 1 FROM dbo.users u LEFT JOIN dbo.staff s ON s.staff_id=u.employee_id
               WHERE u.employee_id IS NOT NULL AND s.staff_id IS NULL)
        THROW 51101, 'An account references a missing staff profile.', 1;
    IF EXISTS (SELECT 1 FROM dbo.staff s LEFT JOIN dbo.users u ON u.user_id=s.user_id
               WHERE s.user_id IS NOT NULL AND u.user_id IS NULL)
        THROW 51102, 'A staff profile references a missing account.', 1;
    IF EXISTS (SELECT 1 FROM dbo.staff s JOIN dbo.users u ON u.employee_id=s.staff_id
               WHERE s.user_id IS NOT NULL AND s.user_id<>u.user_id)
        THROW 51103, 'Conflicting staff/account links. Migration cancelled.', 1;
    IF EXISTS (SELECT 1 FROM dbo.staff s JOIN dbo.users u ON u.user_id=s.user_id
               WHERE u.employee_id IS NOT NULL AND u.employee_id<>s.staff_id)
        THROW 51104, 'An account is linked to two staff profiles.', 1;

    UPDATE u SET password_hash=c.password_hash, failed_login_count=c.failed_login_count,
        locked_until=c.locked_until, last_login=c.last_login
    FROM dbo.users u JOIN iam.credentials c ON c.user_id=u.user_id;
    IF EXISTS (SELECT 1 FROM iam.credentials c LEFT JOIN dbo.users u ON u.user_id=c.user_id
               WHERE u.user_id IS NULL OR CONVERT(varbinary(max),u.password_hash)<>CONVERT(varbinary(max),c.password_hash))
        THROW 51105, 'Password hash verification failed.', 1;

    UPDATE s SET user_id=u.user_id FROM dbo.staff s JOIN dbo.users u ON u.employee_id=s.staff_id;
    IF EXISTS (SELECT user_id FROM dbo.staff WHERE user_id IS NOT NULL GROUP BY user_id HAVING COUNT(*)>1)
        THROW 51106, 'Duplicate staff/account links.', 1;
    IF EXISTS (SELECT 1 FROM dbo.staff s JOIN dbo.users u ON u.email=s.email WHERE s.user_id IS NULL AND s.email IS NOT NULL)
        THROW 51107, 'Unlinked staff email conflicts with an existing account. Link it explicitly first.', 1;

    DECLARE @pending TABLE(staff_id uniqueidentifier PRIMARY KEY, user_id uniqueidentifier NOT NULL);
    INSERT INTO @pending SELECT staff_id,NEWID() FROM dbo.staff WHERE user_id IS NULL;
    INSERT INTO dbo.users(user_id,username,normalized_username,password_hash,email,full_name,role,account_status,
        is_provisioned,security_version,failed_login_count,created_at,updated_at)
    SELECT p.user_id,'pending_'+REPLACE(CONVERT(nvarchar(36),p.user_id),'-',''),
        UPPER('pending_'+REPLACE(CONVERT(nvarchar(36),p.user_id),'-','')),
        '',s.email,s.full_name,'employee','inactive',0,0,0,SYSUTCDATETIME(),SYSUTCDATETIME()
    FROM @pending p JOIN dbo.staff s ON s.staff_id=p.staff_id;
    UPDATE s SET user_id=p.user_id FROM dbo.staff s JOIN @pending p ON p.staff_id=s.staff_id;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    DECLARE @var0 sysname;
    SELECT @var0 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[dbo].[users]') AND [c].[name] = N'employee_id');
    IF @var0 IS NOT NULL EXEC(N'ALTER TABLE [dbo].[users] DROP CONSTRAINT [' + @var0 + '];');
    ALTER TABLE [dbo].[users] DROP COLUMN [employee_id];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    DROP TABLE [iam].[credentials];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    DECLARE @var1 sysname;
    SELECT @var1 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[dbo].[staff]') AND [c].[name] = N'user_id');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [dbo].[staff] DROP CONSTRAINT [' + @var1 + '];');
    ALTER TABLE [dbo].[staff] ALTER COLUMN [user_id] uniqueidentifier NOT NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[attendance_records] ADD [device_enroll_id] nvarchar(50) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE UNIQUE INDEX [IX_staff_user_id] ON [dbo].[staff] ([user_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[password_reset_tokens] ADD CONSTRAINT [FK_password_reset_tokens_users_user_id] FOREIGN KEY ([user_id]) REFERENCES [dbo].[users] ([user_id]) ON DELETE CASCADE;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[refresh_tokens] ADD CONSTRAINT [FK_refresh_tokens_users_user_id] FOREIGN KEY ([user_id]) REFERENCES [dbo].[users] ([user_id]) ON DELETE CASCADE;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[staff] ADD CONSTRAINT [FK_staff_users_user_id] FOREIGN KEY ([user_id]) REFERENCES [dbo].[users] ([user_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_staff_created_by] ON [dbo].[staff] ([created_by]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_procedure_slips_department_id] ON [dbo].[procedure_slips] ([department_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_procedure_assignments_staff_id] ON [dbo].[procedure_assignments] ([staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_payslips_contract_id] ON [dbo].[payslips] ([contract_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_on_call_shifts_department_id] ON [dbo].[on_call_shifts] ([department_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_on_call_shifts_staff_id] ON [dbo].[on_call_shifts] ([staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_monthly_timesheets_locked_by] ON [dbo].[monthly_timesheets] ([locked_by]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_maternity_cases_leave_request_id] ON [dbo].[maternity_cases] ([leave_request_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_maternity_cases_staff_id] ON [dbo].[maternity_cases] ([staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_leave_requests_department_id] ON [dbo].[leave_requests] ([department_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_leave_requests_staff_id] ON [dbo].[leave_requests] ([staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_compliance_scans_staff_id] ON [dbo].[compliance_scans] ([staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_complaints_staff_id] ON [dbo].[complaints] ([staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_certificates_staff_id] ON [dbo].[certificates] ([staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_bank_exports_exported_by] ON [dbo].[bank_exports] ([exported_by]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_attendance_records_department_id] ON [dbo].[attendance_records] ([department_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    CREATE INDEX [IX_attendance_imports_imported_by] ON [dbo].[attendance_imports] ([imported_by]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[attendance_imports] ADD CONSTRAINT [FK_attendance_imports_users_imported_by] FOREIGN KEY ([imported_by]) REFERENCES [dbo].[users] ([user_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[attendance_records] ADD CONSTRAINT [FK_attendance_records_departments_department_id] FOREIGN KEY ([department_id]) REFERENCES [dbo].[departments] ([department_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[attendance_records] ADD CONSTRAINT [FK_attendance_records_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[bank_exports] ADD CONSTRAINT [FK_bank_exports_users_exported_by] FOREIGN KEY ([exported_by]) REFERENCES [dbo].[users] ([user_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[certificates] ADD CONSTRAINT [FK_certificates_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[complaints] ADD CONSTRAINT [FK_complaints_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[compliance_scans] ADD CONSTRAINT [FK_compliance_scans_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[leave_requests] ADD CONSTRAINT [FK_leave_requests_departments_department_id] FOREIGN KEY ([department_id]) REFERENCES [dbo].[departments] ([department_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[leave_requests] ADD CONSTRAINT [FK_leave_requests_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[maternity_cases] ADD CONSTRAINT [FK_maternity_cases_leave_requests_leave_request_id] FOREIGN KEY ([leave_request_id]) REFERENCES [dbo].[leave_requests] ([request_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[maternity_cases] ADD CONSTRAINT [FK_maternity_cases_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[monthly_timesheets] ADD CONSTRAINT [FK_monthly_timesheets_users_locked_by] FOREIGN KEY ([locked_by]) REFERENCES [dbo].[users] ([user_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[notifications] ADD CONSTRAINT [FK_notifications_users_recipient_id] FOREIGN KEY ([recipient_id]) REFERENCES [dbo].[users] ([user_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[on_call_shifts] ADD CONSTRAINT [FK_on_call_shifts_departments_department_id] FOREIGN KEY ([department_id]) REFERENCES [dbo].[departments] ([department_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[on_call_shifts] ADD CONSTRAINT [FK_on_call_shifts_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[payslips] ADD CONSTRAINT [FK_payslips_contracts_contract_id] FOREIGN KEY ([contract_id]) REFERENCES [dbo].[contracts] ([contract_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[payslips] ADD CONSTRAINT [FK_payslips_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[procedure_assignments] ADD CONSTRAINT [FK_procedure_assignments_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[procedure_slips] ADD CONSTRAINT [FK_procedure_slips_departments_department_id] FOREIGN KEY ([department_id]) REFERENCES [dbo].[departments] ([department_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[staff] ADD CONSTRAINT [FK_staff_users_created_by] FOREIGN KEY ([created_by]) REFERENCES [dbo].[users] ([user_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    ALTER TABLE [dbo].[staff_allowances] ADD CONSTRAINT [FK_staff_allowances_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261026144143_AlignSchemaVersion2'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261026144143_AlignSchemaVersion2', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[contracts] DROP CONSTRAINT [CK_contracts_2];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[staff_allowances] ADD [calc_method] nvarchar(30) NULL DEFAULT ('fixed');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[staff] ADD [is_union_member] bit NOT NULL DEFAULT CAST(1 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[staff] ADD [site_id] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[procedure_slips] ADD [charged_amount] decimal(15,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[procedure_slips] ADD [direct_cost] decimal(15,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[procedure_slips] ADD [duration_hours] decimal(4,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[procedure_slips] ADD [indicating_staff_id] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[procedure_slips] ADD [is_after_hours] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[procedure_services] ADD [base_price] decimal(15,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[contracts] ADD [monthly_salary] decimal(15,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[contracts] ADD [salary_type] nvarchar(20) NOT NULL DEFAULT N'daily';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[contracts] ADD [standard_working_days] decimal(5,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[contracts] ADD [tax_method] nvarchar(20) NOT NULL DEFAULT N'progressive';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    DECLARE @var2 sysname;
    SELECT @var2 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[dbo].[commission_rules]') AND [c].[name] = N'service_id');
    IF @var2 IS NOT NULL EXEC(N'ALTER TABLE [dbo].[commission_rules] DROP CONSTRAINT [' + @var2 + '];');
    ALTER TABLE [dbo].[commission_rules] ALTER COLUMN [service_id] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[commission_rules] ADD [position_id] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[commission_rules] ADD [service_category] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[commission_rules] ADD [time_condition] nvarchar(20) NOT NULL DEFAULT ('all');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[allowance_types] ADD [default_calc_method] nvarchar(30) NOT NULL DEFAULT ('fixed');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[allowance_types] ADD [min_service_years] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    CREATE TABLE [dbo].[contract_salary_histories] (
        [history_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [contract_id] uniqueidentifier NOT NULL,
        [salary_type] nvarchar(20) NOT NULL,
        [daily_rate] decimal(15,2) NOT NULL,
        [monthly_salary] decimal(15,2) NULL,
        [insurance_salary_basis] decimal(15,2) NULL,
        [standard_working_days] decimal(5,2) NULL,
        [tax_method] nvarchar(20) NOT NULL,
        [effective_from] date NOT NULL,
        [effective_to] date NULL,
        [note] nvarchar(500) NULL,
        [created_by] uniqueidentifier NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_contract_salary_histories] PRIMARY KEY ([history_id]),
        CONSTRAINT [CK_contract_salary_histories_1] CHECK ([effective_to] IS NULL OR [effective_to] >= [effective_from]),
        CONSTRAINT [FK_contract_salary_histories_contracts_contract_id] FOREIGN KEY ([contract_id]) REFERENCES [dbo].[contracts] ([contract_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN


    IF OBJECT_ID('dbo.leave_types', 'U') IS NULL

    BEGIN

        CREATE TABLE [dbo].[leave_types] (

            [leave_type_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),

            [code] nvarchar(50) NOT NULL,

            [name] nvarchar(100) NOT NULL,

            [description] nvarchar(255) NULL,

            [is_paid] bit NOT NULL DEFAULT CAST(1 AS bit),

            [status] nvarchar(20) NOT NULL DEFAULT ('active'),

            [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),

            [updated_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),

            CONSTRAINT [PK_leave_types] PRIMARY KEY ([leave_type_id])

        );

    END
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    CREATE TABLE [dbo].[payroll_rate_configs] (
        [config_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [code] nvarchar(50) NOT NULL,
        [position_id] uniqueidentifier NULL,
        [staff_id] uniqueidentifier NULL,
        [rate_value] decimal(15,4) NOT NULL,
        [unit] nvarchar(20) NOT NULL,
        [description] nvarchar(255) NULL,
        [effective_from] date NOT NULL,
        [effective_to] date NULL,
        [status] nvarchar(20) NOT NULL DEFAULT ('active'),
        [created_by] uniqueidentifier NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_payroll_rate_configs] PRIMARY KEY ([config_id]),
        CONSTRAINT [CK_payroll_rate_configs_1] CHECK ([effective_to] IS NULL OR [effective_to] >= [effective_from]),
        CONSTRAINT [CK_payroll_rate_configs_2] CHECK ([rate_value] >= 0),
        CONSTRAINT [FK_payroll_rate_configs_positions_position_id] FOREIGN KEY ([position_id]) REFERENCES [dbo].[positions] ([position_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_payroll_rate_configs_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    CREATE TABLE [dbo].[sites] (
        [site_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [site_code] nvarchar(20) NOT NULL,
        [name] nvarchar(100) NOT NULL,
        [address] nvarchar(255) NULL,
        [status] nvarchar(20) NOT NULL DEFAULT N'active',
        CONSTRAINT [PK_sites] PRIMARY KEY ([site_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    CREATE TABLE [dbo].[staff_commission_overrides] (
        [override_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_id] uniqueidentifier NOT NULL,
        [service_id] uniqueidentifier NULL,
        [service_category] nvarchar(100) NULL,
        [role] nvarchar(50) NOT NULL,
        [value_type] nvarchar(20) NOT NULL,
        [time_condition] nvarchar(20) NOT NULL DEFAULT ('all'),
        [commission_value] decimal(15,4) NOT NULL,
        [effective_from] date NOT NULL,
        [effective_to] date NULL,
        [status] nvarchar(20) NOT NULL DEFAULT ('active'),
        [created_by] uniqueidentifier NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_staff_commission_overrides] PRIMARY KEY ([override_id]),
        CONSTRAINT [CK_staff_commission_overrides_1] CHECK ([effective_to] IS NULL OR [effective_to] >= [effective_from]),
        CONSTRAINT [CK_staff_commission_overrides_2] CHECK ([commission_value] >= 0),
        CONSTRAINT [CK_staff_commission_overrides_3] CHECK ([service_id] IS NOT NULL OR [service_category] IS NOT NULL),
        CONSTRAINT [FK_staff_commission_overrides_procedure_services_service_id] FOREIGN KEY ([service_id]) REFERENCES [dbo].[procedure_services] ([service_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_staff_commission_overrides_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    CREATE INDEX [IX_staff_site_id] ON [dbo].[staff] ([site_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    CREATE INDEX [IX_procedure_slips_indicating_staff_id] ON [dbo].[procedure_slips] ([indicating_staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    EXEC(N'ALTER TABLE [dbo].[contracts] ADD CONSTRAINT [CK_contracts_2] CHECK ([daily_rate] >= 0 AND ([monthly_salary] IS NULL OR [monthly_salary] >= 0) AND ([insurance_salary_basis] IS NULL OR [insurance_salary_basis] >= 0))');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    CREATE INDEX [IX_commission_rules_position_id] ON [dbo].[commission_rules] ([position_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    EXEC(N'ALTER TABLE [dbo].[commission_rules] ADD CONSTRAINT [CK_commission_rules_3] CHECK ([service_id] IS NOT NULL OR [service_category] IS NOT NULL)');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    CREATE INDEX [IX_contract_salary_histories_contract_id_effective_from] ON [dbo].[contract_salary_histories] ([contract_id], [effective_from]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN


    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_leave_types_code')

    BEGIN

        CREATE UNIQUE INDEX [IX_leave_types_code] ON [dbo].[leave_types] ([code]);

    END
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    CREATE INDEX [IX_payroll_rate_configs_position_id] ON [dbo].[payroll_rate_configs] ([position_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    CREATE INDEX [IX_payroll_rate_configs_staff_id] ON [dbo].[payroll_rate_configs] ([staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    CREATE UNIQUE INDEX [IX_sites_site_code] ON [dbo].[sites] ([site_code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    CREATE INDEX [IX_staff_commission_overrides_service_id] ON [dbo].[staff_commission_overrides] ([service_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    CREATE INDEX [IX_staff_commission_overrides_staff_id] ON [dbo].[staff_commission_overrides] ([staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[commission_rules] ADD CONSTRAINT [FK_commission_rules_positions_position_id] FOREIGN KEY ([position_id]) REFERENCES [dbo].[positions] ([position_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[procedure_slips] ADD CONSTRAINT [FK_procedure_slips_staff_indicating_staff_id] FOREIGN KEY ([indicating_staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    ALTER TABLE [dbo].[staff] ADD CONSTRAINT [FK_staff_sites_site_id] FOREIGN KEY ([site_id]) REFERENCES [dbo].[sites] ([site_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN




    -- 1. Sites



    IF NOT EXISTS (SELECT 1 FROM dbo.sites WHERE site_code = 'CS1')



    BEGIN



        INSERT INTO dbo.sites (site_id, site_code, name, address, status)



        VALUES (NEWID(), 'CS1', N'Cơ sở 1 - Phòng khám Đa khoa Việt Nhật', N'Cơ sở chính', 'active');



    END







    IF NOT EXISTS (SELECT 1 FROM dbo.sites WHERE site_code = 'CS2')



    BEGIN



        INSERT INTO dbo.sites (site_id, site_code, name, address, status)



        VALUES (NEWID(), 'CS2', N'Cơ sở 2', N'Cơ sở 2', 'active');



    END







    -- 2. Backfill staff site_id and is_union_member



    DECLARE @cs1Id uniqueidentifier;



    SELECT @cs1Id = site_id FROM dbo.sites WHERE site_code = 'CS1';







    UPDATE dbo.staff



    SET site_id = @cs1Id



    WHERE site_id IS NULL;







    UPDATE dbo.staff



    SET is_union_member = 1



    WHERE is_union_member IS NULL;







    -- 3. Backfill contracts (salary_type, monthly_salary, standard_working_days, tax_method)



    UPDATE dbo.contracts



    SET salary_type = ISNULL(salary_type, 'daily'),



        standard_working_days = ISNULL(standard_working_days, 26),



        monthly_salary = ISNULL(monthly_salary, daily_rate * ISNULL(standard_working_days, 26)),



        tax_method = ISNULL(tax_method, 'progressive');







    -- Insert initial salary history for existing contracts if not present



    INSERT INTO dbo.contract_salary_histories (history_id, contract_id, salary_type, daily_rate, monthly_salary, standard_working_days, insurance_salary_basis, tax_method, effective_from, effective_to, note, created_at)



    SELECT NEWID(), c.contract_id, c.salary_type, c.daily_rate, c.monthly_salary, c.standard_working_days, c.insurance_salary_basis, c.tax_method, c.effective_from, c.effective_to, N'Khởi tạo từ hợp đồng hiện tại', SYSUTCDATETIME()



    FROM dbo.contracts c



    WHERE NOT EXISTS (



        SELECT 1 FROM dbo.contract_salary_histories h WHERE h.contract_id = c.contract_id



    );







    -- 4. Payroll rate configs



    DECLARE @bsPosId uniqueidentifier;



    SELECT TOP 1 @bsPosId = position_id FROM dbo.positions WHERE name LIKE N'%Bác sĩ%' OR scope_tag = 'doctor';







    IF NOT EXISTS (SELECT 1 FROM dbo.payroll_rate_configs WHERE code = 'duty_night' AND position_id IS NULL AND staff_id IS NULL)



    BEGIN



        INSERT INTO dbo.payroll_rate_configs (config_id, code, position_id, staff_id, rate_value, unit, description, effective_from, status, created_at)



        VALUES (NEWID(), 'duty_night', NULL, NULL, 100000, 'vnd', N'Trực tối (chung)', '2026-01-01', 'active', SYSUTCDATETIME());



    END







    IF @bsPosId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.payroll_rate_configs WHERE code = 'duty_night' AND position_id = @bsPosId)



    BEGIN



        INSERT INTO dbo.payroll_rate_configs (config_id, code, position_id, staff_id, rate_value, unit, description, effective_from, status, created_at)



        VALUES (NEWID(), 'duty_night', @bsPosId, NULL, 200000, 'vnd', N'Trực tối (Bác sĩ)', '2026-01-01', 'active', SYSUTCDATETIME());



    END







    IF NOT EXISTS (SELECT 1 FROM dbo.payroll_rate_configs WHERE code = 'duty_noon' AND position_id IS NULL AND staff_id IS NULL)



    BEGIN



        INSERT INTO dbo.payroll_rate_configs (config_id, code, position_id, staff_id, rate_value, unit, description, effective_from, status, created_at)



        VALUES (NEWID(), 'duty_noon', NULL, NULL, 50000, 'vnd', N'Trực trưa', '2026-01-01', 'active', SYSUTCDATETIME());



    END







    IF NOT EXISTS (SELECT 1 FROM dbo.payroll_rate_configs WHERE code = 'duty_extra_hour_multiplier' AND position_id IS NULL AND staff_id IS NULL)



    BEGIN



        INSERT INTO dbo.payroll_rate_configs (config_id, code, position_id, staff_id, rate_value, unit, description, effective_from, status, created_at)



        VALUES (NEWID(), 'duty_extra_hour_multiplier', NULL, NULL, 150, 'percent', N'Hệ số trực ngoài giờ', '2026-01-01', 'active', SYSUTCDATETIME());



    END







    IF NOT EXISTS (SELECT 1 FROM dbo.payroll_rate_configs WHERE code = 'union_fee' AND position_id IS NULL AND staff_id IS NULL)



    BEGIN



        INSERT INTO dbo.payroll_rate_configs (config_id, code, position_id, staff_id, rate_value, unit, description, effective_from, status, created_at)



        VALUES (NEWID(), 'union_fee', NULL, NULL, 100000, 'vnd', N'Đoàn phí công đoàn', '2026-01-01', 'active', SYSUTCDATETIME());



    END







    IF NOT EXISTS (SELECT 1 FROM dbo.payroll_rate_configs WHERE code = 'standard_working_days' AND position_id IS NULL AND staff_id IS NULL)



    BEGIN



        INSERT INTO dbo.payroll_rate_configs (config_id, code, position_id, staff_id, rate_value, unit, description, effective_from, status, created_at)



        VALUES (NEWID(), 'standard_working_days', NULL, NULL, 26, 'days', N'Số ngày công chuẩn mặc định', '2026-01-01', 'active', SYSUTCDATETIME());



    END







    -- 5. Allowance types



    UPDATE dbo.allowance_types



    SET name = N'Ăn trưa', default_calc_method = 'prorate_by_workdays'



    WHERE code = 'LUNCH';







    IF NOT EXISTS (SELECT 1 FROM dbo.allowance_types WHERE code = 'ALLOW_BASIC')



    BEGIN



        INSERT INTO dbo.allowance_types (allowance_id, code, name, value_type, default_value, applies_to, default_calc_method, min_service_years, is_taxable, is_insurance_basis, status, created_at)



        VALUES (NEWID(), 'ALLOW_BASIC', N'Phụ cấp cơ bản', 'fixed', 0, 'all', 'fixed', NULL, 1, 0, 'active', SYSUTCDATETIME());



    END







    IF NOT EXISTS (SELECT 1 FROM dbo.allowance_types WHERE code = 'ALLOW_HAZARD')



    BEGIN



        INSERT INTO dbo.allowance_types (allowance_id, code, name, value_type, default_value, applies_to, default_calc_method, min_service_years, is_taxable, is_insurance_basis, status, created_at)



        VALUES (NEWID(), 'ALLOW_HAZARD', N'Phụ cấp độc hại', 'fixed', 0, 'all', 'fixed', NULL, 0, 0, 'active', SYSUTCDATETIME());



    END







    IF NOT EXISTS (SELECT 1 FROM dbo.allowance_types WHERE code = 'ALLOW_RESPONSIBILITY')



    BEGIN



        INSERT INTO dbo.allowance_types (allowance_id, code, name, value_type, default_value, applies_to, default_calc_method, min_service_years, is_taxable, is_insurance_basis, status, created_at)



        VALUES (NEWID(), 'ALLOW_RESPONSIBILITY', N'Phụ cấp trách nhiệm', 'fixed', 0, 'all', 'fixed', NULL, 1, 0, 'active', SYSUTCDATETIME());



    END







    IF NOT EXISTS (SELECT 1 FROM dbo.allowance_types WHERE code = 'ALLOW_INS_SIGN')



    BEGIN



        INSERT INTO dbo.allowance_types (allowance_id, code, name, value_type, default_value, applies_to, default_calc_method, min_service_years, is_taxable, is_insurance_basis, status, created_at)



        VALUES (NEWID(), 'ALLOW_INS_SIGN', N'Phụ cấp ký bảo hiểm', 'fixed', 0, 'all', 'fixed', NULL, 1, 0, 'active', SYSUTCDATETIME());



    END







    IF NOT EXISTS (SELECT 1 FROM dbo.allowance_types WHERE code = 'ALLOW_PRACTICE_CERT')



    BEGIN



        INSERT INTO dbo.allowance_types (allowance_id, code, name, value_type, default_value, applies_to, default_calc_method, min_service_years, is_taxable, is_insurance_basis, status, created_at)



        VALUES (NEWID(), 'ALLOW_PRACTICE_CERT', N'Phụ cấp chứng chỉ hành nghề', 'fixed', 0, 'all', 'fixed', NULL, 1, 0, 'active', SYSUTCDATETIME());



    END







    IF NOT EXISTS (SELECT 1 FROM dbo.allowance_types WHERE code = 'ALLOW_SENIORITY')



    BEGIN



        INSERT INTO dbo.allowance_types (allowance_id, code, name, value_type, default_value, applies_to, default_calc_method, min_service_years, is_taxable, is_insurance_basis, status, created_at)



        VALUES (NEWID(), 'ALLOW_SENIORITY', N'Phụ cấp thâm niên', 'fixed', 50000, 'all', 'per_service_year', 3, 1, 0, 'active', SYSUTCDATETIME());



    END







    -- 6. Tax brackets (Decree 253/2026/NĐ-CP & 2026 5 brackets)



    UPDATE dbo.payroll_tax_brackets



    SET status = 'inactive', effective_to = '2025-12-31'



    WHERE effective_from < '2026-01-01' AND (effective_to IS NULL OR effective_to >= '2026-01-01');







    IF NOT EXISTS (SELECT 1 FROM dbo.payroll_tax_brackets WHERE effective_from = '2026-01-01')



    BEGIN



        INSERT INTO dbo.payroll_tax_brackets (bracket_id, income_from, income_to, tax_rate_percent, effective_from, effective_to, status)



        VALUES



        (NEWID(), 0, 10000000, 5.0, '2026-01-01', NULL, 'active'),



        (NEWID(), 10000000, 30000000, 10.0, '2026-01-01', NULL, 'active'),



        (NEWID(), 30000000, 60000000, 20.0, '2026-01-01', NULL, 'active'),



        (NEWID(), 60000000, 100000000, 30.0, '2026-01-01', NULL, 'active'),



        (NEWID(), 100000000, NULL, 35.0, '2026-01-01', NULL, 'active');



    END







    -- Update base prices for procedure services



    UPDATE dbo.procedure_services SET base_price = 500000 WHERE service_code IN ('82', '85');



    UPDATE dbo.procedure_services SET base_price = 200000 WHERE service_code = '87';



    UPDATE dbo.procedure_services SET base_price = 700000 WHERE service_code IN ('88', '81');



    UPDATE dbo.procedure_services SET base_price = 120000 WHERE service_code IN ('86', '2', '3', '11', '13', '14', '22', '24', '26');



    UPDATE dbo.procedure_services SET base_price = 500000 WHERE service_code IN ('5', '6');



    UPDATE dbo.procedure_services SET base_price = 150000 WHERE service_code IN ('15', '18', '20', '21', 'SA_DAUDO', '27', '117', '238');



    UPDATE dbo.procedure_services SET base_price = 180000 WHERE service_code IN ('19', '23');



    UPDATE dbo.procedure_services SET base_price = 250000 WHERE service_code IN ('115', '242');



    UPDATE dbo.procedure_services SET base_price = 400000 WHERE service_code = '116';



    UPDATE dbo.procedure_services SET base_price = 550000 WHERE service_code = '236';



    UPDATE dbo.procedure_services SET base_price = 100000 WHERE service_code = '239';




END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261028202404_EnhancePayrollParametersAndContractsIteration1'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261028202404_EnhancePayrollParametersAndContractsIteration1', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261029203619_AddInsuranceEligibleToContractSalaryHistory'
)
BEGIN
    ALTER TABLE [dbo].[contract_salary_histories] ADD [is_insurance_eligible] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261029203619_AddInsuranceEligibleToContractSalaryHistory'
)
BEGIN

    UPDATE h SET h.is_insurance_eligible = c.is_insurance_eligible
    FROM dbo.contract_salary_histories h
    JOIN dbo.contracts c ON c.contract_id = h.contract_id;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261029203619_AddInsuranceEligibleToContractSalaryHistory'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261029203619_AddInsuranceEligibleToContractSalaryHistory', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101132901_WeeklyWorkSchedules'
)
BEGIN
    CREATE TABLE [ScheduleFacilities] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        CONSTRAINT [PK_ScheduleFacilities] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101132901_WeeklyWorkSchedules'
)
BEGIN
    CREATE TABLE [ScheduleWeeks] (
        [Id] uniqueidentifier NOT NULL,
        [DepartmentId] uniqueidentifier NOT NULL,
        [Monday] date NOT NULL,
        [Published] bit NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_ScheduleWeeks] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ScheduleWeeks_departments_DepartmentId] FOREIGN KEY ([DepartmentId]) REFERENCES [dbo].[departments] ([department_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101132901_WeeklyWorkSchedules'
)
BEGIN
    CREATE TABLE [ScheduleCoverage] (
        [Id] uniqueidentifier NOT NULL,
        [FacilityId] uniqueidentifier NOT NULL,
        [DepartmentId] uniqueidentifier NOT NULL,
        [Name] nvarchar(150) NOT NULL,
        CONSTRAINT [PK_ScheduleCoverage] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ScheduleCoverage_ScheduleFacilities_FacilityId] FOREIGN KEY ([FacilityId]) REFERENCES [ScheduleFacilities] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ScheduleCoverage_departments_DepartmentId] FOREIGN KEY ([DepartmentId]) REFERENCES [dbo].[departments] ([department_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101132901_WeeklyWorkSchedules'
)
BEGIN
    CREATE TABLE [ScheduleChanges] (
        [Id] uniqueidentifier NOT NULL,
        [WeekId] uniqueidentifier NOT NULL,
        [ActorId] uniqueidentifier NOT NULL,
        [At] datetime2 NOT NULL,
        [Detail] nvarchar(4000) NOT NULL,
        CONSTRAINT [PK_ScheduleChanges] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ScheduleChanges_ScheduleWeeks_WeekId] FOREIGN KEY ([WeekId]) REFERENCES [ScheduleWeeks] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101132901_WeeklyWorkSchedules'
)
BEGIN
    CREATE TABLE [ScheduleAssignments] (
        [Id] uniqueidentifier NOT NULL,
        [WeekId] uniqueidentifier NOT NULL,
        [StaffId] uniqueidentifier NOT NULL,
        [CoverageId] uniqueidentifier NOT NULL,
        [Date] date NOT NULL,
        [Shift] nvarchar(20) NOT NULL,
        [Cancelled] bit NOT NULL,
        [Reason] nvarchar(1000) NOT NULL,
        [TransferConsent] nvarchar(1000) NULL,
        [PatientConfirmed] bit NOT NULL,
        [PatientEvidence] nvarchar(1000) NULL,
        [ConfirmedBy] uniqueidentifier NULL,
        [ConfirmedAt] datetime2 NULL,
        CONSTRAINT [PK_ScheduleAssignments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ScheduleAssignments_ScheduleCoverage_CoverageId] FOREIGN KEY ([CoverageId]) REFERENCES [ScheduleCoverage] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ScheduleAssignments_ScheduleWeeks_WeekId] FOREIGN KEY ([WeekId]) REFERENCES [ScheduleWeeks] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ScheduleAssignments_staff_StaffId] FOREIGN KEY ([StaffId]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101132901_WeeklyWorkSchedules'
)
BEGIN
    CREATE INDEX [IX_ScheduleAssignments_CoverageId] ON [ScheduleAssignments] ([CoverageId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101132901_WeeklyWorkSchedules'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_ScheduleAssignments_StaffId_Date_Shift] ON [ScheduleAssignments] ([StaffId], [Date], [Shift]) WHERE [Cancelled] = 0');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101132901_WeeklyWorkSchedules'
)
BEGIN
    CREATE INDEX [IX_ScheduleAssignments_WeekId] ON [ScheduleAssignments] ([WeekId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101132901_WeeklyWorkSchedules'
)
BEGIN
    CREATE INDEX [IX_ScheduleChanges_WeekId] ON [ScheduleChanges] ([WeekId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101132901_WeeklyWorkSchedules'
)
BEGIN
    CREATE INDEX [IX_ScheduleCoverage_DepartmentId] ON [ScheduleCoverage] ([DepartmentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101132901_WeeklyWorkSchedules'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ScheduleCoverage_FacilityId_DepartmentId_Name] ON [ScheduleCoverage] ([FacilityId], [DepartmentId], [Name]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101132901_WeeklyWorkSchedules'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ScheduleWeeks_DepartmentId_Monday] ON [ScheduleWeeks] ([DepartmentId], [Monday]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101132901_WeeklyWorkSchedules'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261101132901_WeeklyWorkSchedules', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101133828_ClinicScheduleRegulations'
)
BEGIN
    DROP INDEX [IX_ScheduleAssignments_StaffId_Date_Shift] ON [ScheduleAssignments];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101133828_ClinicScheduleRegulations'
)
BEGIN
    ALTER TABLE [ScheduleAssignments] ADD [ActualEndAt] datetimeoffset NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101133828_ClinicScheduleRegulations'
)
BEGIN
    ALTER TABLE [ScheduleAssignments] ADD [EndNote] nvarchar(1000) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101133828_ClinicScheduleRegulations'
)
BEGIN
    ALTER TABLE [ScheduleAssignments] ADD [EndRecordedAt] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101133828_ClinicScheduleRegulations'
)
BEGIN
    ALTER TABLE [ScheduleAssignments] ADD [EndRecordedBy] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101133828_ClinicScheduleRegulations'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_ScheduleAssignments_StaffId_Date_Shift_CoverageId] ON [ScheduleAssignments] ([StaffId], [Date], [Shift], [CoverageId]) WHERE [Cancelled] = 0');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101133828_ClinicScheduleRegulations'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261101133828_ClinicScheduleRegulations', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101140405_FixedClinicFacilities'
)
BEGIN
    IF NOT EXISTS (SELECT 1 FROM [ScheduleFacilities] WHERE [Name] = N'Cơ sở 1')
        INSERT INTO [ScheduleFacilities] ([Id], [Name]) VALUES ('11111111-1111-4111-8111-111111111111', N'Cơ sở 1');
    IF NOT EXISTS (SELECT 1 FROM [ScheduleFacilities] WHERE [Name] = N'Cơ sở 2')
        INSERT INTO [ScheduleFacilities] ([Id], [Name]) VALUES ('22222222-2222-4222-8222-222222222222', N'Cơ sở 2');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261101140405_FixedClinicFacilities'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261101140405_FixedClinicFacilities', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108081158_ScheduleSpecificationCompliance'
)
BEGIN
    ALTER TABLE [ScheduleWeeks] ADD [PublishedSnapshot] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108081158_ScheduleSpecificationCompliance'
)
BEGIN
    ALTER TABLE [ScheduleFacilities] ADD [Status] nvarchar(20) NOT NULL DEFAULT N'active';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108081158_ScheduleSpecificationCompliance'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261108081158_ScheduleSpecificationCompliance', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[on_call_shifts] ADD [AttendanceEvidenceId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[on_call_shifts] ADD [DeviationReason] nvarchar(1000) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[on_call_shifts] ADD [FacilityId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[on_call_shifts] ADD [ReviewNote] nvarchar(2000) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[on_call_shifts] ADD [ScheduleAssignmentId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[on_call_shifts] ADD [SupervisorEvidence] nvarchar(1000) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[on_call_shifts] ADD [UpdatedAt] datetime2 NOT NULL DEFAULT '0001-01-01T00:00:00.0000000';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[on_call_shifts] ADD [Version] rowversion NOT NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[audit_logs] ADD [DepartmentId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[audit_logs] ADD [FacilityId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[audit_logs] ADD [Module] nvarchar(50) NOT NULL DEFAULT N'system';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[audit_logs] ADD [Result] nvarchar(20) NOT NULL DEFAULT N'success';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[audit_logs] ADD [StaffId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[audit_logs] ADD [WorkDate] date NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[attendance_records] ADD [FacilityId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[attendance_records] ADD [TimePairsJson] nvarchar(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[attendance_imports] ADD [ContentHash] nvarchar(64) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[attendance_imports] ADD [DeviceSource] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[attendance_imports] ADD [FacilityId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[attendance_imports] ADD [OriginalFile] varbinary(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    CREATE TABLE [dbo].[attendance_import_rows] (
        [Id] uniqueidentifier NOT NULL,
        [ImportId] uniqueidentifier NOT NULL,
        [SheetName] nvarchar(128) NOT NULL,
        [RowNumber] int NOT NULL,
        [EmployeeBlock] nvarchar(500) NOT NULL,
        [DeviceEnrollId] nvarchar(50) NOT NULL,
        [StaffId] uniqueidentifier NULL,
        [RawDate] nvarchar(100) NOT NULL,
        [RawValuesJson] nvarchar(max) NOT NULL,
        [WorkDate] date NULL,
        [ShiftType] nvarchar(30) NOT NULL,
        [TimePairsJson] nvarchar(max) NOT NULL,
        [ReportedHours] decimal(10,2) NULL,
        [ActualHours] decimal(10,2) NULL,
        [LateMinutes] decimal(10,2) NULL,
        [EarlyMinutes] decimal(10,2) NULL,
        [AttendanceSymbol] nvarchar(100) NULL,
        [ValidationStatus] nvarchar(20) NOT NULL,
        [ErrorCode] nvarchar(50) NULL,
        [ValidationNote] nvarchar(2000) NULL,
        [AttendanceId] uniqueidentifier NULL,
        [CorrectionReason] nvarchar(1000) NULL,
        [CorrectedBy] uniqueidentifier NULL,
        [CorrectedAt] datetime2 NULL,
        [Version] rowversion NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_attendance_import_rows] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_attendance_import_rows_attendance_imports_ImportId] FOREIGN KEY ([ImportId]) REFERENCES [dbo].[attendance_imports] ([import_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_attendance_import_rows_attendance_records_AttendanceId] FOREIGN KEY ([AttendanceId]) REFERENCES [dbo].[attendance_records] ([attendance_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    CREATE INDEX [IX_on_call_shifts_AttendanceEvidenceId] ON [dbo].[on_call_shifts] ([AttendanceEvidenceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    CREATE INDEX [IX_on_call_shifts_FacilityId] ON [dbo].[on_call_shifts] ([FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    CREATE INDEX [IX_on_call_shifts_ScheduleAssignmentId] ON [dbo].[on_call_shifts] ([ScheduleAssignmentId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    CREATE INDEX [IX_audit_logs_Module_created_at] ON [dbo].[audit_logs] ([Module], [created_at]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    CREATE INDEX [IX_attendance_records_FacilityId] ON [dbo].[attendance_records] ([FacilityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    CREATE INDEX [IX_attendance_imports_FacilityId_pay_month_ContentHash] ON [dbo].[attendance_imports] ([FacilityId], [pay_month], [ContentHash]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    CREATE INDEX [IX_attendance_import_rows_AttendanceId] ON [dbo].[attendance_import_rows] ([AttendanceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    CREATE UNIQUE INDEX [IX_attendance_import_rows_ImportId_SheetName_RowNumber_ShiftType] ON [dbo].[attendance_import_rows] ([ImportId], [SheetName], [RowNumber], [ShiftType]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[attendance_imports] ADD CONSTRAINT [FK_attendance_imports_ScheduleFacilities_FacilityId] FOREIGN KEY ([FacilityId]) REFERENCES [ScheduleFacilities] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[attendance_records] ADD CONSTRAINT [FK_attendance_records_ScheduleFacilities_FacilityId] FOREIGN KEY ([FacilityId]) REFERENCES [ScheduleFacilities] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[on_call_shifts] ADD CONSTRAINT [FK_on_call_shifts_ScheduleAssignments_ScheduleAssignmentId] FOREIGN KEY ([ScheduleAssignmentId]) REFERENCES [ScheduleAssignments] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[on_call_shifts] ADD CONSTRAINT [FK_on_call_shifts_ScheduleFacilities_FacilityId] FOREIGN KEY ([FacilityId]) REFERENCES [ScheduleFacilities] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    ALTER TABLE [dbo].[on_call_shifts] ADD CONSTRAINT [FK_on_call_shifts_attendance_records_AttendanceEvidenceId] FOREIGN KEY ([AttendanceEvidenceId]) REFERENCES [dbo].[attendance_records] ([attendance_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    UPDATE [dbo].[on_call_shifts]
    SET [UpdatedAt] = COALESCE([created_at], SYSUTCDATETIME());

    UPDATE a SET
        [Module] = CASE
            WHEN [entity_type] IN (N'User', N'Account') THEN N'accounts'
            WHEN [entity_type] IN (N'AttendanceRecord', N'AttendanceImport') THEN N'attendance'
            WHEN [entity_type] = N'OnCallShift' THEN N'on_call'
            WHEN [entity_type] IN (N'ScheduleWeek', N'ScheduleAssignment') THEN N'schedules'
            WHEN [entity_type] IN (N'PayrollLock', N'MonthlyTimesheet') THEN N'payroll'
            ELSE N'system' END,
        [StaffId] = TRY_CONVERT(uniqueidentifier, COALESCE(JSON_VALUE(p.value, '$.staffId'), JSON_VALUE(p.value, '$.employeeId'))),
        [DepartmentId] = TRY_CONVERT(uniqueidentifier, JSON_VALUE(p.value, '$.departmentId')),
        [FacilityId] = TRY_CONVERT(uniqueidentifier, JSON_VALUE(p.value, '$.facilityId')),
        [WorkDate] = TRY_CONVERT(date, COALESCE(JSON_VALUE(p.value, '$.workDate'), JSON_VALUE(p.value, '$.shiftDate'),
            JSON_VALUE(p.value, '$.date'), NULLIF(JSON_VALUE(p.value, '$.payMonth'), '') + '-01'))
    FROM [dbo].[audit_logs] a
    CROSS APPLY (SELECT CASE WHEN ISJSON(a.[new_value]) = 1 THEN a.[new_value]
        WHEN ISJSON(a.[old_value]) = 1 THEN a.[old_value] ELSE N'{}' END AS value) p;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261108085710_AttendanceAndAccountWorkflows'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261108085710_AttendanceAndAccountWorkflows', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124072933_AddComplaintPayMonth'
)
BEGIN
    DROP INDEX [IX_complaints_staff_id] ON [dbo].[complaints];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124072933_AddComplaintPayMonth'
)
BEGIN
    ALTER TABLE [dbo].[complaints] ADD [pay_month] nvarchar(7) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124072933_AddComplaintPayMonth'
)
BEGIN
    CREATE INDEX [IX_complaints_pay_month_status] ON [dbo].[complaints] ([pay_month], [status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124072933_AddComplaintPayMonth'
)
BEGIN
    CREATE INDEX [IX_complaints_staff_submitted] ON [dbo].[complaints] ([staff_id], [submitted_at]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261124072933_AddComplaintPayMonth'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261124072933_AddComplaintPayMonth', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126032611_AddDegreePrimaryAndActive'
)
BEGIN
    DROP INDEX [IX_certificates_staff_id] ON [dbo].[certificates];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126032611_AddDegreePrimaryAndActive'
)
BEGIN
    ALTER TABLE [dbo].[certificates] ADD [is_active] bit NOT NULL DEFAULT CAST(1 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126032611_AddDegreePrimaryAndActive'
)
BEGIN
    ALTER TABLE [dbo].[certificates] ADD [is_primary] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126032611_AddDegreePrimaryAndActive'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_certificates_staff_primary_active] ON [dbo].[certificates] ([staff_id]) WHERE [is_primary] = 1 AND [is_active] = 1');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126032611_AddDegreePrimaryAndActive'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261126032611_AddDegreePrimaryAndActive', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126080549_AddEmployeeDependents'
)
BEGIN
    CREATE TABLE [dbo].[dependents] (
        [dependent_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [full_name] nvarchar(100) NOT NULL,
        [date_of_birth] date NOT NULL,
        [gender] nvarchar(10) NOT NULL,
        [id_card_number] nvarchar(20) NULL,
        [tax_code] nvarchar(20) NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_dependents] PRIMARY KEY ([dependent_id]),
        CONSTRAINT [CK_dependents_gender] CHECK ([gender] IN ('male', 'female', 'other'))
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126080549_AddEmployeeDependents'
)
BEGIN
    CREATE TABLE [dbo].[staff_dependents] (
        [staff_dependent_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [registered_by] uniqueidentifier NOT NULL,
        [dependent_id] uniqueidentifier NOT NULL,
        [staff_id] uniqueidentifier NOT NULL,
        [relationship] nvarchar(20) NOT NULL,
        [is_active] bit NOT NULL DEFAULT CAST(1 AS bit),
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_staff_dependents] PRIMARY KEY ([staff_dependent_id]),
        CONSTRAINT [CK_staff_dependents_relationship] CHECK ([relationship] IN ('father', 'mother', 'child', 'spouse', 'other')),
        CONSTRAINT [FK_staff_dependents_dependents_dependent_id] FOREIGN KEY ([dependent_id]) REFERENCES [dbo].[dependents] ([dependent_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_staff_dependents_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_staff_dependents_users_registered_by] FOREIGN KEY ([registered_by]) REFERENCES [dbo].[users] ([user_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126080549_AddEmployeeDependents'
)
BEGIN
    CREATE TABLE [dbo].[dependent_documents] (
        [document_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_dependent_id] uniqueidentifier NOT NULL,
        [document_type] nvarchar(50) NOT NULL,
        [file_name] nvarchar(255) NOT NULL,
        [file_url] nvarchar(500) NULL,
        [verification_status] nvarchar(20) NOT NULL DEFAULT N'pending',
        [uploaded_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [verified_by] uniqueidentifier NULL,
        CONSTRAINT [PK_dependent_documents] PRIMARY KEY ([document_id]),
        CONSTRAINT [CK_dependent_documents_status] CHECK ([verification_status] IN ('pending', 'verified', 'rejected')),
        CONSTRAINT [FK_dependent_documents_staff_dependents_staff_dependent_id] FOREIGN KEY ([staff_dependent_id]) REFERENCES [dbo].[staff_dependents] ([staff_dependent_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_dependent_documents_users_verified_by] FOREIGN KEY ([verified_by]) REFERENCES [dbo].[users] ([user_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126080549_AddEmployeeDependents'
)
BEGIN
    CREATE INDEX [IX_dependent_documents_staff_dependent_id] ON [dbo].[dependent_documents] ([staff_dependent_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126080549_AddEmployeeDependents'
)
BEGIN
    CREATE INDEX [IX_dependent_documents_verified_by] ON [dbo].[dependent_documents] ([verified_by]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126080549_AddEmployeeDependents'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_dependents_id_card_number] ON [dbo].[dependents] ([id_card_number]) WHERE [id_card_number] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126080549_AddEmployeeDependents'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_dependents_tax_code] ON [dbo].[dependents] ([tax_code]) WHERE [tax_code] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126080549_AddEmployeeDependents'
)
BEGIN
    CREATE INDEX [IX_staff_dependents_dependent_id] ON [dbo].[staff_dependents] ([dependent_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126080549_AddEmployeeDependents'
)
BEGIN
    CREATE INDEX [IX_staff_dependents_registered_by] ON [dbo].[staff_dependents] ([registered_by]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126080549_AddEmployeeDependents'
)
BEGIN
    CREATE INDEX [IX_staff_dependents_staff_id] ON [dbo].[staff_dependents] ([staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126080549_AddEmployeeDependents'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_staff_dependents_staff_id_dependent_id] ON [dbo].[staff_dependents] ([staff_id], [dependent_id]) WHERE [is_active] = 1');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126080549_AddEmployeeDependents'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261126080549_AddEmployeeDependents', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126085528_AddExpiredDependentDocumentStatus'
)
BEGIN
    ALTER TABLE [dbo].[dependent_documents] DROP CONSTRAINT [CK_dependent_documents_status];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126085528_AddExpiredDependentDocumentStatus'
)
BEGIN
    EXEC(N'ALTER TABLE [dbo].[dependent_documents] ADD CONSTRAINT [CK_dependent_documents_status] CHECK ([verification_status] IN (''pending'', ''verified'', ''rejected'', ''expired''))');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261126085528_AddExpiredDependentDocumentStatus'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261126085528_AddExpiredDependentDocumentStatus', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202154103_AddProcedureServiceExecutionMode'
)
BEGIN
    ALTER TABLE [dbo].[procedure_services] ADD [execution_mode] nvarchar(20) NOT NULL DEFAULT ('manual');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202154103_AddProcedureServiceExecutionMode'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261202154103_AddProcedureServiceExecutionMode', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    ALTER TABLE [dbo].[procedure_slips] ADD [assigned_machine_id] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    CREATE TABLE [dbo].[procedure_machines] (
        [machine_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [machine_code] nvarchar(30) NOT NULL,
        [machine_name] nvarchar(150) NOT NULL,
        [machine_type] nvarchar(50) NOT NULL DEFAULT ('other'),
        [model] nvarchar(100) NULL,
        [serial_number] nvarchar(100) NULL,
        [facility_id] uniqueidentifier NULL,
        [department_id] uniqueidentifier NULL,
        [room_name] nvarchar(100) NULL,
        [telemetry_schema_json] nvarchar(max) NULL,
        [calibration_expiry_date] date NULL,
        [status] nvarchar(20) NOT NULL DEFAULT ('active'),
        [machine_api_key] nvarchar(80) NOT NULL,
        [last_heartbeat_at] datetime2(0) NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_procedure_machines] PRIMARY KEY ([machine_id]),
        CONSTRAINT [FK_procedure_machines_ScheduleFacilities_facility_id] FOREIGN KEY ([facility_id]) REFERENCES [ScheduleFacilities] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_procedure_machines_departments_department_id] FOREIGN KEY ([department_id]) REFERENCES [dbo].[departments] ([department_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    CREATE TABLE [dbo].[procedure_execution_sessions] (
        [session_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [slip_id] uniqueidentifier NOT NULL,
        [machine_id] uniqueidentifier NOT NULL,
        [operator_staff_id] uniqueidentifier NULL,
        [status] nvarchar(30) NOT NULL DEFAULT ('ready'),
        [started_at] datetime2(0) NULL,
        [segment_started_at_utc] datetime2(0) NULL,
        [paused_at] datetime2(0) NULL,
        [accumulated_simulated_seconds] int NOT NULL DEFAULT 0,
        [accumulated_paused_seconds] int NOT NULL DEFAULT 0,
        [ended_at] datetime2(0) NULL,
        [actual_duration_minutes] int NULL,
        [actual_start_time_text] nvarchar(10) NULL,
        [actual_end_time_text] nvarchar(10) NULL,
        [is_simulated] bit NOT NULL DEFAULT CAST(1 AS bit),
        [time_scale] int NOT NULL DEFAULT 1,
        [telemetry_summary_json] nvarchar(max) NULL,
        [abort_reason] nvarchar(500) NULL,
        [last_heartbeat_at] datetime2(0) NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [version] rowversion NOT NULL,
        CONSTRAINT [PK_procedure_execution_sessions] PRIMARY KEY ([session_id]),
        CONSTRAINT [FK_procedure_execution_sessions_procedure_machines_machine_id] FOREIGN KEY ([machine_id]) REFERENCES [dbo].[procedure_machines] ([machine_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_procedure_execution_sessions_procedure_slips_slip_id] FOREIGN KEY ([slip_id]) REFERENCES [dbo].[procedure_slips] ([slip_id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_procedure_execution_sessions_staff_operator_staff_id] FOREIGN KEY ([operator_staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    CREATE TABLE [dbo].[procedure_machine_services] (
        [machine_id] uniqueidentifier NOT NULL,
        [service_id] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_procedure_machine_services] PRIMARY KEY ([machine_id], [service_id]),
        CONSTRAINT [FK_procedure_machine_services_procedure_machines_machine_id] FOREIGN KEY ([machine_id]) REFERENCES [dbo].[procedure_machines] ([machine_id]) ON DELETE CASCADE,
        CONSTRAINT [FK_procedure_machine_services_procedure_services_service_id] FOREIGN KEY ([service_id]) REFERENCES [dbo].[procedure_services] ([service_id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    CREATE INDEX [IX_procedure_slips_assigned_machine_id] ON [dbo].[procedure_slips] ([assigned_machine_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_procedure_execution_sessions_active_machine] ON [dbo].[procedure_execution_sessions] ([machine_id]) WHERE [status] IN (''ready'', ''running'', ''paused'')');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_procedure_execution_sessions_active_slip] ON [dbo].[procedure_execution_sessions] ([slip_id]) WHERE [status] IN (''ready'', ''running'', ''paused'')');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    CREATE INDEX [IX_procedure_execution_sessions_operator_staff_id] ON [dbo].[procedure_execution_sessions] ([operator_staff_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    CREATE INDEX [IX_procedure_machine_services_service_id] ON [dbo].[procedure_machine_services] ([service_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    CREATE UNIQUE INDEX [IX_procedure_machines_api_key] ON [dbo].[procedure_machines] ([machine_api_key]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    CREATE INDEX [IX_procedure_machines_department_id] ON [dbo].[procedure_machines] ([department_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    CREATE INDEX [IX_procedure_machines_facility_id] ON [dbo].[procedure_machines] ([facility_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    CREATE UNIQUE INDEX [IX_procedure_machines_machine_code] ON [dbo].[procedure_machines] ([machine_code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    ALTER TABLE [dbo].[procedure_slips] ADD CONSTRAINT [FK_procedure_slips_procedure_machines_assigned_machine_id] FOREIGN KEY ([assigned_machine_id]) REFERENCES [dbo].[procedure_machines] ([machine_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202190252_AddProcedureMachinesAndSessions'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261202190252_AddProcedureMachinesAndSessions', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    ALTER TABLE [dbo].[leave_requests] ADD [event_date] date NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    ALTER TABLE [dbo].[leave_requests] ADD [half_day_session] nvarchar(20) NOT NULL DEFAULT N'full';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    ALTER TABLE [dbo].[leave_requests] ADD [payer_type_snapshot] nvarchar(30) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    ALTER TABLE [dbo].[leave_requests] ADD [policy_rule_id] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    ALTER TABLE [dbo].[leave_requests] ADD [policy_sub_code] nvarchar(80) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    ALTER TABLE [dbo].[departments] ADD [hazard_level] nvarchar(30) NOT NULL DEFAULT N'normal_12';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    CREATE TABLE [dbo].[labor_policy_configs] (
        [config_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [category] nvarchar(40) NOT NULL,
        [policy_key] nvarchar(80) NOT NULL,
        [display_name] nvarchar(180) NOT NULL,
        [description] nvarchar(600) NULL,
        [numeric_value] decimal(10,2) NOT NULL,
        [unit] nvarchar(25) NOT NULL DEFAULT N'days',
        [effective_from] date NOT NULL,
        [effective_to] date NULL,
        [legal_reference] nvarchar(250) NULL,
        [is_active] bit NOT NULL DEFAULT CAST(1 AS bit),
        [updated_by] uniqueidentifier NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_labor_policy_configs] PRIMARY KEY ([config_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    CREATE TABLE [dbo].[leave_policy_rules] (
        [rule_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [leave_type_code] nvarchar(50) NOT NULL,
        [sub_code] nvarchar(80) NOT NULL,
        [name] nvarchar(180) NOT NULL,
        [description] nvarchar(600) NULL,
        [payer_type] nvarchar(30) NOT NULL DEFAULT N'employer',
        [benefit_rate_percent] decimal(5,2) NOT NULL DEFAULT 100.0,
        [max_days_per_request] decimal(5,1) NULL,
        [max_days_per_year] decimal(5,1) NULL,
        [counting_mode] nvarchar(25) NOT NULL DEFAULT N'working_days',
        [allow_half_day] bit NOT NULL DEFAULT CAST(1 AS bit),
        [require_attachment] bit NOT NULL DEFAULT CAST(0 AS bit),
        [claim_window_days] int NULL,
        [allow_retroactive_days] int NOT NULL DEFAULT 0,
        [event_date_label] nvarchar(120) NULL,
        [effective_from] date NOT NULL,
        [effective_to] date NULL,
        [legal_reference] nvarchar(250) NULL,
        [display_order] int NOT NULL DEFAULT 0,
        [is_active] bit NOT NULL DEFAULT CAST(1 AS bit),
        [updated_by] uniqueidentifier NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_leave_policy_rules] PRIMARY KEY ([rule_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    CREATE TABLE [dbo].[public_holidays] (
        [holiday_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [holiday_date] date NOT NULL,
        [year] int NOT NULL,
        [name] nvarchar(180) NOT NULL,
        [is_compensatory_day] bit NOT NULL DEFAULT CAST(0 AS bit),
        [note] nvarchar(300) NULL,
        [is_active] bit NOT NULL DEFAULT CAST(1 AS bit),
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_public_holidays] PRIMARY KEY ([holiday_id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    CREATE TABLE [dbo].[staff_annual_leave_ledgers] (
        [ledger_id] uniqueidentifier NOT NULL DEFAULT (NEWID()),
        [staff_id] uniqueidentifier NOT NULL,
        [year] int NOT NULL,
        [hazard_level_override] nvarchar(30) NULL,
        [carry_over_days] decimal(5,1) NOT NULL DEFAULT 0.0,
        [manual_adjustment_days] decimal(5,1) NOT NULL DEFAULT 0.0,
        [note] nvarchar(300) NULL,
        [updated_by] uniqueidentifier NULL,
        [created_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        [updated_at] datetime2(0) NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_staff_annual_leave_ledgers] PRIMARY KEY ([ledger_id]),
        CONSTRAINT [FK_staff_annual_leave_ledgers_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    CREATE INDEX [IX_leave_requests_policy_rule_id] ON [dbo].[leave_requests] ([policy_rule_id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    CREATE INDEX [IX_labor_policy_configs_key_effective] ON [dbo].[labor_policy_configs] ([policy_key], [effective_from]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    CREATE INDEX [IX_leave_policy_rules_sub_code_effective] ON [dbo].[leave_policy_rules] ([sub_code], [effective_from]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    CREATE UNIQUE INDEX [IX_public_holidays_date] ON [dbo].[public_holidays] ([holiday_date]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    CREATE UNIQUE INDEX [IX_staff_annual_leave_ledgers_staff_year] ON [dbo].[staff_annual_leave_ledgers] ([staff_id], [year]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    ALTER TABLE [dbo].[leave_requests] ADD CONSTRAINT [FK_leave_requests_leave_policy_rules_policy_rule_id] FOREIGN KEY ([policy_rule_id]) REFERENCES [dbo].[leave_policy_rules] ([rule_id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205133146_AddLaborAndLeavePolicyEngine'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261205133146_AddLaborAndLeavePolicyEngine', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144600_AddLeaveRuleApplicableGender'
)
BEGIN
    ALTER TABLE [dbo].[leave_policy_rules] ADD [applicable_gender] nvarchar(15) NOT NULL DEFAULT N'all';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206144600_AddLeaveRuleApplicableGender'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206144600_AddLeaveRuleApplicableGender', N'8.0.11');
END;
GO

COMMIT;
GO

