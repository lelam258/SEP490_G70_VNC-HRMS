-- Source: Lương tháng 9.2026.xlsx; sheets Lương CS1 and Lương CS2.
-- SHA256: 632871D9D8CF244D3E880C5747BBF214A678E49107E041BFDE38D2517714140D
-- The sheet headings say August 2026. This imports staff/site assignments, not payroll.
-- 20 CS1 + 18 CS2. No staff, payroll, contracts or attendance rows are deleted.
-- Existing staff IDs/codes, credentials and roles are preserved.
-- New users are active; the companion runner supplies individual random credentials.
-- Set @Apply=1 only after reviewing the result sets and explicit options below.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;

DECLARE @Apply bit = 0;
DECLARE @ConfirmAliases bit = 0; -- BS Phú/BS Hoàn/Cô Mười/Lê Thị Thu Trang: see CSV.
DECLARE @AllowPlaceholderDate bit = 0; -- Missing dates: temporary 2026-08-01, NOT verified history.
DECLARE @DeactivateUnlisted bit = 0; -- Optional; preserves historical data and admin accounts.
DECLARE @NewAccountsJson nvarchar(max) = N'[]'; -- Supplied by SyncStaffSitesFromPayroll.ps1.
DECLARE @Roster TABLE (
    SiteCode nvarchar(10), SourceRow int, SourceName nvarchar(100), FullName nvarchar(100),
    ExistingName nvarchar(100), SourceJob nvarchar(100), DepartmentName nvarchar(100),
    PositionName nvarchar(100), DateJoined date, RequiresAliasConfirmation bit,
    StaffId uniqueidentifier NULL, PRIMARY KEY (SiteCode, SourceRow)
);
INSERT @Roster (SiteCode,SourceRow,SourceName,FullName,ExistingName,SourceJob,DepartmentName,PositionName,DateJoined,RequiresAliasConfirmation)
VALUES(N'CS1',9,N'Nguyễn Mạnh Tuyến',N'Nguyễn Mạnh Tuyến',N'Nguyễn Mạnh Tuyến',N'Giám Đốc',N'Ban Giám đốc',N'Giám đốc',NULL,0),
(N'CS1',10,N'Lê Ngọc Mai',N'Lê Ngọc Mai',N'Lê Ngọc Mai',N'BS',N'Khoa Bác sĩ',N'Bác sĩ',NULL,0),
(N'CS1',11,N'BS Phú',N'Đỗ Tấn Phú',N'Đỗ Tấn Phú',N'BS',N'Khoa Bác sĩ',N'Bác sĩ',NULL,1),
(N'CS1',12,N'BS Hoàn',N'Trần Hữu Hoàn',N'Trần Hữu Hoàn',N'BS',N'Khoa Bác sĩ',N'Bác sĩ',NULL,1),
(N'CS1',13,N'Nguyễn Văn Thịnh',N'Nguyễn Văn Thịnh',N'Nguyễn Văn Thịnh',N'BS',N'Khoa Bác sĩ',N'Bác sĩ',NULL,0),
(N'CS1',14,N'Trương Đình Hoàng',N'Trương Đình Hoàng',N'Trương Đình Hoàng',N'Siêu âm',N'Khoa Kỹ thuật viên',N'Kỹ thuật viên',NULL,0),
(N'CS1',15,N'Vũ Thị Thủy',N'Vũ Thị Thủy',N'Vũ Thị Thủy',N'Y Tá',N'Khoa Điều Dưỡng',N'Điều dưỡng',NULL,0),
(N'CS1',16,N'Nguyễn Thị Mai',N'Nguyễn Thị Mai',N'Nguyễn Thị Mai',N'Xét nghiệm',N'Khoa Xét nghiệm',N'Kỹ thuật viên',NULL,0),
(N'CS1',17,N'Trần Thị Chính',N'Trần Thị Chính',N'Trần Thị Chính',N'KT',N'Hành chính - Kế toán',N'Kế toán',NULL,0),
(N'CS1',18,N'Phan Thị Ngát',N'Phan Thị Ngát',N'Phan Thị Ngát',N'Điều dưỡng',N'Khoa Điều Dưỡng',N'Điều dưỡng',NULL,0),
(N'CS1',19,N'Đỗ Thị Hương Liên',N'Đỗ Thị Hương Liên',N'Đỗ Thị Hương Liên',N'Điều dưỡng',N'Khoa Điều Dưỡng',N'Điều dưỡng',NULL,0),
(N'CS1',20,N'Lý Văn Đoàn',N'Lý Văn Đoàn',N'Lý Văn Đoàn',N'Nội soi',N'Khoa Kỹ thuật viên',N'Y sĩ',NULL,0),
(N'CS1',21,N'Lê Thị Thu Trang',N'Lê Thị Thu Trang',N'Lê Thu Trang',N'Xét nghiệm',N'Khoa Xét nghiệm',N'Kỹ thuật viên',NULL,1),
(N'CS1',22,N'Cô Mười',N'Bà Mười',N'Bà Mười',N'vệ sinh',N'Bộ phận Hậu cần',N'Nhân viên vệ sinh',NULL,1),
(N'CS1',23,N'Nguyễn Thị Hằng',N'Nguyễn Thị Hằng',N'Nguyễn Thị Hằng',N'Điều dưỡng',N'Khoa Điều Dưỡng',N'Điều dưỡng',NULL,0),
(N'CS1',24,N'Vũ Thị Thu',N'Vũ Thị Thu',N'Vũ Thị Thu',N'Dược sĩ',N'Bộ phận Dược',N'Dược sĩ',NULL,0),
(N'CS1',25,N'Đỗ Ngọc Mai',N'Đỗ Ngọc Mai',N'Đỗ Ngọc Mai',N'Kế toán',N'Hành chính - Kế toán',N'Kế toán',NULL,0),
(N'CS1',26,N'Đinh Hà Nam',N'Đinh Hà Nam',N'Đinh Hà Nam',N'Xquang',N'Khoa Kỹ thuật viên',N'Kỹ thuật viên',NULL,0),
(N'CS1',27,N'Nguyễn Hà Chi',N'Nguyễn Hà Chi',N'Nguyễn Hà Chi',N'Xét Nghiệm',N'Khoa Xét nghiệm',N'Kỹ thuật viên',NULL,0),
(N'CS1',28,N'Nguyễn Phương Thảo',N'Nguyễn Phương Thảo',N'Nguyễn Phương Thảo',N'Điều Dưỡng',N'Khoa Điều Dưỡng',N'Điều dưỡng',NULL,0),
(N'CS2',9,N'Nguyễn Văn Binh',N'Nguyễn Văn Binh',N'Nguyễn Văn Binh',N'P.Giám Đốc',N'Ban Giám đốc',N'Phó Giám đốc',NULL,0),
(N'CS2',10,N'Lê Duy Khương',N'Lê Duy Khương',N'Lê Duy Khương',N'Bs',N'Khoa Bác sĩ',N'Bác sĩ',NULL,0),
(N'CS2',11,N'Nguyễn Văn Tú',N'Nguyễn Văn Tú',N'Nguyễn Văn Tú',N'Bác Sĩ',N'Khoa Bác sĩ',N'Bác sĩ',NULL,0),
(N'CS2',12,N'Trần Văn Ba',N'Trần Văn Ba',N'Trần Văn Ba',N'Bs',N'Khoa Bác sĩ',N'Bác sĩ',NULL,0),
(N'CS2',13,N'Nguyễn Thị Thu Hiền',N'Nguyễn Thị Thu Hiền',N'Nguyễn Thị Thu Hiền',N'HC',N'Hành chính - Kế toán',N'Nhân viên hành chính',NULL,0),
(N'CS2',14,N'Trần Thành Trung',N'Trần Thành Trung',N'Trần Thành Trung',N'XQ',N'Khoa Kỹ thuật viên',N'Kỹ thuật viên',NULL,0),
(N'CS2',15,N'Đỗ Thị Hằng',N'Đỗ Thị Hằng',N'Đỗ Thị Hằng',N'Xét Nghiệm',N'Khoa Xét nghiệm',N'Kỹ thuật viên',NULL,0),
(N'CS2',16,N'Nguyễn thị Hậu',N'Nguyễn thị Hậu',N'Nguyễn thị Hậu',N'Điều dưỡng',N'Khoa Điều Dưỡng',N'Điều dưỡng',NULL,0),
(N'CS2',17,N'Đỗ Thuỳ Chi',N'Đỗ Thuỳ Chi',N'Đỗ Thuỳ Chi',N'Y Tá',N'Khoa Điều Dưỡng',N'Điều dưỡng',NULL,0),
(N'CS2',18,N'Dương Thị Hoa',N'Dương Thị Hoa',N'Dương Thị Hoa',N'Y Tá',N'Khoa Điều Dưỡng',N'Điều dưỡng',NULL,0),
(N'CS2',19,N'Nguyễn Thị Nga',N'Nguyễn Thị Nga',N'Nguyễn Thị Nga',N'Y Tá',N'Khoa Điều Dưỡng',N'Điều dưỡng',NULL,0),
(N'CS2',20,N'Trần Đức Duy',N'Trần Đức Duy',N'Trần Đức Duy',N'HC',N'Hành chính - Kế toán',N'Nhân viên hành chính',NULL,0),
(N'CS2',21,N'Phạm Thị Thu Trang',N'Phạm Thị Thu Trang',N'Phạm Thị Thu Trang',N'Dược',N'Bộ phận Dược',N'Dược sĩ',NULL,0),
(N'CS2',22,N'Nguyễn Công Minh',N'Nguyễn Công Minh',N'Nguyễn Công Minh',N'Dược',N'Bộ phận Dược',N'Dược sĩ',NULL,0),
(N'CS2',23,N'Trần Thị Phương Anh',N'Trần Thị Phương Anh',N'Trần Thị Phương Anh',N'HC',N'Hành chính - Kế toán',N'Nhân viên hành chính',NULL,0),
(N'CS2',24,N'Phùng Thị Tuyển',N'Phùng Thị Tuyển',N'Phùng Thị Tuyển',N'Vệ sinh',N'Bộ phận Hậu cần',N'Nhân viên vệ sinh',NULL,0),
(N'CS2',25,N'Trần Thị Ngọc Ánh',N'Trần Thị Ngọc Ánh',N'Trần Thị Ngọc Ánh',N'Dược',N'Bộ phận Dược',N'Dược sĩ',NULL,0),
(N'CS2',26,N'Trịnh Thị Thanh Thảo',N'Trịnh Thị Thanh Thảo',N'Trịnh Thị Thanh Thảo',N'XQ',N'Khoa Kỹ thuật viên',N'Kỹ thuật viên',NULL,0);

