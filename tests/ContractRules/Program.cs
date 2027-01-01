using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.Controllers;
using Vnc.HRMS.DTOs.Employees;
using Vnc.HRMS.Models;
using Vnc.HRMS.Services;
using Vnc.HRMS.Services.Rules;

static void Check(bool ok, string name) { if (!ok) throw new Exception(name); Console.WriteLine($"PASS {name}"); }
static void Reject(Action action, int status, string name)
{
    var rejected = false;
    try { action(); } catch (AppException e) { rejected = e.StatusCode == status; }
    Check(rejected, name);
}

var today = new DateOnly(2026, 11, 4);

// Configurable BHXH & Union rules:
// - Probation & Intern are always locked OFF even if stale history has IsInsuranceEligible = true.
// - Official (fixed/indefinite) defaults ON and can opt OFF (e.g. second-contract doctor already insured elsewhere).
// - Part-time defaults OFF and can opt ON (Social Insurance Law 2024 for >= 1 month part-time contracts).
foreach (var (group, type, requestedIns, expectedIns) in new[]
{
    (ContractRules.Official, ContractRules.FixedTerm, true, true),
    (ContractRules.Official, ContractRules.Indefinite, true, true),
    (ContractRules.Official, ContractRules.FixedTerm, false, false),
    (ContractRules.Official, ContractRules.Probation, true, false),
    (ContractRules.PartTime, ContractRules.FixedTerm, false, false),
    (ContractRules.PartTime, ContractRules.FixedTerm, true, true),
    (ContractRules.Intern, ContractRules.FixedTerm, true, false)
})
{
    var contract = new Vnc.HRMS.Models.Employees.Contract { EmploymentGroup = group, ContractType = type, IsInsuranceEligible = requestedIns };
    var history = new Vnc.HRMS.Models.Employees.ContractSalaryHistory { InsuranceSalaryBasis = 5_000_000m, IsInsuranceEligible = requestedIns };
    var basis = ContractSalaryRules.InsuranceBasis(contract, history);
    var (salary, chargeUnion) = PayrollPeriodRules.ContributionInputs(basis, 10_000_000m, false, PayrollDefaults.UnionFee);
    var result = PayrollFormula.Calculate(new PayrollFormulaInput(10_000_000m, salary, chargeUnion, 0));
    Check(result.Step2_InsuranceDeduction == (expectedIns ? 525_000m : 0m)
        && result.Step2_UnionFeeDeduction == (expectedIns ? PayrollDefaults.UnionFee : 0m), $"Group {group}, {type} (ins={requestedIns}) deductions");
}
// Decoupled BHXH and Union Fee checks
Check(PayrollPeriodRules.ContributionInputs(5_000_000m, 10_000_000m, false, 100_000m, isUnionMember: false) == (5_000_000m, false),
    "Insured part-time without union membership pays BHXH only (no union fee)");
Check(PayrollPeriodRules.ContributionInputs(null, 10_000_000m, false, 100_000m, isUnionMember: true) == (0m, true),
    "Uninsured official with union membership pays union fee only (no BHXH)");
Check(ContractRules.RuleMatchesStaffContract(ContractRules.ScopeOfficialLongTerm, "social_insurance", ContractRules.ScopePartTime, isInsuranceEligible: true),
    "Part-time staff with BHXH enabled is eligible for social_insurance leave rules (sick/maternity)");
Check(!ContractRules.RuleMatchesStaffContract(ContractRules.ScopeOfficialLongTerm, "social_insurance", ContractRules.ScopePartTime, isInsuranceEligible: false),
    "Part-time staff without BHXH is NOT eligible for social_insurance leave rules");
Check(!ContractRules.RuleMatchesStaffContract(ContractRules.ScopeOfficialLongTerm, "employer", ContractRules.ScopePartTime, isInsuranceEligible: true),
    "Part-time staff with BHXH enabled is still NOT eligible for employer-paid annual leave");
Check(ContractSalaryRules.InsuranceBasis(null, null) is null, "No deductions without a contract");
Check(PayrollPeriodRules.ContributionInputs(5_000_000m, 0m, false, 100_000m) == (0m, false), "No deductions without earnings");
Check(PayrollPeriodRules.ContributionInputs(5_000_000m, 1_000_000m, true, 100_000m) == (0m, true), "Insurance exemption preserves union fee");
Check(ContractRules.DefaultGroup("Hợp đồng bán thời gian / CTV") == ContractRules.PartTime
    && ContractRules.DefaultGroup("Hợp đồng thực tập") == ContractRules.Intern, "Legacy contract types keep their groups");
Reject(() => ContractRules.ValidateGroup("unknown"), 400, "Invalid employment group rejected");

// ---- Displayed status (task 20 list, task 22 detail) ----
Check(ContractRules.DisplayStatus("active", new(2025, 1, 1), null, today) == "active", "Indefinite contract stays active");
Check(ContractRules.DisplayStatus("active", new(2025, 1, 1), new(2026, 11, 3), today) == "expired", "Ended yesterday is expired");
Check(ContractRules.DisplayStatus("active", new(2025, 1, 1), today, today) == "expiring", "Ending today is expiring, not expired");
Check(ContractRules.DisplayStatus("active", new(2025, 1, 1), today.AddDays(30), today) == "expiring", "Ending in 30 days is expiring");
Check(ContractRules.DisplayStatus("active", new(2025, 1, 1), today.AddDays(31), today) == "active", "Ending in 31 days is active");
Check(ContractRules.DisplayStatus("active", today.AddDays(1), null, today) == "upcoming", "Starting tomorrow is upcoming");
Check(ContractRules.DisplayStatus("inactive", new(2025, 1, 1), null, today) == "inactive", "Stored inactive wins over dates");

