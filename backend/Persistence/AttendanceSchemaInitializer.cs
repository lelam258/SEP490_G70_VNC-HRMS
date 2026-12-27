using Microsoft.EntityFrameworkCore;

namespace Vnc.HRMS.Persistence;

/// <summary>
/// Idempotently ensures the columns and table introduced by AddAttendancePenaltyAndExcuseRequests
/// exist on startup, even when the deployment environment does not set AutoMigrateOnStartup=true
/// or hasn't manually executed `dotnet ef database update`.
/// </summary>
public static class AttendanceSchemaInitializer
{
    private const string MigrationId = "20261227130842_AddAttendancePenaltyAndExcuseRequests";
    private const string ProductVersion = "8.0.11";

    private const string EnsureSql = """
        IF OBJECT_ID(N'dbo.attendance_records', N'U') IS NOT NULL
        BEGIN
            IF COL_LENGTH(N'dbo.attendance_records', N'late_minutes') IS NULL
                ALTER TABLE [dbo].[attendance_records] ADD [late_minutes] int NULL;

            IF COL_LENGTH(N'dbo.attendance_records', N'early_minutes') IS NULL
                ALTER TABLE [dbo].[attendance_records] ADD [early_minutes] int NULL;
        END;

        IF OBJECT_ID(N'dbo.ScheduleAssignments', N'U') IS NOT NULL
        BEGIN
            IF COL_LENGTH(N'dbo.ScheduleAssignments', N'IsTemporaryFromAttendance') IS NULL
                ALTER TABLE [dbo].[ScheduleAssignments] ADD [IsTemporaryFromAttendance] bit NOT NULL CONSTRAINT [DF_ScheduleAssignments_IsTemporaryFromAttendance] DEFAULT (CAST(0 AS bit));
        END;

        IF OBJECT_ID(N'dbo.attendance_excuse_requests', N'U') IS NULL
           AND OBJECT_ID(N'dbo.staff', N'U') IS NOT NULL
        BEGIN
            CREATE TABLE [dbo].[attendance_excuse_requests] (
                [excuse_id] uniqueidentifier NOT NULL CONSTRAINT [DF_attendance_excuse_requests_excuse_id] DEFAULT (NEWID()),
                [staff_id] uniqueidentifier NOT NULL,
                [department_id] uniqueidentifier NULL,
                [facility_id] uniqueidentifier NULL,
                [excuse_date] date NOT NULL,
                [excuse_type] nvarchar(20) NOT NULL CONSTRAINT [DF_attendance_excuse_requests_excuse_type] DEFAULT (N'late'),
                [shift_session] nvarchar(20) NOT NULL CONSTRAINT [DF_attendance_excuse_requests_shift_session] DEFAULT (N'full_day'),
                [reason] nvarchar(500) NOT NULL,
                [proof_image_url] nvarchar(500) NOT NULL,
                [status] nvarchar(20) NOT NULL CONSTRAINT [DF_attendance_excuse_requests_status] DEFAULT (N'recorded'),
                [reviewed_by] uniqueidentifier NULL,
                [reviewed_at] datetime2(0) NULL,
                [review_note] nvarchar(500) NULL,
                [created_at] datetime2(0) NOT NULL CONSTRAINT [DF_attendance_excuse_requests_created_at] DEFAULT (SYSUTCDATETIME()),
                [updated_at] datetime2(0) NOT NULL CONSTRAINT [DF_attendance_excuse_requests_updated_at] DEFAULT (SYSUTCDATETIME()),
                CONSTRAINT [PK_attendance_excuse_requests] PRIMARY KEY ([excuse_id]),
                CONSTRAINT [FK_attendance_excuse_requests_staff_staff_id] FOREIGN KEY ([staff_id]) REFERENCES [dbo].[staff] ([staff_id]) ON DELETE NO ACTION
            );
        END;

        IF OBJECT_ID(N'dbo.attendance_excuse_requests', N'U') IS NOT NULL
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_attendance_excuse_requests_date_status' AND object_id = OBJECT_ID(N'dbo.attendance_excuse_requests'))
                CREATE INDEX [IX_attendance_excuse_requests_date_status] ON [dbo].[attendance_excuse_requests] ([excuse_date], [status]);

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_attendance_excuse_requests_staff_date' AND object_id = OBJECT_ID(N'dbo.attendance_excuse_requests'))
                CREATE INDEX [IX_attendance_excuse_requests_staff_date] ON [dbo].[attendance_excuse_requests] ([staff_id], [excuse_date]);
        END;

        IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NOT NULL
           AND OBJECT_ID(N'dbo.attendance_excuse_requests', N'U') IS NOT NULL
           AND COL_LENGTH(N'dbo.attendance_records', N'late_minutes') IS NOT NULL
           AND COL_LENGTH(N'dbo.ScheduleAssignments', N'IsTemporaryFromAttendance') IS NOT NULL
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM [dbo].[__EFMigrationsHistory] WHERE [MigrationId] = N'20261227130842_AddAttendancePenaltyAndExcuseRequests')
                INSERT INTO [dbo].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
                VALUES (N'20261227130842_AddAttendancePenaltyAndExcuseRequests', N'8.0.11');
        END;
        """;

    public static async Task EnsureAsync(AppDbContext db, ILogger logger, CancellationToken ct = default)
    {
        try
        {
            if (!db.Database.IsSqlServer()) return;
            if (!await db.Database.CanConnectAsync(ct)) return;
            await db.Database.ExecuteSqlRawAsync(EnsureSql, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not auto-ensure attendance penalty/excuse schema ({MigrationId}, EF {ProductVersion}). Run `dotnet ef database update` manually if needed.",
                MigrationId, ProductVersion);
        }
    }
}
