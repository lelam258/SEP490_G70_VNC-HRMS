namespace Vnc.HRMS.Models;

public sealed class ProcedureMachine
{
    public Guid MachineId { get; set; }
    public string MachineCode { get; set; } = string.Empty;
    public string MachineName { get; set; } = string.Empty;
    public string MachineType { get; set; } = "other";
    public string? Model { get; set; }
    public string? SerialNumber { get; set; }
    public Guid? FacilityId { get; set; }
    public Guid? DepartmentId { get; set; }
    public string? RoomName { get; set; }
    public string? TelemetrySchemaJson { get; set; }
    public DateOnly? CalibrationExpiryDate { get; set; }
    public string Status { get; set; } = "active"; // "active" | "maintenance" | "retired"
    public string MachineApiKey { get; set; } = string.Empty;
    public DateTime? LastHeartbeatAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