// ---- Term vs contract type (tasks 21, 23) ----
ContractRules.EnsureTerm(ContractRules.Indefinite, new(2025, 1, 1), null);
Check(true, "Indefinite contract without end date accepted");
ContractRules.EnsureTerm("Hợp đồng xác định thời hạn (12 tháng)", new(2026, 1, 1), new(2026, 12, 31));
Check(true, "Legacy fixed-term label with end date accepted");
Reject(() => ContractRules.EnsureTerm(ContractRules.Indefinite, new(2025, 1, 1), new(2026, 1, 1)), 400, "Indefinite contract rejects end date");
Reject(() => ContractRules.EnsureTerm(ContractRules.FixedTerm, new(2025, 1, 1), null), 400, "Fixed-term contract requires end date");
Reject(() => ContractRules.EnsureTerm(ContractRules.Probation, new(2025, 2, 1), new(2025, 1, 1)), 400, "End before start rejected");
Reject(() => ContractRules.EnsureTerm(ContractRules.Indefinite, default, null), 400, "Missing start date rejected");
ContractRules.EnsureTerm(ContractRules.Probation, new(2026, 1, 1), new DateOnly(2026, 1, 1).AddDays(ContractRules.MaxProbationDays - 1));
Check(true, "Probation up to 180 days accepted");
Reject(() => ContractRules.EnsureTerm(ContractRules.Probation, new(2026, 1, 1), new DateOnly(2026, 1, 1).AddDays(ContractRules.MaxProbationDays)), 400, "Probation exceeding 180 days rejected");

// ---- Contract type vs employment group & default tax method ----
ContractRules.EnsureTypeAndGroup(ContractRules.Official, ContractRules.Indefinite);
ContractRules.EnsureTypeAndGroup(ContractRules.Official, ContractRules.FixedTerm);
ContractRules.EnsureTypeAndGroup(ContractRules.Official, ContractRules.Probation);
ContractRules.EnsureTypeAndGroup(ContractRules.PartTime, ContractRules.FixedTerm);
ContractRules.EnsureTypeAndGroup(ContractRules.PartTime, ContractRules.Indefinite);
ContractRules.EnsureTypeAndGroup(ContractRules.Intern, ContractRules.FixedTerm);
Check(true, "Valid contract type and employment group combinations accepted");
Reject(() => ContractRules.EnsureTypeAndGroup(ContractRules.Intern, ContractRules.Indefinite), 400, "Intern cannot have indefinite contract");
Reject(() => ContractRules.EnsureTypeAndGroup(ContractRules.Intern, ContractRules.Probation), 400, "Intern cannot have probation contract");
Reject(() => ContractRules.EnsureTypeAndGroup(ContractRules.PartTime, ContractRules.Probation), 400, "Part-time cannot have probation contract");
Check(ContractRules.DefaultTaxMethod(ContractRules.Official, ContractRules.FixedTerm) == "progressive"
    && ContractRules.DefaultTaxMethod(ContractRules.Official, ContractRules.Indefinite) == "progressive"
    && ContractRules.DefaultTaxMethod(ContractRules.Official, ContractRules.Probation) == "flat_10"
    && ContractRules.DefaultTaxMethod(ContractRules.PartTime, ContractRules.FixedTerm) == "flat_10"
    && ContractRules.DefaultTaxMethod(ContractRules.Intern, ContractRules.FixedTerm) == "progressive",
    "Default PIT method matches contract type and employment group");

// ---- Salary derived from base salary (task 21) ----
Check(ContractRules.SalaryFromBase("monthly", 4_718_700m, 26m) == (181_488.46m, 4_718_700m), "Monthly base salary derives daily rate");
Check(ContractRules.SalaryFromBase("daily", 1_000_000m, 26m) == (1_000_000m, 26_000_000m), "Daily rate derives monthly salary");
Reject(() => ContractRules.SalaryFromBase("monthly", 0m, 26m), 400, "Zero base salary rejected");
Reject(() => ContractRules.SalaryFromBase("monthly", 5_000_000m, 0m), 400, "Zero standard working days rejected");
Reject(() => ContractRules.SalaryFromBase("monthly", 5_000_000m, 32m), 400, "More than 31 standard working days rejected");

// ---- Payroll rate parameter values (duty multiplier may exceed 100%) ----
PayrollParameterRules.EnsureRateConfigValue("percent", 150m, "Giá trị tham số");
Check(true, "After-hours duty multiplier 150% accepted");
PayrollParameterRules.EnsureRateConfigValue("percent", 500m, "Giá trị tham số");
Check(true, "Rate percent at 500% cap accepted");
Reject(() => PayrollParameterRules.EnsureRateConfigValue("percent", 500.1m, "Giá trị tham số"), 400, "Rate percent above 500% rejected");
Reject(() => PayrollParameterRules.EnsureRateConfigValue("percent", -1m, "Giá trị tham số"), 400, "Negative rate percent rejected");
PayrollParameterRules.EnsureRateConfigValue("vnd", 200_000m, "Giá trị tham số");
Check(true, "VND duty rate accepted");
Reject(() => PayrollParameterRules.EnsureTypedValue("percent", 150m, "Tỷ lệ"), 400, "Insurance/tax/allowance percent still capped at 100%");

Check(ContractRules.ResolveProbationPercent(ContractRules.Official, ContractRules.Probation, null) == 85m, "Probation defaults to 85%");
Check(ContractRules.ResolveProbationPercent(ContractRules.Official, "probation", 95m) == 95m, "Higher negotiated probation percentage");
Reject(() => ContractRules.ResolveProbationPercent(ContractRules.Official, "probation", 84m), 400, "Reject below 85%");
Reject(() => ContractRules.ResolveProbationPercent(ContractRules.Intern, "probation", 85m), 400, "Internship cannot be probation");
Reject(() => ContractRules.ResolveProbationPercent(ContractRules.PartTime, "probation", 85m), 400, "Part-time cannot be probation");
Check(ContractRules.ResolveProbationPercent(ContractRules.Official, "probation", null, true) is null, "Legacy contracts are not reduced twice");
Check(ContractRules.SalaryFromBase("monthly", 0, 26m, true) == (0m, 0m), "Zero wage allowed for interns");
Reject(() => ContractRules.SalaryFromBase("daily", 100m, 26m, true), 400, "Reject a paid rate on unpaid internship");

// ---- Approved leave is unpaid unless its leave type is configured as paid ----
var octStart = new DateOnly(2026, 10, 1); var octEnd = new DateOnly(2026, 10, 31);
Vnc.HRMS.Models.LeaveRequest Leave(string type) => new()
{
    RequestId = Guid.NewGuid(), StaffId = Guid.NewGuid(), LeaveType = type,
    StartDate = new(2026, 10, 5), EndDate = new(2026, 10, 5), TotalDays = 1m, Status = "approved"
};
PayrollPeriodRules.StaffAttendanceCalculationMetrics LeaveMetrics(string type, Dictionary<string, bool> isPaid)
    => PayrollPeriodRules.ComputeStaffAttendanceMetrics(octStart, octEnd, [], [], [Leave(type)], isPaid);