BEGIN TRY
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRANSACTION;
    IF EXISTS (SELECT SiteCode FROM @Roster GROUP BY SiteCode HAVING COUNT(*) <> CASE SiteCode WHEN N'CS1' THEN 20 ELSE 18 END)
        THROW 51000, N'Unexpected roster size.', 1;
    IF EXISTS (SELECT 1 FROM @Roster r WHERE NOT EXISTS (SELECT 1 FROM dbo.sites s WHERE s.site_code=r.SiteCode))
        THROW 51001, N'CS1 or CS2 is missing.', 1;
    IF EXISTS (
        SELECT r.SiteCode,r.SourceRow FROM @Roster r JOIN dbo.staff s WITH (UPDLOCK,HOLDLOCK)
        ON LTRIM(RTRIM(s.full_name)) COLLATE Vietnamese_100_CI_AS IN (r.FullName COLLATE Vietnamese_100_CI_AS,r.ExistingName COLLATE Vietnamese_100_CI_AS)
        GROUP BY r.SiteCode,r.SourceRow HAVING COUNT(*) > 1)
        THROW 51002, N'Ambiguous employee names; no changes applied.', 1;
    UPDATE r SET StaffId=s.staff_id FROM @Roster r JOIN dbo.staff s
        ON LTRIM(RTRIM(s.full_name)) COLLATE Vietnamese_100_CI_AS IN (r.FullName COLLATE Vietnamese_100_CI_AS,r.ExistingName COLLATE Vietnamese_100_CI_AS);

    SELECT r.SiteCode,r.SourceRow,r.SourceName,r.FullName,s.staff_code,oldSite.site_code AS PreviousSite,
        r.DepartmentName,r.PositionName,r.DateJoined,
        CASE WHEN r.StaffId IS NULL THEN N'CREATE' ELSE N'UPDATE' END AS PlannedAction,
        CASE WHEN r.StaffId IS NULL AND r.DateJoined IS NULL THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END AS NeedsDefaultDate
    FROM @Roster r LEFT JOIN dbo.staff s ON s.staff_id=r.StaffId
        LEFT JOIN dbo.sites oldSite ON oldSite.site_id=s.site_id ORDER BY r.SiteCode,r.SourceRow;
    SELECT s.staff_code,s.full_name,t.site_code FROM dbo.staff s
        LEFT JOIN dbo.sites t ON t.site_id=s.site_id
        WHERE NOT EXISTS (SELECT 1 FROM @Roster r WHERE r.StaffId=s.staff_id) ORDER BY s.full_name;
    IF @Apply=0 BEGIN ROLLBACK TRANSACTION; RETURN; END;
    IF @ConfirmAliases=0 THROW 51003, N'Confirm the four name mappings before applying.', 1;
    IF @AllowPlaceholderDate=0 AND EXISTS (SELECT 1 FROM @Roster WHERE StaffId IS NULL AND DateJoined IS NULL)
        THROW 51004, N'Missing join dates require explicit approval.', 1;
    -- Deactivation is deliberately not supported by this import; unlisted staff stay unchanged.
    IF @DeactivateUnlisted=1 THROW 51005, N'Unlisted employees must be preserved.', 1;

    DECLARE @Accounts TABLE (SiteCode nvarchar(10),SourceRow int,Username nvarchar(50),PasswordHash nvarchar(255));
    INSERT @Accounts SELECT SiteCode,SourceRow,Username,PasswordHash FROM OPENJSON(@NewAccountsJson)
    WITH (SiteCode nvarchar(10),SourceRow int,Username nvarchar(50),PasswordHash nvarchar(255));
    IF EXISTS (SELECT 1 FROM @Roster r WHERE StaffId IS NULL AND NOT EXISTS
        (SELECT 1 FROM @Accounts a WHERE a.SiteCode=r.SiteCode AND a.SourceRow=r.SourceRow AND LEN(a.PasswordHash)>50))
        THROW 51006, N'Use the companion runner to provision new employee credentials.', 1;

    INSERT dbo.positions (position_id,name,status)
    SELECT NEWID(),r.PositionName,N'active' FROM @Roster r
    WHERE NOT EXISTS (SELECT 1 FROM dbo.positions p WHERE p.name=r.PositionName) GROUP BY r.PositionName;
    IF EXISTS (SELECT 1 FROM @Roster r WHERE NOT EXISTS (SELECT 1 FROM dbo.departments d WHERE d.name=r.DepartmentName))
        THROW 51007, N'A mapped department is missing.', 1;

    DECLARE @SiteCode nvarchar(10),@SourceRow int,@Name nvarchar(100),@Dept nvarchar(100),@Position nvarchar(100),@Job nvarchar(100),@Joined date;
    DECLARE roster_cursor CURSOR LOCAL FAST_FORWARD FOR
        SELECT SiteCode,SourceRow,FullName,DepartmentName,PositionName,SourceJob,DateJoined FROM @Roster WHERE StaffId IS NULL ORDER BY SiteCode,SourceRow;
    OPEN roster_cursor;
    FETCH NEXT FROM roster_cursor INTO @SiteCode,@SourceRow,@Name,@Dept,@Position,@Job,@Joined;
    WHILE @@FETCH_STATUS=0
    BEGIN
        DECLARE @UserId uniqueidentifier=NEWID(),@StaffId uniqueidentifier=NEWID();
        DECLARE @Code nvarchar(20)=@SiteCode+N'-'+RIGHT(N'000'+CAST(@SourceRow AS nvarchar(3)),3);
        DECLARE @Suffix int=0;
        WHILE EXISTS (SELECT 1 FROM dbo.staff WHERE staff_code=@Code)
        BEGIN
            SET @Suffix+=1;
            SET @Code=@SiteCode+N'-'+RIGHT(N'000'+CAST(@SourceRow AS nvarchar(3)),3)+N'-'+CAST(@Suffix AS nvarchar(5));
        END;
        INSERT dbo.users (user_id,username,normalized_username,full_name,role,account_status,is_provisioned,security_version,password_hash)
        SELECT @UserId,Username,UPPER(Username),@Name,N'employee',N'active',1,0,PasswordHash
        FROM @Accounts WHERE SiteCode=@SiteCode AND SourceRow=@SourceRow;
        IF @@ROWCOUNT<>1 THROW 51008, N'Account mapping is not unique.', 1;
        INSERT dbo.staff (staff_id,user_id,staff_code,full_name,department_id,position_id,scope_of_practice,date_joined,dependent_count,status,site_id)
        VALUES (@StaffId,@UserId,@Code,@Name,(SELECT department_id FROM dbo.departments WHERE name=@Dept),
            (SELECT position_id FROM dbo.positions WHERE name=@Position),@Job,COALESCE(@Joined,CONVERT(date,'20260801',112)),0,N'active',
            (SELECT site_id FROM dbo.sites WHERE site_code=@SiteCode));
        UPDATE @Roster SET StaffId=@StaffId WHERE SiteCode=@SiteCode AND SourceRow=@SourceRow;
        FETCH NEXT FROM roster_cursor INTO @SiteCode,@SourceRow,@Name,@Dept,@Position,@Job,@Joined;
    END;
    CLOSE roster_cursor;
    DEALLOCATE roster_cursor;

    UPDATE s SET site_id=t.site_id,department_id=d.department_id,
        position_id=CASE WHEN s.department_id=d.department_id AND s.position_id IS NOT NULL THEN s.position_id ELSE p.position_id END,
        date_joined=COALESCE(r.DateJoined,s.date_joined),status=N'active',date_left=NULL,updated_at=SYSUTCDATETIME()
    FROM dbo.staff s JOIN @Roster r ON r.StaffId=s.staff_id
        JOIN dbo.sites t ON t.site_code=r.SiteCode
        JOIN dbo.departments d ON d.name=r.DepartmentName JOIN dbo.positions p ON p.name=r.PositionName;
    UPDATE u SET account_status=N'active',updated_at=SYSUTCDATETIME()
    FROM dbo.users u JOIN dbo.staff s ON s.user_id=u.user_id JOIN @Roster r ON r.StaffId=s.staff_id;
    -- Preserve department managers, existing roles, login names, passwords and historical staff codes.
    IF EXISTS (SELECT 1 FROM @Roster r JOIN dbo.staff s ON s.staff_id=r.StaffId
        JOIN dbo.sites t ON t.site_id=s.site_id JOIN dbo.users u ON u.user_id=s.user_id
        WHERE t.site_code<>r.SiteCode OR s.status<>N'active' OR u.account_status<>N'active')
        THROW 51009, N'Post-update verification failed.', 1;
    COMMIT TRANSACTION;
    SELECT r.SiteCode,COUNT(*) AS MatchedEmployees FROM @Roster r GROUP BY r.SiteCode;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
