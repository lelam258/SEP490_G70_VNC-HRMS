namespace Vnc.HRMS.Models.Organization;

public sealed class Department
{
    public Guid DepartmentId { get; set; }
    public string DeptCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public Guid? ManagerId { get; set; }
    /// <summary>Mức điều kiện lao động tính phép năm mặc định: normal_12 | hazardous_14 | special_16</summary>
    public string HazardLevel { get; set; } = "normal_12";
    public string Status { get; set; } = "active";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