var unknownType = LeaveMetrics("legacy_type", new() { ["unpaid"] = false });
Check(unknownType.PaidLeaveDays == 0m && unknownType.UnpaidLeaveDays == 1m && unknownType.TotalWorkDays == 0m,
    "Leave type missing from the catalogue is unpaid");
var unpaidType = LeaveMetrics("unpaid", new() { ["unpaid"] = false });
Check(unpaidType.PaidLeaveDays == 0m && unpaidType.TotalWorkDays == 0m, "Leave type configured as unpaid earns no workday");
var paidType = LeaveMetrics("personal_paid", new() { ["personal_paid"] = true });
Check(paidType.PaidLeaveDays == 1m && paidType.TotalWorkDays == 1m, "Leave type configured as paid still counts as a workday");

// ---- 14+ working days without salary (unpaid leave or maternity) means no insurance that month ----
Vnc.HRMS.Models.LeaveRequest LeaveRange(string type, int from, int to, decimal? totalDays = null) => new()
{
    RequestId = Guid.NewGuid(), StaffId = Guid.NewGuid(), LeaveType = type,
    StartDate = new(2026, 10, from), EndDate = new(2026, 10, to), TotalDays = totalDays, Status = "approved"
};
PayrollPeriodRules.StaffAttendanceCalculationMetrics RangeMetrics(params Vnc.HRMS.Models.LeaveRequest[] leaves)
    => PayrollPeriodRules.ComputeStaffAttendanceMetrics(octStart, octEnd, [], [], leaves, new Dictionary<string, bool> { ["unpaid"] = false, ["maternity"] = false, ["personal_paid"] = true });
// total_days là số ngày phải đi làm theo lịch trong khoảng nghỉ, đếm lúc gửi đơn
var unpaid13 = RangeMetrics(LeaveRange("unpaid", 1, 15, 13m));
Check(unpaid13.LeaveDaysWithoutSalary == 13m && !PayrollPeriodRules.IsInsuranceExemptMonth(unpaid13), "13 unpaid working days still pay insurance");
var unpaid14 = RangeMetrics(LeaveRange("unpaid", 1, 16, 14m));
Check(unpaid14.LeaveDaysWithoutSalary == 14m && PayrollPeriodRules.IsInsuranceExemptMonth(unpaid14), "14 unpaid working days skip insurance");
var maternity14Calendar = RangeMetrics(LeaveRange("maternity", 18, 31, 12m));
Check(maternity14Calendar.MaternityCalendarDays == 14m && !PayrollPeriodRules.IsInsuranceExemptMonth(maternity14Calendar),
    "14 calendar days of maternity with 12 scheduled days still pay insurance");
var mixed = RangeMetrics(LeaveRange("maternity", 19, 31, 12m), LeaveRange("unpaid", 12, 13, 2m));
Check(mixed.LeaveDaysWithoutSalary == 14m && PayrollPeriodRules.IsInsuranceExemptMonth(mixed), "Maternity plus unpaid leave add up to 14 working days");
var paidMaternity = PayrollPeriodRules.ComputeStaffAttendanceMetrics(octStart, octEnd, [], [], [LeaveRange("maternity", 1, 31)], new Dictionary<string, bool> { ["maternity"] = true });
Check(PayrollPeriodRules.IsInsuranceExemptMonth(paidMaternity) && paidMaternity.MaternityMonthRatio == 1m, "Full-month maternity skips insurance even if the leave type is marked paid");
var paidPersonal = RangeMetrics(LeaveRange("personal_paid", 1, 31));
Check(!PayrollPeriodRules.IsInsuranceExemptMonth(paidPersonal), "Paid leave keeps insurance");

// Payslip rows use the same month boundaries and leave shares as payroll.
var leaveCatalog = new Vnc.HRMS.Models.LeaveType[]
{
    new() { Code = "annual", Name = "Nghỉ phép năm", IsPaid = true },
    new() { Code = "personal_paid", Name = "Nghỉ việc riêng hưởng lương", IsPaid = true },
    new() { Code = "maternity", Name = "Nghỉ thai sản", Status = "inactive" },
    new() { Code = "unpaid", Name = "Nghỉ không lương" },
    new() { Code = "retired", Name = "Loại nghỉ đã ngừng", Status = "inactive" }
};
var leaveRows = PayrollPeriodRules.PayslipLeaves(mixed, leaveCatalog).ToDictionary(x => x.Code);
Check(leaveRows["annual"].Days == 0m && leaveRows["annual"].IsPaid == true && leaveRows["holiday"].Days is null,
    "Unused leave shows zero, missing holiday data stays unknown");
Check(leaveRows["maternity"].Days == 12m && leaveRows["unpaid"].Days == 2m && !leaveRows.ContainsKey("retired"),
    "Archived leave appears only when taken, with scheduled days");
Check(PayrollPeriodRules.PayslipLeaves(unknownType, leaveCatalog).Any(l => l.Code == "legacy_type" && l.Days == 1m),
    "Historical leave without a catalogue entry is still visible");
var paidHalf = LeaveRange("annual", 5, 5, 0.5m);
paidHalf.PayerTypeSnapshot = "employer";
paidHalf.HalfDaySession = "morning";
var policyDays = PayrollPeriodRules.ComputeStaffAttendanceMetrics(octStart, octEnd,
    [new() { WorkDate = paidHalf.StartDate, ValidationStatus = "confirmed", ShiftType = "main", ActualHours = 4m }],
    [], [paidHalf, paidHalf], new Dictionary<string, bool>(), holidayDates: new HashSet<DateOnly> { new(2026, 10, 6) });
var policyRows = PayrollPeriodRules.PayslipLeaves(policyDays, leaveCatalog).ToDictionary(x => x.Code);
Check(policyRows["annual"].Days == 0.5m && policyRows["holiday"].Days == 1m && policyDays.TotalWorkDays == 2m,
    "Payslip matches half a shift, approved half-day leave and a paid holiday without duplicates");
