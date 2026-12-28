using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.DTOs.Employees;
using Vnc.HRMS.Models;
using Vnc.HRMS.Models.Employees;
using Vnc.HRMS.Models.Organization;
using Vnc.HRMS.Models.Users;
using Vnc.HRMS.Persistence;
using Vnc.HRMS.Repositories;
using Vnc.HRMS.Services;
using Vnc.HRMS.Services.Rules;

// This test owns a new, uniquely named database. It never uses the application database.
var databaseName = "VNC_Contract_Test_" + Guid.NewGuid().ToString("N");
var connection = new SqlConnectionStringBuilder { DataSource = "localhost", InitialCatalog = databaseName, IntegratedSecurity = true, TrustServerCertificate = true }.ConnectionString;
var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options;
var created = false;
var ct = CancellationToken.None;
var today = PayrollParameterRules.TodayVn();
var hrUser = Guid.NewGuid(); var user1 = Guid.NewGuid(); var user2 = Guid.NewGuid(); var user3 = Guid.NewGuid();
var staff1 = Guid.NewGuid(); var staff2 = Guid.NewGuid(); var leftStaff = Guid.NewGuid(); var department = Guid.NewGuid();

static void Check(bool ok, string name) { if (!ok) throw new Exception(name); Console.WriteLine("PASS " + name); }
async Task<T> Run<T>(Func<ContractService, Task<T>> action)
{
    await using var db = new AppDbContext(options);
    var service = new ContractService(new ContractRepository(db), new PayrollParameterRepository(db), new UnitOfWork(db),
        new AuditLogHelper(db, new HttpContextAccessor()));
    return await action(service);
}
async Task Reject<T>(Func<ContractService, Task<T>> action, int status, string name)
{
    try { await Run(action); } catch (AppException e) when (e.StatusCode == status) { Check(true, name); return; }
    throw new Exception("Expected rejection: " + name);
}
CreateContractRequest NewContract(Guid staff, string code, string type, DateOnly from, DateOnly? to, decimal salary = 4_718_700m, string salaryType = "monthly")
    => new(staff, code, type, salaryType, salary, 26m, from, to, null);

