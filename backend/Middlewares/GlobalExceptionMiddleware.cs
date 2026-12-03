using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.Common.Exceptions;

namespace Vnc.HRMS.Middlewares;

public sealed class GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger, IWebHostEnvironment environment)
{
    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers.CacheControl = "no-store";
        try { await next(context); }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (context.Response.HasStarted) throw;
            var (status, message) = error switch
            {
                AppException known => (known.StatusCode, known.Message),
                DbUpdateConcurrencyException => (409, "Dữ liệu vừa được cập nhật. Vui lòng tải lại và thử lại."),
                DbUpdateException update when update.InnerException is SqlException sql && sql.Number is 2601 or 2627
                    => (409, MapUniqueViolationMessage(sql.Message)),
                SqlException => (503, "Không kết nối được cơ sở dữ liệu. Vui lòng thử lại sau."),
                _ => (500, "Không hoàn tất được yêu cầu. Vui lòng thử lại hoặc liên hệ quản trị viên.")
            };
            if (status >= 500)
            {
                if (environment.IsDevelopment()) logger.LogError(error, "Request failed; trace: {TraceId}", context.TraceIdentifier);
                else logger.LogError("Request failed: {ErrorType}; trace: {TraceId}", error.GetType().Name, context.TraceIdentifier);
            }
            context.Response.StatusCode = status;
            if (error is AppException { Field: not null } knownField)
            {
                await context.Response.WriteAsJsonAsync(new { message, field = knownField.Field, traceId = context.TraceIdentifier }, context.RequestAborted);
            }
            else
            {
                await context.Response.WriteAsJsonAsync(new { message, traceId = context.TraceIdentifier }, context.RequestAborted);
            }
        }
    }

    private static string MapUniqueViolationMessage(string? sqlMessage)
    {
        if (!string.IsNullOrEmpty(sqlMessage))
        {
            if (sqlMessage.Contains("IX_departments_name", StringComparison.OrdinalIgnoreCase))
                return "Tên khoa/phòng đã tồn tại trong hệ thống (mỗi khoa/phòng phải có tên riêng biệt).";
            if (sqlMessage.Contains("IX_departments_dept_code", StringComparison.OrdinalIgnoreCase))
                return "Mã khoa/phòng đã tồn tại trong hệ thống.";
            if (sqlMessage.Contains("IX_procedure_services_service_code", StringComparison.OrdinalIgnoreCase))
                return "Mã dịch vụ thủ thuật đã tồn tại trong hệ thống.";
            if (sqlMessage.Contains("IX_procedure_machines_machine_code", StringComparison.OrdinalIgnoreCase))
                return "Mã máy thủ thuật đã tồn tại trong hệ thống.";
            if (sqlMessage.Contains("IX_procedure_execution_sessions_active_machine", StringComparison.OrdinalIgnoreCase))
                return "Máy thủ thuật này hiện đang bận thực hiện một ca khác.";
            if (sqlMessage.Contains("IX_procedure_execution_sessions_active_slip", StringComparison.OrdinalIgnoreCase))
                return "Phiếu thủ thuật này đã được nạp vào một máy khác.";
            if (sqlMessage.Contains("IX_ScheduleCoverage", StringComparison.OrdinalIgnoreCase))
                return "Phân công cơ sở/phòng của khoa đã tồn tại.";
        }
        return "Tên đăng nhập, email, mã hoặc hồ sơ liên kết đã được sử dụng.";
    }
}