var transferLeave = LeaveRange("annual", 5, 7, 3m);
transferLeave.PayerTypeSnapshot = "employer";
var transferDays = PayrollPeriodRules.ComputeStaffAttendanceMetrics(octStart, octEnd, [], [], [transferLeave],
    new Dictionary<string, bool>(), holidayDates: new HashSet<DateOnly> { new(2026, 10, 6) },
    internshipDates: new HashSet<DateOnly> { new(2026, 10, 5), new(2026, 10, 6) });
Check(transferDays.TotalWorkDays == 1m && transferDays.LeaveDaysByType!["holiday"] == 0m
    && transferDays.LeaveDaysByType["annual"] == 1m, "Exclude paid leave and holidays during internship, preserve payer after transition");
var spanningLeave = LeaveRange("personal_paid", 30, 31, 1.5m);
spanningLeave.EndDate = octEnd.AddDays(1);
var overlapping = PayrollPeriodRules.ComputeStaffAttendanceMetrics(octStart, octEnd,
    [new() { WorkDate = octEnd, ValidationStatus = "confirmed", ShiftType = "main", ActualHours = 8m }],
    [], [spanningLeave, spanningLeave], new Dictionary<string, bool> { ["personal_paid"] = true });
Check(PayrollPeriodRules.PayslipLeaves(overlapping, leaveCatalog).Single(l => l.Code == "personal_paid").Days == 0.5m
    && overlapping.TotalWorkDays == 1.5m, "Clip at month end and avoid counting duplicate leave or paid leave on a worked day");

// ---- Leave days follow the employee's published schedule (unpublished weeks count every day Mon–Sun) ----
var nov30 = new DateOnly(2026, 11, 30); // Thứ Hai
var weekDates = Enumerable.Range(0, 7).Select(i => nov30.AddDays(i)).ToArray();
var publishedWeek = new HashSet<DateOnly> { nov30 };
var monToFri = weekDates.Take(5).ToHashSet();
Check(LeaveRules.CountLeaveDays(nov30, nov30.AddDays(6), publishedWeek, monToFri, nov30) == 5m,
    "Published Mon–Fri schedule: leave Mon–Sun counts 5 days (Saturday not counted)");
var sundayOnly = new HashSet<DateOnly> { nov30.AddDays(6) };
Check(LeaveRules.CountLeaveDays(nov30.AddDays(6), nov30.AddDays(6), publishedWeek, sundayOnly, nov30) == 1m,
    "Published Sunday shift: leave on that Sunday counts 1 day");
Reject(() => LeaveRules.CountLeaveDays(nov30.AddDays(5), nov30.AddDays(6), publishedWeek, monToFri, nov30), 400,
    "Published week: leave only on days without shifts is rejected");
Check(LeaveRules.CountLeaveDays(nov30, nov30.AddDays(6), new HashSet<DateOnly>(), new HashSet<DateOnly>(), nov30) == 7m,
    "Unpublished week counts every day Mon–Sun (7 days)");
Check(LeaveRules.CountLeaveDays(nov30, nov30.AddDays(13), publishedWeek, monToFri, nov30) == 12m,
    "Leave across a published and an unpublished week adds 5 + 7 days");
Check(LeaveRules.CountWorkingDays(nov30.AddDays(6), nov30.AddDays(6), nov30) == 1m, "Without a schedule a lone Sunday counts 1 day");
var sharesMonSun = LeaveRules.DailyShares(nov30, nov30.AddDays(6), 5m).ToArray();
Check(sharesMonSun.Length == 7 && Math.Round(sharesMonSun.Sum(x => x.Days), 2) == 5m,
    "Stored 5 days are spread over the 7 calendar days of the leave");
var sharesSunday = LeaveRules.DailyShares(nov30.AddDays(6), nov30.AddDays(6), 1m).ToArray();
Check(sharesSunday.Length == 1 && sharesSunday[0].Days == 1m, "A Sunday-only leave keeps its 1 stored day");
var octLeave = new Vnc.HRMS.Models.LeaveRequest { RequestId = Guid.NewGuid(), StaffId = Guid.NewGuid(), LeaveType = "unpaid",
    StartDate = new(2026, 10, 5), EndDate = new(2026, 10, 11), TotalDays = 5m, Status = "approved" };
var octLeaveMetrics = PayrollPeriodRules.ComputeStaffAttendanceMetrics(octStart, octEnd, [], [], [octLeave], new Dictionary<string, bool>());
Check(octLeaveMetrics.UnpaidLeaveDays == 5m, $"Payroll uses the stored leave days (got {octLeaveMetrics.UnpaidLeaveDays})");

// ---- Expired / inactive contracts cannot receive salary or allowance changes ----
var nov = new DateOnly(2026, 11, 28);
Reject(() => ContractRules.EnsureCompensationEditable("active", new(2025, 7, 1), new(2026, 6, 30), nov), 400, "Expired contract blocks salary/allowance changes");
Reject(() => ContractRules.EnsureCompensationEditable("inactive", new(2026, 1, 1), null, nov), 400, "Inactive contract blocks salary/allowance changes");
ContractRules.EnsureCompensationEditable("active", new(2026, 1, 1), new(2026, 11, 28), nov);
Check(true, "Contract ending today can still be edited");
ContractRules.EnsureCompensationEditable("active", new(2026, 12, 1), null, nov);
Check(true, "Upcoming contract can be set up before it starts");

// ---- Salary changes cannot reach back into a finalized payroll month ----
string[] lockedPayMonths = ["2026-02", "2026-03", "2026-10"];
Reject(() => PayrollParameterRules.EnsureLockedPeriodRule(lockedPayMonths, null, new LockedPeriodState(new(2026, 3, 15), null, "active"), true), 409,
    "New salary effective inside finalized March is rejected");
Reject(() => PayrollParameterRules.EnsureLockedPeriodRule(lockedPayMonths, null, new LockedPeriodState(new(2026, 6, 1), null, "active"), true), 409,
    "New salary from June is rejected because it would change finalized October");
PayrollParameterRules.EnsureLockedPeriodRule(lockedPayMonths, null, new LockedPeriodState(new(2026, 11, 1), null, "active"), true);
Check(true, "New salary from November (after the last finalized month) is accepted");

// ---- Only finalized/locked/exported periods are locked; approved stays editable ----
Check(PayrollPeriodRules.IsLockedStatus("finalized") && PayrollPeriodRules.IsLockedStatus(" Locked ") && PayrollPeriodRules.IsLockedStatus("exported"),
    "Finalized, locked and exported periods are locked");
