namespace Vnc.HRMS.Models;

public sealed class ProcedureExecutionSession
{
    public Guid SessionId { get; set; }
    public Guid SlipId { get; set; }
    public Guid MachineId { get; set; }
    public Guid? OperatorStaffId { get; set; }
    public string Status { get; set; } = "ready"; // "ready" | "running" | "paused" | "machine_completed" | "aborted"
    public DateTime? StartedAt { get; set; }
    public DateTime? SegmentStartedAtUtc { get; set; }
    public DateTime? PausedAt { get; set; }
    public int AccumulatedSimulatedSeconds { get; set; }
    public int AccumulatedPausedSeconds { get; set; }
    public DateTime? EndedAt { get; set; }
    public int? ActualDurationMinutes { get; set; }
    public string? ActualStartTimeText { get; set; }
    public string? ActualEndTimeText { get; set; }
    public bool IsSimulated { get; set; } = true;
    public int TimeScale { get; set; } = 1;
    public string? TelemetrySummaryJson { get; set; }
    public string? AbortReason { get; set; }
    public DateTime? LastHeartbeatAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public byte[] Version { get; set; } = [];
}
