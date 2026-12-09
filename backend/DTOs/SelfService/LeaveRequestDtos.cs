using Microsoft.AspNetCore.Http;

namespace Vnc.HRMS.DTOs.SelfService;

public sealed record LeaveTypeDto(string Code, string Name, string? Description = null, bool IsPaid = true);

public sealed record CreateLeaveRequestInput
{
    public string LeaveType { get; init; } = string.Empty;
    public Guid? PolicyRuleId { get; init; }
    /// <summary>full | morning | afternoon</summary>
    public string? HalfDaySession { get; init; }
    public DateOnly? EventDate { get; init; }
    public DateOnly StartDate { get; init; }
    public DateOnly EndDate { get; init; }
    public string Reason { get; init; } = string.Empty;
    public IFormFile? Attachment { get; init; }
}

public sealed record UpdateLeaveRequestInput
{
    public string LeaveType { get; init; } = string.Empty;
    public Guid? PolicyRuleId { get; init; }
    /// <summary>full | morning | afternoon</summary>
    public string? HalfDaySession { get; init; }
    public DateOnly? EventDate { get; init; }
    public DateOnly StartDate { get; init; }
    public DateOnly EndDate { get; init; }
    public string Reason { get; init; } = string.Empty;
    /// <summary>A new file replaces the current attachment.</summary>
    public IFormFile? Attachment { get; init; }
    /// <summary>Removes the current attachment when no new file is sent.</summary>
    public bool RemoveAttachment { get; init; }
}

public sealed record LeaveRequestSummaryDto(
    Guid RequestId,
    string LeaveType,
    string LeaveTypeName,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal TotalDays,
    string? Reason,
    string? AttachmentUrl,
    string Status,
    DateTime? CreatedAt,
    Guid? PolicyRuleId = null,
    string? PolicySubCode = null,
    string? PolicyRuleName = null,
    string? HalfDaySession = null,
    DateOnly? EventDate = null,
    string? PayerTypeSnapshot = null
);

public sealed record LeaveRequestDetailDto(
    Guid RequestId,
    string LeaveType,
    string LeaveTypeName,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal TotalDays,
    string? Reason,
    string? AttachmentUrl,
    string Status,
    string? ApprovedByName,
    DateTime? ApprovedAt,
    string? RejectedReason,
    DateTime? CreatedAt,
    DateTime? UpdatedAt,
    Guid? PolicyRuleId = null,
    string? PolicySubCode = null,
    string? PolicyRuleName = null,
    string? HalfDaySession = null,
    DateOnly? EventDate = null,
    string? PayerTypeSnapshot = null
);