Check(!PayrollPeriodRules.IsLockedStatus("approved") && !PayrollPeriodRules.IsLockedStatus("draft") && !PayrollPeriodRules.IsLockedStatus(null),
    "Approved and draft periods stay editable");

// ---- Payslips are released to staff at "approved"; inquiries only until the period is finalized ----
Check(PayrollPeriodRules.IsReleasedStatus("approved") && PayrollPeriodRules.IsReleasedStatus("finalized") && !PayrollPeriodRules.IsReleasedStatus("draft"),
    "Staff see payslips from approval onwards, not while draft");
Check(PayrollPeriodRules.IsOpenForInquiry("approved") && !PayrollPeriodRules.IsOpenForInquiry("finalized")
    && !PayrollPeriodRules.IsOpenForInquiry("locked") && !PayrollPeriodRules.IsOpenForInquiry("draft"),
    "Inquiries open only while the period is approved and not yet finalized");

// ---- Payroll periods can only be created during the month's consolidation window ----
var nov30Today = new DateOnly(2026, 11, 30);
PayrollPeriodRules.EnsureCanCreatePeriod(2026, 11, nov30Today);
Check(true, "November period can be created on 30/11");
PayrollPeriodRules.EnsureCanCreatePeriod(2026, 10, new DateOnly(2026, 11, 12));
Check(true, "October period can still be created on 12/11 (correction deadline)");
Reject(() => PayrollPeriodRules.EnsureCanCreatePeriod(2026, 10, nov30Today), 400, "October period is past its 12/11 deadline");
Reject(() => PayrollPeriodRules.EnsureCanCreatePeriod(2026, 3, nov30Today), 400, "Old March period cannot be created");
Reject(() => PayrollPeriodRules.EnsureCanCreatePeriod(2026, 12, nov30Today), 400, "December period cannot be created before 29/12");

// ---- Base pay follows the salary history in force on each worked day ----
var octDays = Enumerable.Range(1, 31).Select(d => new DateOnly(2026, 10, d)).Where(d => d.DayOfWeek != DayOfWeek.Sunday).ToList();
Vnc.HRMS.Models.AttendanceRecord Worked(DateOnly d) => new() { AttendanceId = Guid.NewGuid(), WorkDate = d, ShiftType = "main", ActualHours = 8m, ValidationStatus = "confirmed" };
var worked = octDays.Where(d => d.Day <= 12).Take(10).Concat(octDays.Where(d => d.Day >= 16).Take(10)).Select(Worked).ToList();
Vnc.HRMS.DTOs.Payroll.ContractSalarySegmentDto Seg(int from, int to, decimal monthly)
    => new(new(2026, 10, from), new(2026, 10, to), "monthly", 0m, monthly, 26m, null, "progressive", null);
// A shift on Sunday has the same base pay and overtime hours as the same shift on Monday.
foreach (var date in new[] { new DateOnly(2026, 10, 4), new DateOnly(2026, 10, 5) })
{
    var shift = Worked(date);
    shift.CheckIn = date.ToDateTime(new TimeOnly(8, 0));
    shift.CheckOut = date.ToDateTime(new TimeOnly(18, 0));
    var ordinary = OvertimeRules.ConfirmedBreakdown([shift], [], holidayDates: new HashSet<DateOnly>());
    Check(ordinary.WeekdayHours == 1m && OvertimeRules.ConfirmedDaytimeHolidayHours([shift], new HashSet<DateOnly>()) == 0m,
        $"{date.DayOfWeek} uses the ordinary OT rate and has no daytime premium");
    var holidaySet = new HashSet<DateOnly> { date };
    Check(OvertimeRules.ConfirmedBreakdown([shift], [], holidayDates: holidaySet).HolidayHours == 1m
        && OvertimeRules.ConfirmedDaytimeHolidayHours([shift], holidaySet) == 8m,
        "A configured holiday retains its own OT rate and daytime premium");
    var pay = PayrollPeriodRules.BasePayBySegments([Seg(1, 31, 13_000_000m)], 26m, [shift], [], new Dictionary<string, bool>());
    Check(pay == 500_000m && OvertimeRules.ConfirmedHours([shift], []) == 1m, $"{date.DayOfWeek} pays one ordinary day plus one OT hour");
}

var splitProbation = PayrollPeriodRules.BasePayBySegments([Seg(1, 15, 13_000_000m) with { ProbationPercent = 85m }, Seg(16, 31, 13_000_000m)], 26m, worked, [], new Dictionary<string, bool>());
Check(splitProbation == 9_250_000m, "Apply the probation percentage only to work during probation");
var raised = PayrollPeriodRules.BasePayBySegments([Seg(1, 15, 13_000_000m), Seg(16, 31, 15_600_000m)], 26m, worked, [], new Dictionary<string, bool>());
Check(raised == 11_000_000m, $"Mid-month raise pays 10 days x 500,000 + 10 days x 600,000 (got {raised:N0})");
var unchanged = PayrollPeriodRules.BasePayBySegments([Seg(1, 31, 13_000_000m)], 26m, worked, [], new Dictionary<string, bool>());
Check(unchanged == 10_000_000m, "Without a raise all 20 days use the same rate");
var lateStart = PayrollPeriodRules.BasePayBySegments([Seg(16, 31, 13_000_000m)], 26m, worked, [], new Dictionary<string, bool>());
Check(lateStart == 5_000_000m, "Days worked before the contract starts are not paid");
Check(PayrollPeriodRules.BasePayBySegments([], 26m, worked, [], new Dictionary<string, bool>()) == 0m, "No contract in force means no base pay");

// ---- Inline payslip edit: half-day work steps, whole duty counts ----
Check(PayrollPeriodRules.IsHalfDayStep(2m) && PayrollPeriodRules.IsHalfDayStep(2.5m) && PayrollPeriodRules.IsHalfDayStep(0m), "Whole and half work days are accepted");
Check(!PayrollPeriodRules.IsHalfDayStep(1.997m) && !PayrollPeriodRules.IsHalfDayStep(1.25m), "Fractional work days like 1.997 are rejected, not rounded to 2");
Check(PayrollPeriodRules.IsWholeCount(3m) && !PayrollPeriodRules.IsWholeCount(1.5m), "Duty counts must be whole shifts");

