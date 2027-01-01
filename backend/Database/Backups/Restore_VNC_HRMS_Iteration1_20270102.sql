-- Khôi phục toàn bộ cơ sở dữ liệu VNC_HRMS_Iteration1 về thời điểm 2027-01-02
-- Cách chạy bằng sqlcmd (PowerShell):
--   sqlcmd -S localhost -E -C -i "F:\SEP490_G70_VNC-HRMS\backend\Database\Backups\Restore_VNC_HRMS_Iteration1_20270102.sql"

USE master;
GO

ALTER DATABASE [VNC_HRMS_Iteration1] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
GO

RESTORE DATABASE [VNC_HRMS_Iteration1]
FROM DISK = N'F:\SEP490_G70_VNC-HRMS\backend\Database\Backups\VNC_HRMS_Iteration1_backup_20270102.bak'
WITH REPLACE, RECOVERY;
GO

ALTER DATABASE [VNC_HRMS_Iteration1] SET MULTI_USER;
GO

PRINT N'Đã khôi phục thành công VNC_HRMS_Iteration1 từ bản sao lưu 2027-01-02.';
GO