try
{
    await using (var seed = new AppDbContext(options))
    {
        created = await seed.Database.EnsureCreatedAsync();
        if (!created) throw new Exception("Refusing to use an existing database.");
        seed.Users.AddRange(
            new User { UserId = hrUser, Username = "hr.test", NormalizedUsername = "HR.TEST", Role = "hr_manager", Email = "hr@test.invalid" },
            new User { UserId = user1, Username = "s1.test", NormalizedUsername = "S1.TEST", Role = "employee", Email = "s1@test.invalid" },
            new User { UserId = user2, Username = "s2.test", NormalizedUsername = "S2.TEST", Role = "employee", Email = "s2@test.invalid" },
            new User { UserId = user3, Username = "s3.test", NormalizedUsername = "S3.TEST", Role = "employee", Email = "s3@test.invalid" });
        seed.Departments.Add(new Department { DepartmentId = department, DeptCode = "XN", Name = "Xét nghiệm" });
        seed.Staff.AddRange(
            new Staff { StaffId = staff1, UserId = user1, StaffCode = "T01", FullName = "Nhân viên Một", DepartmentId = department, DateJoined = new(2024, 1, 1) },
            new Staff { StaffId = staff2, UserId = user2, StaffCode = "T02", FullName = "Nhân viên Hai", DepartmentId = department, DateJoined = new(2024, 1, 1) },
            new Staff { StaffId = leftStaff, UserId = user3, StaffCode = "T03", FullName = "Nhân viên Đã nghỉ", DateJoined = new(2024, 1, 1), Status = "inactive" });
        seed.PayrollLocks.Add(new PayrollLock { LockId = Guid.NewGuid(), PayMonth = "2025-03", Status = "finalized", LockedBy = hrUser, LockedAt = DateTime.UtcNow });
        await seed.SaveChangesAsync();
    }

    // ---- Task 21: create ----
    var indefinite = await Run(s => s.CreateAsync(NewContract(staff1, "0925/hđlđ-vn", ContractRules.Indefinite, new(2025, 1, 1), null), ct));
    Check(indefinite.ContractCode == "0925/HĐLĐ-VN" && indefinite.EffectiveTo is null && indefinite.DisplayStatus == "active", "Indefinite monthly contract created with normalized code");
    Check(indefinite.MonthlySalary == 4_718_700m && indefinite.DailyRate == 181_488.46m && indefinite.InsuranceSalaryBasis == 4_718_700m, "Daily rate and insurance basis derived from base salary");
    await Reject(s => s.CreateAsync(NewContract(staff2, "0925/HĐLĐ-VN", ContractRules.Indefinite, new(2025, 1, 1), null), ct), 409, "Duplicate contract code rejected");
    await Reject(s => s.CreateAsync(NewContract(staff1, "HD-OVERLAP", ContractRules.FixedTerm, today, today.AddMonths(6)), ct), 409, "Overlapping active contract for same staff rejected");
    await Reject(s => s.CreateAsync(NewContract(leftStaff, "HD-LEFT", ContractRules.Indefinite, today, null), ct), 400, "Contract for inactive staff rejected");
    await Reject(s => s.CreateAsync(NewContract(Guid.NewGuid(), "HD-NONE", ContractRules.Indefinite, today, null), ct), 404, "Contract for unknown staff rejected");
    await Reject(s => s.CreateAsync(NewContract(staff2, "HD-NOEND", ContractRules.FixedTerm, today, null), ct), 400, "Fixed-term contract without end date rejected");
    await Reject(s => s.CreateAsync(NewContract(staff2, "HD-ZERO", ContractRules.Indefinite, today, null, 0m), ct), 400, "Zero salary rejected");

    var fixedTerm = await Run(s => s.CreateAsync(NewContract(staff2, "HD-2025/T02", ContractRules.FixedTerm, new(2025, 1, 1), new(2025, 6, 30), 1_000_000m, "daily"), ct));
    Check(fixedTerm.DisplayStatus == "expired" && fixedTerm.DailyRate == 1_000_000m && fixedTerm.MonthlySalary == 26_000_000m, "Past fixed-term daily contract shows expired");

    // ---- Task 20: list ----
    var list = await Run(s => s.ListAsync(ct));
    Check(list.Length == 2 && list.Any(x => x.ContractCode == "0925/HĐLĐ-VN" && x.DepartmentName == "Xét nghiệm" && x.DisplayStatus == "active"), "List returns contracts with department and derived status");
    var json = JsonSerializer.Serialize(list);
    Check(!json.Contains("4718700") && !json.Contains("DailyRate") && !json.Contains("MonthlySalary"), "List response contains no salary amounts");

    // ---- Task 22: detail ----
    var detail = await Run(s => s.GetAsync(indefinite.ContractId, ct));
    Check(detail.StaffCode == "T01" && detail.SalaryType == "monthly" && detail.MonthlySalary == 4_718_700m, "Detail returns staff and salary terms");
    await Reject(s => s.GetAsync(Guid.NewGuid(), ct), 404, "Unknown contract returns 404");

    // ---- Task 23: edit ----
    UpdateContractRequest Edit(ContractDetailDto c, DateOnly from, DateOnly? to, string status = "active", string? code = null, string? type = null)
        => new(code ?? c.ContractCode, type ?? c.ContractType, from, to, status, "https://files.test/hd.pdf");
    var edited = await Run(s => s.UpdateAsync(indefinite.ContractId, Edit(indefinite, indefinite.EffectiveFrom, null, code: "0925/HĐLĐ-VN-01"), ct));
    Check(edited.ContractCode == "0925/HĐLĐ-VN-01" && edited.FileUrl == "https://files.test/hd.pdf" && edited.MonthlySalary == 4_718_700m, "Edit updates code and file without touching salary");
    await Reject(s => s.UpdateAsync(indefinite.ContractId, Edit(edited, edited.EffectiveFrom, null, code: "HD-2025/T02"), ct), 409, "Edit rejects another contract's code");
    await Reject(s => s.UpdateAsync(indefinite.ContractId, Edit(edited, edited.EffectiveFrom, today, type: ContractRules.Indefinite), ct), 400, "Indefinite contract cannot get an end date");

    // Locked month 2025-03 is covered by the fixed-term contract.
    await Reject(s => s.UpdateAsync(fixedTerm.ContractId, Edit(fixedTerm, new(2025, 2, 1), fixedTerm.EffectiveTo), ct), 409, "Start date cannot move once a locked month is paid");
    await Reject(s => s.UpdateAsync(fixedTerm.ContractId, Edit(fixedTerm, fixedTerm.EffectiveFrom, new(2025, 2, 28)), ct), 409, "End date cannot cut into a locked month");

    await using (var db = new AppDbContext(options))
    {
        db.ContractSalaryHistories.Add(new ContractSalaryHistory { HistoryId = Guid.NewGuid(), ContractId = fixedTerm.ContractId, SalaryType = "daily", DailyRate = 1_100_000m,
            StandardWorkingDays = 26m, EffectiveFrom = new(2025, 5, 1), EffectiveTo = new(2025, 6, 30), Note = "test" });
        await db.SaveChangesAsync();
    }
    var extended = await Run(s => s.UpdateAsync(fixedTerm.ContractId, Edit(fixedTerm, fixedTerm.EffectiveFrom, new(2025, 12, 31)), ct));
    await using (var db = new AppDbContext(options))
    {
        var history = await db.ContractSalaryHistories.SingleAsync(h => h.ContractId == fixedTerm.ContractId);
        Check(extended.EffectiveTo == new DateOnly(2025, 12, 31) && history.EffectiveTo == new DateOnly(2025, 12, 31), "Extending the contract extends its open salary history");
    }
    await Reject(s => s.UpdateAsync(fixedTerm.ContractId, Edit(extended, extended.EffectiveFrom, new(2025, 4, 30)), ct), 409, "Shortening before a recorded salary change rejected");

    var deactivated = await Run(s => s.UpdateAsync(indefinite.ContractId, Edit(edited, edited.EffectiveFrom, null, status: "inactive"), ct));
    Check(deactivated.DisplayStatus == "inactive", "Contract can be deactivated");
    var replacement = await Run(s => s.CreateAsync(NewContract(staff1, "HD-NEW/T01", ContractRules.Indefinite, today, null, 1_000_000m, "daily")
        with { EmploymentGroup = ContractRules.PartTime }, ct));
    Check(replacement.DisplayStatus == "active", "New contract allowed once the previous one is inactive");
    await Reject(s => s.UpdateAsync(indefinite.ContractId, Edit(deactivated, deactivated.EffectiveFrom, null), ct), 409, "Reactivating would overlap the new contract and is rejected");

    await Reject(s => s.UpdateAsync(fixedTerm.ContractId, Edit(extended, extended.EffectiveFrom, extended.EffectiveTo)
        with { EmploymentGroup = ContractRules.PartTime }, ct), 409, "Cannot change deductions in a locked period");
    var partTime = await Run(s => s.CreateAsync(NewContract(staff2, "HD-PT", ContractRules.FixedTerm, today, today.AddYears(1))
        with { EmploymentGroup = ContractRules.PartTime }, ct));
    Check(!partTime.IsInsuranceEligible && partTime.InsuranceSalaryBasis is null, "Part-time contract has no insurance basis");
    await using (var db = new AppDbContext(options))
    {
        var service = new CompensationService(new CompensationRepository(db), new PayrollParameterRepository(db),
            new UnitOfWork(db), new AuditLogHelper(db, new HttpContextAccessor()));
        var result = await service.UpdateContractCompensationAsync(partTime.ContractId,
            new("monthly", 0m, 6_000_000m, 26m, true, 6_000_000m, "progressive", null, true), ct);
        Check(!result.IsInsuranceEligible && !result.IsUnionMember && result.InsuranceSalaryBasis is null,
            "Compensation request cannot enable deductions for part-time staff");
    }
    var nextMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(1);
    var sunday = nextMonth.AddDays((7 - (int)nextMonth.DayOfWeek) % 7);
    var payMonth = nextMonth.ToString("yyyy-MM");
    await using (var db = new AppDbContext(options))
    {
        db.PayrollLocks.Add(new PayrollLock { LockId = Guid.NewGuid(), PayMonth = payMonth, Status = "draft", LockedBy = hrUser });
        db.AttendanceRecords.Add(new AttendanceRecord
        {
            AttendanceId = Guid.NewGuid(), StaffId = staff2, StaffCode = "T02", WorkDate = sunday,
            CheckIn = sunday.ToDateTime(new TimeOnly(8, 0)), CheckOut = sunday.ToDateTime(new TimeOnly(18, 0)),
            ActualHours = 8m, ShiftType = "main", ValidationStatus = "confirmed"
        });
        db.AttendanceRecords.AddRange(
            new AttendanceRecord { StaffId = staff2, StaffCode = "T02", WorkDate = sunday, ShiftType = "noon", ValidationStatus = "confirmed" },
            new AttendanceRecord { StaffId = staff2, StaffCode = "T02", WorkDate = sunday.AddDays(1), ShiftType = "evening", ValidationStatus = "confirmed" });
        var allowance = Guid.NewGuid();
        db.AllowanceTypes.Add(new AllowanceType { AllowanceId = allowance, Code = "PCTEST", Name = "Phụ cấp", ValueType = "fixed", Status = "active" });
        db.StaffAllowances.Add(new StaffAllowance
        {
            StaffAllowanceId = Guid.NewGuid(), StaffId = staff2, AllowanceId = allowance, EffectiveFrom = nextMonth,
            ValueType = "fixed", AmountValue = 200_000m, Status = "active"
        });
        var serviceId = Guid.NewGuid();
        db.ProcedureServices.Add(new Vnc.HRMS.Models.ProcedureService { ServiceId = serviceId, ServiceCode = "TT01", ServiceName = "Thủ thuật" });
        foreach (var status in new[] { "completed", "rejected" })
        {
            var slipId = Guid.NewGuid();
            db.ProcedureSlips.Add(new ProcedureSlip
            {
                SlipId = slipId, ServiceId = serviceId, ProcedureDate = sunday, SlipNumber = "TT-" + status, Status = status
            });
            db.ProcedureAssignments.Add(new ProcedureAssignment
            {
                AssignmentId = Guid.NewGuid(), StaffId = staff2, SlipId = slipId, Role = "doctor", CommissionAmount = 1_570_000m
            });
        }
        await db.SaveChangesAsync();
    }

    async Task VerifyPayroll(string group, bool contributes, bool daily = false)
    {
        await using var db = new AppDbContext(options);
        var payroll = new PayrollPeriodService(new PayrollPeriodRepository(db), new UnitOfWork(db),
            new AuditLogHelper(db, new HttpContextAccessor()));
        var period = await payroll.CalculatePeriodAsync(hrUser, payMonth, ct);
        var slip = period.Payslips.Single(p => p.StaffId == staff2);
        var expectedBase = daily ? 900_000m : 230_769.23m;
        var expectedOt = daily ? 168_750m : 43_269.23m;
        Check(slip.BasePay == expectedBase && slip.OvertimePay == expectedOt, $"{group} Sunday pays 1 day and 1 hour at 150%");
        var expectedGross = expectedBase + expectedOt + 150_000m + 1_570_000m + 200_000m;
        Check(slip.OnCallPay == 150_000m && slip.CommissionTotal == 1_570_000m && slip.AllowanceTotal == 200_000m
            && slip.GrossPay == expectedGross, $"{group} gross includes duties, completed procedures and assigned allowance exactly once");
        Check(slip.NetPay == PayrollFormula.RoundTakeHome(expectedGross - (contributes ? 730_000m : 0m), 1_000m),
            $"{group} net reflects group deductions");
        Check(slip.InsuranceDeduction == (contributes ? 630_000m : 0m) && slip.OtherDeduction == (contributes ? 100_000m : 0m),
            $"{group} calculated deductions");
        db.ChangeTracker.Clear();
        await payroll.UpdatePayslipInlineAsync(hrUser, payMonth, slip.PayslipId, new(1m, 2m, slip.BasePay, slip.OvertimePay + 350_000m, 1_600_000m, NoonDutyCount: 1, EveningDutyCount: 1), ct);
        var detail = await payroll.GetPayslipDetailAsync(payMonth, slip.PayslipId, ct);
        Check(detail.GrossPay == expectedGross + 30_000m, $"{group} inline edit keeps other earnings unchanged");
        Check(detail.InsuranceDeduction == slip.InsuranceDeduction && detail.UnionFeeDeduction == slip.OtherDeduction
            && detail.IsInsuranceEligible == contributes && detail.IsUnionMember == contributes, $"{group} inline edit and payslip detail agree");
    }

    await VerifyPayroll(ContractRules.PartTime, false);
    var intern = await Run(s => s.UpdateAsync(partTime.ContractId, Edit(partTime, today, partTime.EffectiveTo)
        with { EmploymentGroup = ContractRules.Intern }, ct));
    Check(intern.EmploymentGroup == ContractRules.Intern && !intern.IsInsuranceEligible, "Intern group persists");
    await using (var db = new AppDbContext(options))
    {
        var payroll = new PayrollPeriodService(new PayrollPeriodRepository(db), new UnitOfWork(db),
            new AuditLogHelper(db, new HttpContextAccessor()));
        var recalculated = await payroll.CalculatePeriodAsync(hrUser, payMonth, ct);
        Check(!recalculated.Payslips.Any(x => x.StaffId == staff2) && await db.AttendanceRecords.AnyAsync(x => x.StaffId == staff2, ct),
            "Unpaid internship removes the old draft even with allowances, duties and commissions, retaining attendance");
    }
    var official = await Run(s => s.UpdateAsync(intern.ContractId, Edit(intern, today, intern.EffectiveTo)
        with { EmploymentGroup = ContractRules.Official }, ct));
    await using (var db = new AppDbContext(options))
    {
        var comp = await new CompensationRepository(db).GetContractCompensationAsync(official.ContractId, ct);
        Check(comp is { IsInsuranceEligible: true, IsUnionMember: true, InsuranceSalaryBasis: 6_000_000m },
            "Official group overrides previous insurance exemption in salary history");
    }

    await VerifyPayroll(ContractRules.Official, true);

    await Run(s => s.UpdateAsync(official.ContractId, Edit(official, today, official.EffectiveTo)
        with { EmploymentGroup = ContractRules.PartTime }, ct));
    await using (var db = new AppDbContext(options))
    {
        var service = new CompensationService(new CompensationRepository(db), new PayrollParameterRepository(db),
            new UnitOfWork(db), new AuditLogHelper(db, new HttpContextAccessor()));
        var daily = await service.UpdateContractCompensationAsync(partTime.ContractId,
            new("daily", 900_000m, 6_000_000m, 26m, false, null, "progressive", null, false), ct);
        Check(daily.DailyRate == 900_000m && daily.MonthlySalary == 23_400_000m,
            "Agreed daily rate takes precedence over a stale monthly estimate");
    }
    await VerifyPayroll(ContractRules.PartTime, false, daily: true);
    var trial = await Run(s => s.UpdateAsync(partTime.ContractId, Edit(partTime, today, partTime.EffectiveTo, type: ContractRules.Probation)
        with { EmploymentGroup = ContractRules.Official }, ct));
    Check(trial.ProbationPercent == 85m, "Trial rate persisted");
    await using (var db = new AppDbContext(options))
    {
        var payroll = new PayrollPeriodService(new PayrollPeriodRepository(db), new UnitOfWork(db),
            new AuditLogHelper(db, new HttpContextAccessor()));
        var recalculated = await payroll.CalculatePeriodAsync(hrUser, payMonth, ct);
        var p = recalculated.Payslips.Single(x => x.StaffId == staff2);
        Check(p.BasePay == 765_000m && p.OnCallPay == 127_500m && p.AllowanceTotal == 170_000m
            && p.CommissionTotal == 1_334_500m && p.OvertimePay == 143_437.50m
            && p.GrossPay == (900_000m + 150_000m + 200_000m + 1_570_000m + 168_750m) * 0.85m,
            "85% of all trial earnings including duties, commissions, allowances and OT");
        Check(p.NoonDutyCount == 1m && p.EveningDutyCount == 1m && p.NoonDutyRate == 42_500m && p.EveningDutyRate == 85_000m,
            "Actual duty counts and effective trial rates");
        db.ChangeTracker.Clear();
        await payroll.UpdatePayslipInlineAsync(hrUser, payMonth, p.PayslipId, new(1m, 2m, p.BasePay,
            p.AllowanceTotal + p.OnCallPay + p.OvertimePay, p.CommissionTotal, NoonDutyCount: 1, EveningDutyCount: 1), ct);
        var trialDetail = await payroll.GetPayslipDetailAsync(payMonth, p.PayslipId, ct);
        Check(trialDetail.ProbationPercent == 85m && trialDetail.BasePay == p.BasePay && trialDetail.GrossPay == p.GrossPay
            && trialDetail.OnCallPay == p.OnCallPay && trialDetail.AllowanceTotal == p.AllowanceTotal,
            "Inline save preserves trial earnings without a second reduction");
    }
    var training = await Run(s => s.CreateAsync(NewContract(staff2, "INTERN-T02", ContractRules.FixedTerm, today.AddYears(1).AddDays(1), today.AddYears(2), 0m)
        with { EmploymentGroup = ContractRules.Intern }, ct));
    Check(training.DailyRate == 0m && training.MonthlySalary == 0m, "Create an unpaid internship without a salary");
    // Reproduce the CS1 visiting doctor example using fictional staff and completed assignments.
    await using (var db = new AppDbContext(options))
    {
        var doctor = new Position { PositionId = Guid.NewGuid(), Name = "Bác sĩ", ScopeTag = "doctor" };
        db.Positions.Add(doctor);
        (await db.Staff.SingleAsync(s => s.StaffId == staff1, ct)).PositionId = doctor.PositionId;
        var scanId = Guid.NewGuid();
        db.ProcedureServices.Add(new Vnc.HRMS.Models.ProcedureService { ServiceId = scanId, ServiceCode = "CLVT-01", ServiceName = "CLVT" });
        var procedureId = await db.ProcedureServices.Where(x => x.ServiceCode == "TT01").Select(x => x.ServiceId).SingleAsync(ct);
        for (int day = 0; day < 3; day++)
        {
            var date = sunday.AddDays(day);
            foreach (var shift in new[] { "main", "evening" })
                db.AttendanceRecords.Add(new AttendanceRecord
                {
                    StaffId = staff1, StaffCode = "T01", WorkDate = date, ShiftType = shift,
                    ActualHours = shift == "main" ? 8m : 3m, ValidationStatus = "confirmed"
                });
        }
        // Payroll consumes the amounts already calculated by the procedure module.
        for (int i = 0; i < 7; i++)
        {
            bool scan = i < 6;
            var slipId = Guid.NewGuid();
            db.ProcedureSlips.Add(new ProcedureSlip
            {
                SlipId = slipId, ServiceId = scan ? scanId : procedureId,
                ProcedureDate = sunday.AddDays(i % 3), SlipNumber = $"CS1-{i}", Status = "completed"
            });
            db.ProcedureAssignments.Add(new ProcedureAssignment
            {
                AssignmentId = Guid.NewGuid(), StaffId = staff1, SlipId = slipId,
                Role = scan ? "indicating" : "performing", CommissionAmount = scan ? 45_000m : 3_330_000m
            });
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var payroll = new PayrollPeriodService(new PayrollPeriodRepository(db), new UnitOfWork(db),
            new AuditLogHelper(db, new HttpContextAccessor()));
        var period = await payroll.CalculatePeriodAsync(hrUser, payMonth, ct);
        var id = period.Payslips.Single(p => p.StaffId == staff1).PayslipId;
        var result = await payroll.GetPayslipDetailAsync(payMonth, id, ct);
        var vi = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");
        Console.WriteLine(string.Format(vi, "CS1 | Công: {0:N0} | Trực: {1:N0} | Thủ thuật + CLVT: {2:N0} | Gross: {3:N0} | Net: {4:N0}",
            result.BasePay, result.EveningDutyPay, result.CommissionTotal, result.GrossPay, result.NetPay));
        Check(result.WorkDays == 3m && result.BasePay == 3_000_000m && result.EveningDutyCount == 3m
            && result.EveningDutyPay == 600_000m && result.CommissionTotal == 3_600_000m, "CS1: 3 workdays, 3 evening duties, procedures and 6 CT referrals");
        Check(result.InsuranceDeduction == 0m && result.UnionFeeDeduction == 0m && result.TaxDeduction == 0m
            && result.GrossPay == 7_200_000m && result.NetPay == 7_200_000m, "CS1: Gross = Net = 7.200.000 VND");

        db.LeaveTypes.Add(new LeaveType { LeaveTypeId = Guid.NewGuid(), Code = "annual", Name = "Nghỉ phép năm", IsPaid = true });
        foreach (var (offset, status) in new[] { (4, "approved"), (5, "pending"), (6, "rejected") })
        {
            var date = sunday.AddDays(offset);
            db.LeaveRequests.Add(new LeaveRequest
            {
                RequestId = Guid.NewGuid(), StaffId = staff1, DepartmentId = department,
                LeaveType = "annual", StartDate = date, EndDate = date, TotalDays = 1m, Status = status,
                Reason = "Kiểm tra các loại nghỉ trên phiếu lương"
            });
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var revised = await payroll.CalculatePeriodAsync(hrUser, payMonth, ct);
        var revisedId = revised.Payslips.Single(p => p.StaffId == staff1).PayslipId;
        var withLeave = await payroll.GetPayslipDetailAsync(payMonth, revisedId, ct);
        Check(withLeave.MainWorkDays == 3m && withLeave.WorkDays == 4m && withLeave.PaidLeaveDays == 1m
            && withLeave.LeaveBreakdown.Single(l => l.Code == "annual").Days == 1m,
            "Payslip detail includes approved leave only and separates worked days from paid leave");

        var policy = new LaborPolicyService(db, new UnitOfWork(db), new AuditLogHelper(db, new HttpContextAccessor()));
        var internship = await policy.PreviewLeaveImpactAsync(staff2, "unpaid", null,
            training.EffectiveFrom, training.EffectiveFrom.AddDays(1), "full", null, null, ct);
        var probation = await policy.PreviewLeaveImpactAsync(staff2, "unpaid", null,
            trial.EffectiveFrom, trial.EffectiveFrom.AddDays(1), "full", null, null, ct);
        Check(internship.IncludesUnpaidInternship && !probation.IncludesUnpaidInternship,
            "Policy preview distinguishes unpaid internship from probation for the requested dates");
    }
    await using (var db = new AppDbContext(options))
    {
        var trialRow = await db.Contracts.SingleAsync(c => c.ContractId == trial.ContractId, ct);
        trialRow.EffectiveTo = sunday;
        var firstOfficial = sunday.AddDays(1);
        db.Contracts.Add(new Contract { ContractId = Guid.NewGuid(), StaffId = staff2, ContractCode = "POST-TRIAL",
            ContractType = ContractRules.FixedTerm, EmploymentGroup = ContractRules.Official, SalaryType = "daily",
            DailyRate = 1_000_000m, StandardWorkingDays = 26m, EffectiveFrom = firstOfficial, EffectiveTo = nextMonth.AddMonths(1) });
        db.AttendanceRecords.Add(new AttendanceRecord { StaffId = staff2, StaffCode = "T02", WorkDate = firstOfficial,
            ActualHours = 8m, ShiftType = "main", ValidationStatus = "confirmed" });
        var id = Guid.NewGuid();
        var serviceId = await db.ProcedureServices.Where(s => s.ServiceCode == "TT01").Select(s => s.ServiceId).SingleAsync(ct);
        db.ProcedureSlips.Add(new ProcedureSlip { SlipId = id, ServiceId = serviceId, ProcedureDate = firstOfficial,
            SlipNumber = "OFFICIAL", Status = "completed" });
        db.ProcedureAssignments.Add(new ProcedureAssignment { AssignmentId = Guid.NewGuid(), StaffId = staff2,
            SlipId = id, Role = "doctor", CommissionAmount = 200_000m });
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var payroll = new PayrollPeriodService(new PayrollPeriodRepository(db), new UnitOfWork(db),
            new AuditLogHelper(db, new HttpContextAccessor()));
        var mixed = (await payroll.CalculatePeriodAsync(hrUser, payMonth, ct)).Payslips.Single(p => p.StaffId == staff2);
        Check(mixed.BasePay == 1_765_000m && mixed.OnCallPay == 142_500m && mixed.CommissionTotal == 1_534_500m
            && mixed.AllowanceTotal == 185_000m && mixed.OvertimePay == 143_437.50m,
            "Mid-month transition applies trial rate by date and shares monthly allowance by paid days");
    }
    await using (var db = new AppDbContext(options))
        Check(await db.AuditLogs.CountAsync(a => a.EntityType == "Contract") >= 6, "Create and update are audited");
}
finally
{
    if (created && databaseName.StartsWith("VNC_Contract_Test_") && databaseName.Length == 50)
    {
        await using var cleanup = new AppDbContext(options);
        await cleanup.Database.EnsureDeletedAsync();
        Console.WriteLine("Removed owned test database.");
    }
}