// ---- Access and data exposure ----
var authorize = typeof(ContractsController).GetCustomAttribute<AuthorizeAttribute>();
Check(authorize?.Policy == "HRManager", "Contract API restricted to HR Manager");
var listFields = typeof(ContractListItemDto).GetProperties().Select(p => p.Name).ToArray();
Check(!listFields.Any(n => n.Contains("Salary") && n != "SalaryType" || n.Contains("Rate") || n.Contains("Insurance")),
    "Contract list carries no salary amounts");

foreach (var title in new[] { "Bác sĩ", "Bác sỹ đa khoa", "Bác sỹ siêu âm tim mạch" })
{
    var doctor = new Vnc.HRMS.Models.Organization.Position { Name = title };
    Check(PayrollPeriodRules.IsDoctorPosition(doctor), $"Doctor duty rate applies to {title}");
}
Check(PayrollPeriodRules.DutyRateForEdit(0m, 0m, 200_000m, 85m) == 170_000m, "Trial doctor evening shift at 85%");

// ---- Leave contract scope classification & Sunday-as-normal-day rules ----
Check(ContractRules.ResolveLeaveContractScope(ContractRules.Official, ContractRules.Indefinite) == ContractRules.ScopeOfficialLongTerm,
    "Official indefinite maps to official_longterm scope");
Check(ContractRules.ResolveLeaveContractScope(ContractRules.Official, ContractRules.FixedTerm) == ContractRules.ScopeOfficialLongTerm,
    "Official fixed-term maps to official_longterm scope");
Check(ContractRules.ResolveLeaveContractScope(ContractRules.Official, ContractRules.Probation) == ContractRules.ScopeProbation,
    "Official probation maps to probation scope");
Check(ContractRules.ResolveLeaveContractScope(ContractRules.PartTime, ContractRules.FixedTerm) == ContractRules.ScopePartTime,
    "Part-time maps to part_time scope");
Check(ContractRules.ResolveLeaveContractScope(ContractRules.Intern, ContractRules.FixedTerm) == ContractRules.ScopeIntern,
    "Intern maps to intern scope");
Check(ContractRules.ResolveLeaveContractScope(null, null) == ContractRules.ScopeNone,
    "Missing contract maps to none scope");

Check(ContractRules.IsPaidHolidayEligible(ContractRules.Official, ContractRules.Indefinite)
    && ContractRules.IsPaidHolidayEligible(ContractRules.Official, ContractRules.Probation)
    && !ContractRules.IsPaidHolidayEligible(ContractRules.PartTime, ContractRules.FixedTerm)
    && !ContractRules.IsPaidHolidayEligible(ContractRules.Intern, ContractRules.FixedTerm),
    "Auto-credited paid holidays apply only to official long-term and probation, not part-time or intern");

Check(ContractRules.NormalizeLeaveContractScopes("probation, official_longterm") == "official_longterm,probation",
    "Contract scope normalization preserves canonical order");
Check(ContractRules.NormalizeLeaveContractScopes("official_longterm,probation,part_time,intern") == "all",
    "Selecting all 4 contract branches collapses to all");
Reject(() => ContractRules.NormalizeLeaveContractScopes("official_longterm,bogus"), 400,
    "Invalid contract scope token rejected");
Check(ContractRules.RuleMatchesContractScope("official_longterm,probation", ContractRules.ScopeProbation)
    && !ContractRules.RuleMatchesContractScope("official_longterm,probation", ContractRules.ScopePartTime)
    && ContractRules.RuleMatchesContractScope("all", ContractRules.ScopeNone),
    "Contract scope matching permits configured scopes and allows all-scope rules without contract");

// Sunday counts as a normal working day in LaborPolicyService.CountLeaveDaysWithPolicy (only Public Holidays excluded)
var testSunday = new DateOnly(2026, 10, 4); // Sunday
var testMonToSun = LaborPolicyService.CountLeaveDaysWithPolicy(new(2026, 10, 5), new(2026, 10, 11), "working_days", "full", new HashSet<DateOnly>());
Check(testMonToSun.Days == 7m && testMonToSun.ExcludedSundays == 0,
    "Mon–Sun working_days leave counts 7 full days (Sunday is a normal working day)");
var loneSundayLeave = LaborPolicyService.CountLeaveDaysWithPolicy(testSunday, testSunday, "working_days", "full", new HashSet<DateOnly>());
Check(loneSundayLeave.Days == 1m && loneSundayLeave.ExcludedSundays == 0,
    "Lone Sunday leave counts 1 working day");
var halfSundayLeave = LaborPolicyService.CountLeaveDaysWithPolicy(testSunday, testSunday, "working_days", "morning", new HashSet<DateOnly>());
Check(halfSundayLeave.Days == 0.5m, "Half-day Sunday leave counts 0.5 working day");
var holidayOnSunday = LaborPolicyService.CountLeaveDaysWithPolicy(testSunday, testSunday, "working_days", "full", new HashSet<DateOnly> { testSunday });
Check(holidayOnSunday.Days == 0m && holidayOnSunday.ExcludedHolidays.Count == 1,
    "Public holiday falling on Sunday is still excluded from working_days leave");

// PayrollPeriodRules treats Sunday leave & Sunday public holiday as normal clinic days, and skips auto-holiday for part-time
var sundayPaidLeave = LeaveRange("annual", 4, 4, 1m);
sundayPaidLeave.PayerTypeSnapshot = "employer";
var sundayMetrics = PayrollPeriodRules.ComputeStaffAttendanceMetrics(octStart, octEnd,
    [Worked(new(2026, 10, 5))], [], [sundayPaidLeave], new Dictionary<string, bool>(),
    holidayDates: new HashSet<DateOnly> { new(2026, 10, 11) }, // Sunday holiday
    includeAutoPaidHolidays: true);
Check(sundayMetrics.PaidLeaveDays == 2m && sundayMetrics.TotalWorkDays == 3m
    && sundayMetrics.LeaveDaysByType!["annual"] == 1m && sundayMetrics.LeaveDaysByType["holiday"] == 1m,
    "Official staff gets 1 paid leave on Sunday + 1 auto-credited holiday falling on Sunday");
var partTimeHolidayMetrics = PayrollPeriodRules.ComputeStaffAttendanceMetrics(octStart, octEnd,
    [Worked(new(2026, 10, 5))], [], [], new Dictionary<string, bool>(),
    holidayDates: new HashSet<DateOnly> { new(2026, 10, 11) },
    includeAutoPaidHolidays: false);
Check(partTimeHolidayMetrics.PaidLeaveDays == 0m && partTimeHolidayMetrics.TotalWorkDays == 1m,
    "Part-time staff does NOT receive auto-credited paid holiday when not working on holiday");

// Child age validation for sick child leave
Check(LaborPolicyService.ValidateChildAgeForSickLeave("sick_child_under3", new(2026, 10, 1), null) is not null,
    "Missing child DOB fails sick_child_under3");
Check(LaborPolicyService.ValidateChildAgeForSickLeave("sick_child_3to7", new(2026, 10, 1), null) is not null,
    "Missing child DOB fails sick_child_3to7");
Check(LaborPolicyService.ValidateChildAgeForSickLeave("sick_child_under3", new(2026, 10, 1), new(2024, 5, 1)) is null,
    "Child under 3 passes sick_child_under3");
Check(LaborPolicyService.ValidateChildAgeForSickLeave("sick_child_under3", new(2026, 10, 1), new(2023, 10, 1)) is not null,
    "Child aged exactly 3 fails sick_child_under3");
Check(LaborPolicyService.ValidateChildAgeForSickLeave("sick_child_3to7", new(2026, 10, 1), new(2023, 10, 1)) is null,
    "Child aged 3 passes sick_child_3to7");
Check(LaborPolicyService.ValidateChildAgeForSickLeave("sick_child_3to7", new(2026, 10, 1), new(2019, 10, 1)) is not null,
    "Child aged 7 fails sick_child_3to7");

// PayslipLeaves filtering by contract scope (hide irrelevant 0-day leave rows, always show days > 0)
var sampleLeaveCatalog = new[]
{
    new Vnc.HRMS.Models.LeaveType { Code = "annual", Name = "Nghỉ phép năm", IsPaid = true, Status = "active" },
    new Vnc.HRMS.Models.LeaveType { Code = "personal_paid", Name = "Nghỉ việc riêng hưởng lương", IsPaid = true, Status = "active" },
    new Vnc.HRMS.Models.LeaveType { Code = "sick", Name = "Nghỉ ốm đau (BHXH)", IsPaid = false, Status = "active" },
    new Vnc.HRMS.Models.LeaveType { Code = "maternity", Name = "Nghỉ thai sản", IsPaid = false, Status = "active" },
    new Vnc.HRMS.Models.LeaveType { Code = "unpaid", Name = "Nghỉ không lương", IsPaid = false, Status = "active" },
    new Vnc.HRMS.Models.LeaveType { Code = "other", Name = "Nghỉ khác", IsPaid = false, Status = "active" },
};
var emptyMetrics = PayrollPeriodRules.ComputeStaffAttendanceMetrics(octStart, octEnd, [], [], [], new Dictionary<string, bool>());
var ptLeaves = PayrollPeriodRules.PayslipLeaves(emptyMetrics, sampleLeaveCatalog, ContractRules.ScopePartTime);
Check(ptLeaves.Count == 1 && ptLeaves[0].Code == "unpaid",
    $"Part-time zero-day payslip only shows 'unpaid' leave row (got {string.Join(",", ptLeaves.Select(x => x.Code))})");
var ptInsuredLeaves = PayrollPeriodRules.PayslipLeaves(emptyMetrics, sampleLeaveCatalog, ContractRules.ScopePartTime, isInsuranceEligible: true);
Check(ptInsuredLeaves.Any(x => x.Code == "sick") && ptInsuredLeaves.Any(x => x.Code == "maternity") && !ptInsuredLeaves.Any(x => x.Code == "annual"),
    $"Insured part-time payslip shows sick/maternity/unpaid and hides annual (got {string.Join(",", ptInsuredLeaves.Select(x => x.Code))})");
var probLeaves = PayrollPeriodRules.PayslipLeaves(emptyMetrics, sampleLeaveCatalog, ContractRules.ScopeProbation);
Check(probLeaves.Any(x => x.Code == "personal_paid") && probLeaves.Any(x => x.Code == "unpaid")
    && !probLeaves.Any(x => x.Code == "annual" || x.Code == "sick" || x.Code == "maternity"),
    $"Probation zero-day payslip hides unused annual/sick/maternity (got {string.Join(",", probLeaves.Select(x => x.Code))})");
var offLeaves = PayrollPeriodRules.PayslipLeaves(emptyMetrics, sampleLeaveCatalog, ContractRules.ScopeOfficialLongTerm);
Check(offLeaves.Any(x => x.Code == "annual") && offLeaves.Any(x => x.Code == "maternity") && !offLeaves.Any(x => x.Code == "other"),
    "Official long-term shows core leave rows and hides 0-day 'other'");

// Mid-month transition holiday eligibility: part_time (Oct 1-15) -> official (Oct 16-31)
var ptSegContract = new Vnc.HRMS.Models.Employees.Contract
{
    EmploymentGroup = ContractRules.PartTime, ContractType = "Hợp đồng bán thời gian / CTV",
    EffectiveFrom = new(2026, 10, 1), EffectiveTo = new(2026, 10, 15), Status = "active"
};
var offSegContract = new Vnc.HRMS.Models.Employees.Contract
{
    EmploymentGroup = ContractRules.Official, ContractType = ContractRules.FixedTerm,
    EffectiveFrom = new(2026, 10, 16), EffectiveTo = new(2027, 10, 15), Status = "active"
};
var transitionHolidays = new HashSet<DateOnly> { new(2026, 10, 10), new(2026, 10, 20) };
var eligibleTransitionHolidays = PayrollPeriodRules.EligibleAutoHolidayDates(transitionHolidays, [ptSegContract, offSegContract]);
Check(!eligibleTransitionHolidays.Contains(new(2026, 10, 10)) && eligibleTransitionHolidays.Contains(new(2026, 10, 20)),
    "Mid-month part_time -> official transition only auto-credits holidays falling in the official segment");

// Final NetPay rounding with taxExemptOtPremium
var otRoundRes = PayrollFormula.Calculate(new PayrollFormulaInput(
    TotalIncome: 10_000_000m, InsuranceSalary: 0m, IsUnionMember: false, DependentCount: 0,
    TaxMethod: "progressive", RoundingUnit: 1_000m));
var roundedWithExemptOt = PayrollFormula.RoundTakeHome(otRoundRes.Step6_TakeHomeRaw + 345_678m, 1_000m);
Check(roundedWithExemptOt == 10_346_000m,
    $"TakeHomeRaw + taxExemptOtPremium rounds cleanly to roundingUnit=1000 (got {roundedWithExemptOt})");

// AT-01: Winter morning shift 07:10-11:45 (4.58h <= 4.75h) counts as 0.5 workday, NOT 1.0
var winterMorningRec = new AttendanceRecord
{
    WorkDate = new(2026, 11, 5), ShiftType = "main", ValidationStatus = "confirmed", ActualHours = 4.58m
};
var winterMetrics = PayrollPeriodRules.ComputeStaffAttendanceMetrics(
    new(2026, 11, 1), new(2026, 11, 30), [winterMorningRec], [], [], new Dictionary<string, bool>());
Check(winterMetrics.MainWorkDays == 0.5m,
    $"Winter morning 4.58h counts as 0.5 workday (got {winterMetrics.MainWorkDays})");

// AT-01: Article 137 60-minute daily reduction eliminates up to 60m of early-leave/late-arrival before penalty
var (artLate0, artEarly0) = AttendancePenaltyRules.ApplyArticle137Allowance(0, 60, true);
Check(artLate0 == 0 && artEarly0 == 0, "Article 137 wipes 60m early leave to zero");
var (artLate1, artEarly1) = AttendancePenaltyRules.ApplyArticle137Allowance(15, 55, true);
Check(artEarly1 == 0 && artLate1 == 10, $"Article 137 deducts 55m early + 5m late -> (10, 0) (got ({artLate1},{artEarly1}))");

// AT-05: Configurable PenaltyPolicy tiers
var customPenaltyPolicy = new AttendancePenaltyRules.PenaltyPolicy(
    GraceMinutes: 5, DoctorTier1Vnd: 100_000m, StaffTier1Vnd: 30_000m,
    DoctorTier2DayRatio: 0.5m, StaffTier2Vnd: 75_000m, Tier3DayRatio: 1.0m,
    Tier1MaxMinutes: 15, Tier2MaxMinutes: 30, MonthlyCapDays: 2m);
var tier1Eval = AttendancePenaltyRules.EvaluateDailyPenalty(14, 0, false, false, false, 500_000m, customPenaltyPolicy);
var tier2Eval = AttendancePenaltyRules.EvaluateDailyPenalty(25, 0, false, false, false, 500_000m, customPenaltyPolicy);
Check(tier1Eval.Amount == 30_000m && tier2Eval.Amount == 75_000m,
    $"Custom PenaltyPolicy Tier1Max=15 / Tier2Max=30 applied cleanly (got {tier1Eval.Amount}, {tier2Eval.Amount})");

// LV-03: HR Manager substitute approval permitted only when allowHrSubstitute=true
var testDept = Guid.NewGuid();
Reject(() => LeaveApprovalRules.EnsureApprovalAuthority("hr_manager", null, testDept, allowHrSubstitute: false),
    403, "HR Manager blocked from direct leave approval when allowHrSubstitute=false");
LeaveApprovalRules.EnsureApprovalAuthority("hr_manager", null, testDept, allowHrSubstitute: true);
Check(true, "HR Manager permitted substitute approval when allowHrSubstitute=true");

// PR-02: MISA Export accepts attendance_penalty + BHTNLD while still rejecting unmapped OtherDeduction
var misaSlip = new Payslip
{
    BasePay = 15_000_000m, GrossPay = 16_000_000m, NetPay = 14_750_000m,
    InsuranceSalaryBase = 10_000_000m, InsuranceDeduction = 1_050_000m,
    TaxDeduction = 0m, OtherDeduction = 200_000m,
    PersonalDeduction = 15_500_000m, DependentDeduction = 0m, TaxableIncome = 0m
};
var misaDeds = new[]
{
    new PayslipDeduction { Payer = "employee", DeductionType = "insurance", DeductionName = "BHXH (NLĐ)", Amount = 750_000m },
    new PayslipDeduction { Payer = "employee", DeductionType = "insurance", DeductionName = "BHTNLĐ (NLĐ)", Amount = 50_000m },
    new PayslipDeduction { Payer = "employee", DeductionType = "insurance", DeductionName = "BHYT (NLĐ)", Amount = 150_000m },
    new PayslipDeduction { Payer = "employee", DeductionType = "insurance", DeductionName = "BHTN (NLĐ)", Amount = 100_000m },
    new PayslipDeduction { Payer = "employee", DeductionType = "union_fee", DeductionName = "KPCĐ", Amount = 100_000m },
    new PayslipDeduction { Payer = "employee", DeductionType = "attendance_penalty", DeductionName = "Khấu trừ đi muộn (2 ngày)", Amount = 100_000m }
};
var misaRow = PayrollMisaExport.Map(misaSlip, "BS01", "Bác sĩ", misaDeds);
Check((decimal)misaRow[9]! == 800_000m && (decimal)misaRow[14]! == 1_250_000m && (decimal)misaRow[18]! == 14_750_000m,
    "MISA Export maps BHTNLĐ + attendance_penalty cleanly and reconciles Gross - TotalDeductions == NetPay");
misaSlip.OtherDeduction = 250_000m;
Reject(() => PayrollMisaExport.Map(misaSlip, "BS01", "Bác sĩ", misaDeds),
    400, "MISA Export still rejects unmapped OtherDeduction remainder");

// PR-06: OvertimeRules configurable daily cap (default 2h preserved, up to 4h supported)
var otTestDate = new DateOnly(2026, 11, 10);
var latePair = new Vnc.HRMS.DTOs.Attendance.AttendanceTimePair(
    otTestDate.ToDateTime(new TimeOnly(13, 30)), otTestDate.ToDateTime(new TimeOnly(21, 0)));
Check(OvertimeRules.Hours(otTestDate, [latePair], false) == 2m
    && OvertimeRules.Hours(otTestDate, [latePair], false, maxDailyHours: 4m) == 4m,
    "OvertimeRules preserves default 2h cap and supports configurable 4h daily cap");

Console.WriteLine("All contract rule checks passed.");
