using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.DTOs.Employees;
using Vnc.HRMS.DTOs.Files;
using Vnc.HRMS.DTOs.SelfService;
using Vnc.HRMS.Models;
using Vnc.HRMS.Models.Employees;
using Vnc.HRMS.Models.Organization;
using Vnc.HRMS.Models.Users;
using Vnc.HRMS.Persistence;
using Vnc.HRMS.Repositories;
using Vnc.HRMS.Services;
using Vnc.HRMS.Services.Interfaces;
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

    if (!args.Contains("--leave-policy-only"))
    {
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
    Check(replacement.DisplayStatus == "active" && replacement.TaxMethod == "flat_10", "New part-time contract allowed once previous is inactive and defaults to flat_10 tax");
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
    await Reject(s => s.UpdateAsync(partTime.ContractId, Edit(partTime, today, today.AddDays(59), type: ContractRules.Probation)
        with { EmploymentGroup = ContractRules.PartTime }, ct), 400, "Part-time contract cannot use probation type");
    await Reject(s => s.UpdateAsync(partTime.ContractId, Edit(partTime, today, partTime.EffectiveTo, type: ContractRules.Probation)
        with { EmploymentGroup = ContractRules.Official }, ct), 400, "Probation contract exceeding 180 days rejected");
    var trial = await Run(s => s.UpdateAsync(partTime.ContractId, Edit(partTime, today, today.AddDays(59), type: ContractRules.Probation)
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
    await Reject(s => s.CreateAsync(NewContract(staff2, "INTERN-INDEF", ContractRules.Indefinite, today.AddYears(1).AddDays(1), null, 0m)
        with { EmploymentGroup = ContractRules.Intern }, ct), 400, "Intern cannot have indefinite contract");
    var training = await Run(s => s.CreateAsync(NewContract(staff2, "INTERN-T02", ContractRules.FixedTerm, today.AddYears(1).AddDays(1), today.AddYears(2), 0m)
        with { EmploymentGroup = ContractRules.Intern }, ct));
    Check(training.DailyRate == 0m && training.MonthlySalary == 0m, "Create an unpaid internship without a salary");
    // Reproduce the CS1 visiting doctor example using fictional staff and completed assignments.
    await using (var db = new AppDbContext(options))
    {
        // CS1 doctor example uses progressive tax (e.g. Form 08/CK-TNCN) so Net == Gross at 7.2M.
        (await db.Contracts.SingleAsync(c => c.ContractId == replacement.ContractId, ct)).TaxMethod = "progressive";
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

    // ---- End-to-end Leave Policy Classification across all 4 contract branches, Gender & Sunday ----
    await using (var db = new AppDbContext(options))
    {
        var policy = new LaborPolicyService(db, new UnitOfWork(db), new AuditLogHelper(db, new HttpContextAccessor()));
        await policy.EnsureSeededAsync(ct);

        Check(await db.LeaveTypes.AnyAsync(t => t.Code == "other" && t.Status == "active", ct),
            "Seeded leave_types includes active 'other' category");
        var rulesBySub = await db.LeavePolicyRules.AsNoTracking()
            .Where(r => r.IsActive && r.EffectiveTo == null)
            .ToDictionaryAsync(r => r.SubCode, ct);
        Check(rulesBySub.ContainsKey("sick_unpaid") && rulesBySub["sick_unpaid"].ApplicableContractScopes == ContractRules.ScopeAll,
            "Seeded rules include sick_unpaid applicable to all contract branches");
        Check(rulesBySub["annual_standard"].ApplicableContractScopes == ContractRules.ScopeOfficialLongTerm
            && rulesBySub["bereavement_immediate"].ApplicableContractScopes == $"{ContractRules.ScopeOfficialLongTerm},{ContractRules.ScopeProbation}"
            && rulesBySub["sick_self"].ApplicableContractScopes == ContractRules.ScopeOfficialLongTerm
            && rulesBySub["maternity_birth_standard"].ApplicableContractScopes == ContractRules.ScopeOfficialLongTerm,
            "Seeded rules enforce expected default contract scopes");

        // Create 4 isolated staff for the 4 contract branches + 1 male official + 1 unspecified-gender official
        var leaveStart = today.AddDays(10);
        // Ensure leaveSunday is a future Sunday
        var leaveSunday = leaveStart.AddDays((7 - (int)leaveStart.DayOfWeek) % 7);
        if (leaveSunday < today) leaveSunday = leaveSunday.AddDays(7);
        var leaveEndPeriod = leaveSunday.AddDays(40);

        async Task<(Guid UserId, Guid StaffId)> AddTestStaff(string code, string? gender, string group, string contractType, DateOnly? cTo)
        {
            var uid = Guid.NewGuid();
            var sid = Guid.NewGuid();
            db.Users.Add(new User { UserId = uid, Username = $"{code}@test.invalid", NormalizedUsername = $"{code}@TEST.INVALID", Role = "employee", Email = $"{code}@test.invalid" });
            db.Staff.Add(new Staff { StaffId = sid, UserId = uid, StaffCode = code, FullName = $"Test {code}", Gender = gender, DepartmentId = department, DateJoined = today.AddYears(-2), Status = "active" });
            db.Contracts.Add(new Contract
            {
                ContractId = Guid.NewGuid(), StaffId = sid, ContractCode = $"HD-{code}",
                ContractType = contractType, EmploymentGroup = group,
                ProbationPercent = ContractRules.IsProbation(contractType) ? 85m : null,
                SalaryType = group == ContractRules.PartTime ? "daily" : "monthly",
                DailyRate = group == ContractRules.Intern ? 0m : 500_000m,
                MonthlySalary = group == ContractRules.Intern ? 0m : 13_000_000m,
                StandardWorkingDays = 26m,
                IsInsuranceEligible = ContractRules.PaysContributions(group, contractType),
                InsuranceSalaryBasis = ContractRules.PaysContributions(group, contractType) ? 5_061_100m : null,
                EffectiveFrom = today.AddDays(-5), EffectiveTo = cTo, Status = "active"
            });
            await db.SaveChangesAsync(ct);
            return (uid, sid);
        }

        var (uOffF, sOffF) = await AddTestStaff("LV-OFF-F", "female", ContractRules.Official, ContractRules.Indefinite, null);
        var (uOffM, sOffM) = await AddTestStaff("LV-OFF-M", "male", ContractRules.Official, ContractRules.FixedTerm, leaveEndPeriod);
        var (uOffNoG, sOffNoG) = await AddTestStaff("LV-OFF-NOG", null, ContractRules.Official, ContractRules.Indefinite, null);
        var (uProb, sProb) = await AddTestStaff("LV-PROB", "female", ContractRules.Official, ContractRules.Probation, leaveEndPeriod);
        var (uPt, sPt) = await AddTestStaff("LV-PT", "male", ContractRules.PartTime, ContractRules.FixedTerm, leaveEndPeriod);
        var (uInt, sInt) = await AddTestStaff("LV-INT", "female", ContractRules.Intern, ContractRules.FixedTerm, leaveEndPeriod);

        // Quota eligibility per branch
        var qOff = await policy.GetStaffQuotaSummaryAsync(sOffF, leaveSunday.Year, ct);
        var qProb = await policy.GetStaffQuotaSummaryAsync(sProb, leaveSunday.Year, ct);
        var qPt = await policy.GetStaffQuotaSummaryAsync(sPt, leaveSunday.Year, ct);
        var qInt = await policy.GetStaffQuotaSummaryAsync(sInt, leaveSunday.Year, ct);
        Check(qOff.IsAnnualLeaveEligible && qOff.TotalEntitlementDays >= 12m, "Official long-term staff is eligible for annual leave quota");
        Check(!qProb.IsAnnualLeaveEligible && qProb.TotalEntitlementDays == 0m && qProb.ContractScope == ContractRules.ScopeProbation,
            "Probation staff is ineligible for annual leave quota");
        Check(!qPt.IsAnnualLeaveEligible && qPt.TotalEntitlementDays == 0m && qPt.ContractScope == ContractRules.ScopePartTime,
            "Part-time staff is ineligible for annual leave quota");
        Check(!qInt.IsAnnualLeaveEligible && qInt.TotalEntitlementDays == 0m && qInt.ContractScope == ContractRules.ScopeIntern,
            "Intern staff is ineligible for annual leave quota");

        // Applicable rules filtering per branch & gender
        var rulesOffF = (await policy.GetApplicableLeaveRulesAsync(leaveSunday, "female", ct, sOffF)).Select(r => r.SubCode).ToHashSet();
        var rulesOffM = (await policy.GetApplicableLeaveRulesAsync(leaveSunday, "male", ct, sOffM)).Select(r => r.SubCode).ToHashSet();
        var rulesOffNoG = (await policy.GetApplicableLeaveRulesAsync(leaveSunday, null, ct, sOffNoG)).Select(r => r.SubCode).ToHashSet();
        var rulesProb = (await policy.GetApplicableLeaveRulesAsync(leaveSunday, "female", ct, sProb)).Select(r => r.SubCode).ToHashSet();
        var rulesPt = (await policy.GetApplicableLeaveRulesAsync(leaveSunday, "male", ct, sPt)).Select(r => r.SubCode).ToHashSet();
        var rulesInt = (await policy.GetApplicableLeaveRulesAsync(leaveSunday, "female", ct, sInt)).Select(r => r.SubCode).ToHashSet();

        Check(rulesOffF.Contains("annual_standard") && rulesOffF.Contains("maternity_birth_standard") && !rulesOffF.Contains("paternity_normal"),
            "Female official sees annual + female maternity, not paternity");
        Check(rulesOffM.Contains("annual_standard") && rulesOffM.Contains("paternity_normal") && !rulesOffM.Contains("maternity_birth_standard"),
            "Male official sees annual + paternity, not female maternity");
        Check(!rulesOffNoG.Contains("maternity_birth_standard") && !rulesOffNoG.Contains("paternity_normal") && rulesOffNoG.Contains("annual_standard"),
            "Official without gender set does not see gender-specific rules");
        Check(!rulesProb.Contains("annual_standard") && !rulesProb.Contains("sick_self") && !rulesProb.Contains("maternity_birth_standard")
            && rulesProb.Contains("bereavement_immediate") && rulesProb.Contains("occupational_accident") && rulesProb.Contains("sick_unpaid"),
            "Probation sees bereavement/occupational/unpaid rules and hides annual/BHXH rules");
        Check(!rulesPt.Contains("annual_standard") && !rulesPt.Contains("bereavement_immediate") && !rulesPt.Contains("sick_self")
            && rulesPt.Contains("sick_unpaid") && rulesPt.Contains("unpaid_agreed") && rulesPt.Contains("other_special"),
            "Part-time sees only unpaid/other rules");
        Check(!rulesInt.Contains("annual_standard") && !rulesInt.Contains("bereavement_immediate") && !rulesInt.Contains("sick_self")
            && rulesInt.Contains("sick_unpaid") && rulesInt.Contains("unpaid_agreed") && rulesInt.Contains("other_special"),
            "Intern sees only unpaid/other rules");

        // End-to-end LeaveRequestService creation & rejection across branches + Sunday + child age
        var fakeFile = new StubFileService();
        var leaveSvc = new LeaveRequestService(new SelfServiceRepository(db), new UnitOfWork(db), fakeFile,
            new AuditLogHelper(db, new HttpContextAccessor()), db, policy);
        var dummyAttach = new FormFile(new MemoryStream("%PDF-1.4\n"u8.ToArray()), 0, 9, "attachment", "proof.pdf")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf"
        };

        async Task RejectLeave(Func<Task> act, string name)
        {
            try { await act(); } catch (AppException e) when (e.StatusCode == 400) { Check(true, name); return; }
            throw new Exception("Expected 400 rejection: " + name);
        }
        async Task RejectStatus(Func<Task> act, int statusCode, string name)
        {
            try { await act(); } catch (AppException e) when (e.StatusCode == statusCode) { Check(true, name); return; }
            throw new Exception($"Expected {statusCode} rejection: " + name);
        }

        // Official female submits annual leave ON A SUNDAY => succeeds with TotalDays == 1
        var sundayAnnual = await leaveSvc.CreateLeaveRequestAsync(uOffF, new CreateLeaveRequestInput
        {
            LeaveType = "annual", PolicyRuleId = rulesBySub["annual_standard"].RuleId,
            StartDate = leaveSunday, EndDate = leaveSunday, HalfDaySession = "full",
            Reason = "Xin nghỉ phép năm vào ngày Chủ nhật có lịch"
        }, ct);
        Check(sundayAnnual.TotalDays == 1m && sundayAnnual.Status == "pending",
            "Official staff can submit annual leave on Sunday and it counts as 1.0 day");

        // Official without gender rejected for prenatal_checkup
        await RejectLeave(() => leaveSvc.CreateLeaveRequestAsync(uOffNoG, new CreateLeaveRequestInput
        {
            LeaveType = "maternity", PolicyRuleId = rulesBySub["prenatal_checkup"].RuleId,
            StartDate = leaveSunday.AddDays(1), EndDate = leaveSunday.AddDays(1),
            Reason = "Khám thai kiểm thử thiếu giới tính", Attachment = dummyAttach
        }, ct), "Missing gender rejected for female maternity rule");

        // Official child age validation: missing DOB & 4-year-old rejected for sick_child_under3, accepted for sick_child_3to7
        await RejectLeave(() => leaveSvc.CreateLeaveRequestAsync(uOffF, new CreateLeaveRequestInput
        {
            LeaveType = "sick", PolicyRuleId = rulesBySub["sick_child_under3"].RuleId,
            StartDate = leaveSunday.AddDays(2), EndDate = leaveSunday.AddDays(2),
            EventDate = null,
            Reason = "Chăm con ốm kiểm thử thiếu ngày sinh của con", Attachment = dummyAttach
        }, ct), "Missing child DOB rejected for sick_child_under3");

        await RejectLeave(() => leaveSvc.CreateLeaveRequestAsync(uOffF, new CreateLeaveRequestInput
        {
            LeaveType = "sick", PolicyRuleId = rulesBySub["sick_child_under3"].RuleId,
            StartDate = leaveSunday.AddDays(2), EndDate = leaveSunday.AddDays(2),
            EventDate = leaveSunday.AddYears(-4),
            Reason = "Chăm con ốm kiểm thử tuổi vượt 3 tuổi", Attachment = dummyAttach
        }, ct), "Child aged 4 rejected for sick_child_under3");

        // Contract gap edge case: Official fixed-term contract ends at leaveEndPeriod -> leave spanning past expiry rejected for annual, accepted for unpaid
        await RejectLeave(() => leaveSvc.CreateLeaveRequestAsync(uOffM, new CreateLeaveRequestInput
        {
            LeaveType = "annual", PolicyRuleId = rulesBySub["annual_standard"].RuleId,
            StartDate = leaveEndPeriod.AddDays(-1), EndDate = leaveEndPeriod.AddDays(2),
            Reason = "Nghỉ phép năm tràn qua ngày hết hạn hợp đồng"
        }, ct), "Annual leave spanning past contract expiry (uncovered gap) rejected");

        var gapUnpaid = await leaveSvc.CreateLeaveRequestAsync(uOffM, new CreateLeaveRequestInput
        {
            LeaveType = "unpaid", PolicyRuleId = rulesBySub["unpaid_agreed"].RuleId,
            StartDate = leaveEndPeriod.AddDays(-1), EndDate = leaveEndPeriod.AddDays(1),
            Reason = "Nghỉ không lương tràn qua ngày hết hạn hợp đồng"
        }, ct);
        Check(gapUnpaid.Status == "pending", "Unpaid leave spanning past contract expiry still allowed");

        var sickChildOk = await leaveSvc.CreateLeaveRequestAsync(uOffF, new CreateLeaveRequestInput
        {
            LeaveType = "sick", PolicyRuleId = rulesBySub["sick_child_3to7"].RuleId,
            StartDate = leaveSunday.AddDays(2), EndDate = leaveSunday.AddDays(2),
            EventDate = leaveSunday.AddYears(-4),
            Reason = "Chăm con 4 tuổi bị sốt cần theo dõi", Attachment = dummyAttach
        }, ct);
        Check(sickChildOk.Status == "pending", "Child aged 4 accepted for sick_child_3to7");

        // Probation: rejected for annual & sick_self, accepted for bereavement_immediate & sick_unpaid
        await RejectLeave(() => leaveSvc.CreateLeaveRequestAsync(uProb, new CreateLeaveRequestInput
        {
            LeaveType = "annual", PolicyRuleId = rulesBySub["annual_standard"].RuleId,
            StartDate = leaveSunday, EndDate = leaveSunday, Reason = "Thử việc nộp đơn nghỉ phép năm"
        }, ct), "Probation rejected for annual leave");
        await RejectLeave(() => leaveSvc.CreateLeaveRequestAsync(uProb, new CreateLeaveRequestInput
        {
            LeaveType = "sick", PolicyRuleId = rulesBySub["sick_self"].RuleId,
            StartDate = leaveSunday, EndDate = leaveSunday, Reason = "Thử việc nộp đơn nghỉ ốm BHXH", Attachment = dummyAttach
        }, ct), "Probation rejected for BHXH sick leave");
        var probUnpaidSick = await leaveSvc.CreateLeaveRequestAsync(uProb, new CreateLeaveRequestInput
        {
            LeaveType = "unpaid", PolicyRuleId = rulesBySub["sick_unpaid"].RuleId,
            StartDate = leaveSunday, EndDate = leaveSunday, Reason = "Thử việc bị cảm sốt xin nghỉ ốm không lương"
        }, ct);
        Check(probUnpaidSick.Status == "pending" && probUnpaidSick.TotalDays == 1m,
            "Probation accepted for sick_unpaid on Sunday");

        // Part-time: rejected for annual & bereavement_immediate, accepted for sick_unpaid & other_special
        await RejectLeave(() => leaveSvc.CreateLeaveRequestAsync(uPt, new CreateLeaveRequestInput
        {
            LeaveType = "annual", PolicyRuleId = rulesBySub["annual_standard"].RuleId,
            StartDate = leaveSunday, EndDate = leaveSunday, Reason = "Bán thời gian nộp phép năm"
        }, ct), "Part-time rejected for annual leave");
        await RejectLeave(() => leaveSvc.CreateLeaveRequestAsync(uPt, new CreateLeaveRequestInput
        {
            LeaveType = "personal_paid", PolicyRuleId = rulesBySub["bereavement_immediate"].RuleId,
            StartDate = leaveSunday, EndDate = leaveSunday, EventDate = leaveSunday,
            Reason = "Bán thời gian nộp tang chế hưởng lương", Attachment = dummyAttach
        }, ct), "Part-time rejected for paid bereavement");
        var ptOther = await leaveSvc.CreateLeaveRequestAsync(uPt, new CreateLeaveRequestInput
        {
            LeaveType = "other", PolicyRuleId = rulesBySub["other_special"].RuleId,
            StartDate = leaveSunday, EndDate = leaveSunday, Reason = "Bác sĩ hợp tác xin nghỉ lịch công tác ngoài"
        }, ct);
        Check(ptOther.Status == "pending" && ptOther.LeaveType == "other",
            "Part-time accepted for 'other' special leave");

        // Intern: rejected for annual & occupational_accident, accepted for unpaid_agreed
        await RejectLeave(() => leaveSvc.CreateLeaveRequestAsync(uInt, new CreateLeaveRequestInput
        {
            LeaveType = "annual", PolicyRuleId = rulesBySub["annual_standard"].RuleId,
            StartDate = leaveSunday, EndDate = leaveSunday, Reason = "Thực tập sinh nộp phép năm"
        }, ct), "Intern rejected for annual leave");
        var intUnpaid = await leaveSvc.CreateLeaveRequestAsync(uInt, new CreateLeaveRequestInput
        {
            LeaveType = "unpaid", PolicyRuleId = rulesBySub["unpaid_agreed"].RuleId,
            StartDate = leaveSunday, EndDate = leaveSunday, Reason = "Thực tập sinh xin nghỉ lịch thi tại trường"
        }, ct);
        Check(intUnpaid.Status == "pending" && intUnpaid.TotalDays == 1m,
            "Intern accepted for unpaid_agreed leave on Sunday");

        // End-to-end Payroll Holiday Auto-Credit: Official receives holiday pay (even on Sunday), Part-Time does NOT
        var holMonth = new DateOnly(leaveSunday.Year, 3, 1);
        var holMonthStr = holMonth.ToString("yyyy-MM");
        var holSunday = holMonth.AddDays((7 - (int)holMonth.DayOfWeek) % 7);
        var workMon = holSunday.AddDays(1);
        db.PayrollLocks.Add(new PayrollLock { LockId = Guid.NewGuid(), PayMonth = holMonthStr, Status = "draft", LockedBy = hrUser });
        if (!await db.PublicHolidays.AnyAsync(h => h.HolidayDate == holSunday, ct))
        {
            db.PublicHolidays.Add(new PublicHoliday
            {
                HolidayId = Guid.NewGuid(), HolidayDate = holSunday, Year = holSunday.Year,
                Name = "Ngày Lễ Kiểm Thử Trùng Chủ Nhật", IsActive = true
            });
        }
        // Extend part-time, official & intern contracts to cover holMonth before calculation
        foreach (var c in await db.Contracts.Where(x => x.StaffId == sPt || x.StaffId == sOffF || x.StaffId == sInt).ToListAsync(ct))
        {
            if (c.EffectiveTo.HasValue && c.EffectiveTo.Value < holMonth.AddMonths(1))
                c.EffectiveTo = holMonth.AddMonths(2);
        }
        // Both Official (sOffF) and Part-time (sPt) work 1 clean on-time day on workMon
        foreach (var (sid, code) in new[] { (sOffF, "LV-OFF-F"), (sPt, "LV-PT") })
        {
            db.AttendanceRecords.Add(new AttendanceRecord
            {
                AttendanceId = Guid.NewGuid(), StaffId = sid, StaffCode = code, WorkDate = workMon,
                CheckIn = workMon.ToDateTime(new TimeOnly(7, 15)), CheckOut = workMon.ToDateTime(new TimeOnly(17, 0)),
                ActualHours = 8m, ShiftType = "main", ValidationStatus = "confirmed"
            });
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var payrollWithPolicy = new PayrollPeriodService(new PayrollPeriodRepository(db), new UnitOfWork(db),
            new AuditLogHelper(db, new HttpContextAccessor()), policyService: policy);
        var holPeriod = await payrollWithPolicy.CalculatePeriodAsync(hrUser, holMonthStr, ct);
        var offSlip = holPeriod.Payslips.Single(p => p.StaffId == sOffF);
        var ptSlip = holPeriod.Payslips.Single(p => p.StaffId == sPt);
        Check(offSlip.WorkDays == 2m, $"Official staff gets 1 worked day + 1 Sunday public holiday = 2.0 days (got {offSlip.WorkDays})");
        Check(ptSlip.WorkDays == 1m, $"Part-time staff gets 1 worked day only (no auto-holiday pay, got {ptSlip.WorkDays})");

        // Verify payslip detail fields (contractScope, leaveBreakdown filtering, attendance_penalty preservation on inline edit, unpaid_intern lookup, PDF generation)
        // 1) Attach an attendance_penalty deduction to offSlip and ensure GetPayslipDetailAsync & UpdatePayslipInlineAsync preserve it cleanly
        var offPayslipEntity = await db.Payslips.SingleAsync(p => p.PayslipId == offSlip.PayslipId, ct);
        const decimal testPenalty = 150_000m;
        db.PayslipDeductions.Add(new PayslipDeduction
        {
            PayslipDeductionId = Guid.NewGuid(),
            PayslipId = offSlip.PayslipId,
            DeductionType = "attendance_penalty",
            DeductionName = "Khấu trừ đi muộn / về sớm (1 ngày)",
            CalculationBase = 1m,
            Amount = testPenalty,
            Payer = "employee",
            Notes = "Test penalty preservation",
            CreatedAt = DateTime.UtcNow
        });
        offPayslipEntity.OtherDeduction = (offPayslipEntity.OtherDeduction ?? 0m) + testPenalty;
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var repoCheck = new PayrollPeriodRepository(db);
        var offDetailBeforeEdit = await repoCheck.GetPayslipDetailAsync(holMonthStr, offSlip.PayslipId, ct);
        Check(offDetailBeforeEdit is not null && offDetailBeforeEdit.ContractScope == ContractRules.ScopeOfficialLongTerm,
            $"Official payslip detail has ContractScope='official_longterm' (got {offDetailBeforeEdit?.ContractScope})");
        Check(offDetailBeforeEdit!.OtherDeduction == testPenalty,
            $"Official payslip detail exposes OtherDeduction={testPenalty} without double-subtracting union fee (got {offDetailBeforeEdit.OtherDeduction})");

        var ptDetail = await repoCheck.GetPayslipDetailAsync(holMonthStr, ptSlip.PayslipId, ct);
        Check(ptDetail is not null && ptDetail.ContractScope == ContractRules.ScopePartTime
            && !ptDetail.LeaveBreakdown.Any(l => l.Code == "annual" || l.Code == "maternity"),
            "Part-time payslip detail has ContractScope='part_time' and hides irrelevant 0-day leave rows");

        // 2) UpdatePayslipInlineAsync must preserve attendance_penalty!
        await payrollWithPolicy.UpdatePayslipInlineAsync(hrUser, holMonthStr, offSlip.PayslipId,
            new Vnc.HRMS.DTOs.Payroll.UpdatePayslipInlineRequest(
                WorkDays: offSlip.WorkDays,
                OnCallDays: 0m,
                BasePay: offSlip.BasePay,
                AllowanceAndDutyTotal: offSlip.AllowanceTotal,
                CommissionTotal: offSlip.CommissionTotal,
                Note: "Verify attendance penalty preserved"), ct);
        db.ChangeTracker.Clear();
        var offDetailAfterEdit = await repoCheck.GetPayslipDetailAsync(holMonthStr, offSlip.PayslipId, ct);
        Check(offDetailAfterEdit is not null && offDetailAfterEdit.OtherDeduction == testPenalty
            && offDetailAfterEdit.Deductions.Any(d => d.DeductionType == "attendance_penalty" && d.Amount == testPenalty),
            $"UpdatePayslipInlineAsync preserves attendance_penalty={testPenalty} (got OtherDeduction={offDetailAfterEdit?.OtherDeduction})");

        // 3) Mid-month contract transition note (Probation -> Official in same month)
        var midMonthStart = holMonth;
        var midSplit = holMonth.AddDays(14);
        var probContractForTransition = await db.Contracts.Where(c => c.StaffId == sProb).OrderByDescending(c => c.EffectiveFrom).FirstAsync(ct);
        probContractForTransition.EffectiveFrom = midMonthStart;
        probContractForTransition.EffectiveTo = midSplit;
        db.Contracts.Add(new Contract
        {
            ContractId = Guid.NewGuid(),
            StaffId = sProb,
            ContractCode = "HD-LV-TRANS-OFF",
            ContractType = ContractRules.FixedTerm,
            EmploymentGroup = ContractRules.Official,
            SalaryType = "monthly",
            MonthlySalary = 12_000_000m,
            DailyRate = Math.Round(12_000_000m / 26m, 2),
            StandardWorkingDays = 26m,
            TaxMethod = "progressive",
            EffectiveFrom = midSplit.AddDays(1),
            EffectiveTo = midSplit.AddYears(1),
            Status = "active",
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var transPeriod = await payrollWithPolicy.CalculatePeriodAsync(hrUser, holMonthStr, ct);
        var transSlip = transPeriod.Payslips.Single(p => p.StaffId == sProb);
        var transDetail = await repoCheck.GetPayslipDetailAsync(holMonthStr, transSlip.PayslipId, ct);
        Check(transDetail is not null && !string.IsNullOrWhiteSpace(transDetail.ContractTransitionNote)
            && transDetail.ContractTransitionNote!.Contains("→"),
            $"Mid-month contract transition populates ContractTransitionNote (got '{transDetail?.ContractTransitionNote}')");

        // 4) Release period ("approved") and test My Payslip lookup for unpaid intern vs official + PDF generation
        var holLock = await db.PayrollLocks.SingleAsync(l => l.PayMonth == holMonthStr, ct);
        holLock.Status = "approved";
        foreach (var p in await db.Payslips.Where(x => x.PayMonth == holMonthStr).ToListAsync(ct))
        {
            p.Status = "approved";
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var internLookup = await payrollWithPolicy.GetMyPayslipByMonthAsync(uInt, holMonthStr, ct);
        Check(internLookup.Availability == "unpaid_intern" && !string.IsNullOrWhiteSpace(internLookup.Message) && internLookup.Payslip is null,
            $"Unpaid intern gets Availability='unpaid_intern' on My Payslip (got '{internLookup.Availability}')");

        var offLookup = await payrollWithPolicy.GetMyPayslipByMonthAsync(uOffF, holMonthStr, ct);
        Check(offLookup.Availability == "available" && offLookup.Payslip is not null && offLookup.Payslip.InquiryOpen,
            "Approved (released) period returns Availability='available' with InquiryOpen=true");

        var pdfReleased = Vnc.HRMS.Services.Helpers.PayslipPdfGenerator.Generate(offLookup.Payslip!);
        var pdfFinalized = Vnc.HRMS.Services.Helpers.PayslipPdfGenerator.Generate(offLookup.Payslip! with { InquiryOpen = false });
        Check(pdfReleased.Length > 1000 && System.Text.Encoding.ASCII.GetString(pdfReleased, 0, 5) == "%PDF-"
            && pdfFinalized.Length > 1000 && System.Text.Encoding.ASCII.GetString(pdfFinalized, 0, 5) == "%PDF-",
            "PayslipPdfGenerator renders valid PDF for both released (approved) and finalized payslips");

        // 5) Enable BHXH for part-time staff (Luật BHXH 2024) without union fee & verify probation still rejects BHXH
        var compSvc = new CompensationService(new CompensationRepository(db), new PayrollParameterRepository(db),
            new UnitOfWork(db), new AuditLogHelper(db, new HttpContextAccessor()));
        var ptContract = await db.Contracts.AsNoTracking().Where(c => c.StaffId == sPt && c.Status == "active").FirstAsync(ct);
        var ptCompUpdated = await compSvc.UpdateContractCompensationAsync(ptContract.ContractId,
            new Vnc.HRMS.DTOs.Payroll.UpdateContractCompensationRequest(
                SalaryType: ptContract.SalaryType,
                DailyRate: ptContract.DailyRate,
                MonthlySalary: ptContract.MonthlySalary,
                StandardWorkingDays: ptContract.StandardWorkingDays ?? 26m,
                IsInsuranceEligible: true,
                InsuranceSalaryBasis: 6_000_000m,
                TaxMethod: ptContract.TaxMethod,
                SiteId: null,
                IsUnionMember: false,
                EffectiveFrom: PayrollParameterRules.TodayVn(),
                Note: "Bật BHXH cho nhân sự bán thời gian theo Luật BHXH 2024"), ct);
        Check(ptCompUpdated.IsInsuranceEligible && ptCompUpdated.InsuranceSalaryBasis == 6_000_000m && !ptCompUpdated.IsUnionMember,
            "Part-time contract can opt into BHXH independently of union membership");

        var ptInsuredRules = await policy.GetApplicableLeaveRulesAsync(holMonth.AddDays(5), "male", ct, sPt);
        Check(ptInsuredRules.Any(r => r.SubCode == "sick_self") && !ptInsuredRules.Any(r => r.SubCode == "annual_standard"),
            "Insured part-time staff unlocks BHXH sick leave while staying ineligible for annual leave");

        // Recalculate holMonth in draft and confirm BHXH = 10.5% * 6,000,000 = 630,000 and Union = 0 for sPt
        var holLockForPtIns = await db.PayrollLocks.SingleAsync(l => l.PayMonth == holMonthStr, ct);
        holLockForPtIns.Status = "draft";
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var ptInsPeriod = await payrollWithPolicy.CalculatePeriodAsync(hrUser, holMonthStr, ct);
        var ptInsSlip = ptInsPeriod.Payslips.Single(p => p.StaffId == sPt);
        Check(ptInsSlip.InsuranceDeduction == 630_000m && ptInsSlip.OtherDeduction == 0m,
            $"Insured part-time payslip deducts 630,000 BHXH and 0 union fee (got ins={ptInsSlip.InsuranceDeduction}, other={ptInsSlip.OtherDeduction})");

        // Probation contract MUST still reject enabling BHXH
        var probContract = await db.Contracts.AsNoTracking().Where(c => c.StaffId == sProb && c.ContractType == ContractRules.Probation).FirstAsync(ct);
        await RejectLeave(() => compSvc.UpdateContractCompensationAsync(probContract.ContractId,
            new Vnc.HRMS.DTOs.Payroll.UpdateContractCompensationRequest(
                SalaryType: probContract.SalaryType,
                DailyRate: probContract.DailyRate,
                MonthlySalary: probContract.MonthlySalary,
                StandardWorkingDays: probContract.StandardWorkingDays ?? 26m,
                IsInsuranceEligible: true,
                InsuranceSalaryBasis: 5_000_000m,
                TaxMethod: probContract.TaxMethod,
                SiteId: null,
                IsUnionMember: false,
                EffectiveFrom: probContract.EffectiveFrom,
                Note: "Thử bật BHXH cho hợp đồng thử việc"), ct),
            "Probation contract rejects enabling BHXH");

        // 6) Optimization batch verification: LV-01..LV-04, PR-02..PR-05
        // LV-01: Future policy version must not hide currently effective policy in GetDashboardAsync
        var todayVnTest = PayrollParameterRules.TodayVn();
        await policy.SaveConfigVersionAsync(hrUser, new Vnc.HRMS.DTOs.LaborPolicy.SaveLaborPolicyConfigRequest(
            Category: "attendance_penalty",
            PolicyKey: "penalty_tier1_max_minutes",
            DisplayName: "Ngưỡng tối đa mức phạt bậc 1 (phút)",
            Description: "Kiểm thử phiên bản hiệu lực trong tương lai",
            NumericValue: 15m,
            Unit: "minutes",
            EffectiveFrom: todayVnTest.AddDays(30),
            LegalReference: "Quy chế dự kiến tháng sau",
            NotifyEmployees: false), ct);
        var dashAfterFuture = await policy.GetDashboardAsync(todayVnTest.Year, ct);
        var activeTier1 = dashAfterFuture.ActiveConfigs.SingleOrDefault(c => c.PolicyKey == "penalty_tier1_max_minutes");
        Check(activeTier1 is not null && activeTier1.NumericValue == 10m,
            $"LV-01: Future config version preserves currently effective value=10 in dashboard (got {activeTier1?.NumericValue})");

        // LV-03: Emergency sick leave allowed without immediate attachment (deferred proof) + marriage 2 days pre-event
        var deferredSickDate = todayVnTest.AddDays(10);
        var deferredSick = await leaveSvc.CreateLeaveRequestAsync(uOffF, new CreateLeaveRequestInput
        {
            LeaveType = "sick", PolicyRuleId = rulesBySub["sick_self"].RuleId,
            StartDate = deferredSickDate, EndDate = deferredSickDate,
            Reason = "Sốt cao nhập viện đột xuất, sẽ bổ sung giấy ra viện sau", Attachment = null
        }, ct);
        Check(deferredSick.Status == "pending" && deferredSick.AttachmentUrl is null,
            "LV-03: Emergency sick_self leave accepts deferred attachment");
        var attachedSick = await leaveSvc.AttachDocumentAsync(uOffF, deferredSick.RequestId, dummyAttach, ct);
        Check(!string.IsNullOrWhiteSpace(attachedSick.AttachmentUrl),
            "LV-03: AttachDocumentAsync attaches deferred proof cleanly");

        var marriageEvent = todayVnTest.AddDays(25);
        var preMarriage = await leaveSvc.CreateLeaveRequestAsync(uOffF, new CreateLeaveRequestInput
        {
            LeaveType = "personal_paid", PolicyRuleId = rulesBySub["marriage_self"].RuleId,
            StartDate = marriageEvent.AddDays(-2), EndDate = marriageEvent, EventDate = marriageEvent,
            Reason = "Nghỉ chuẩn bị lễ cưới trước 2 ngày sự kiện", Attachment = dummyAttach
        }, ct);
        Check(preMarriage.Status == "pending" && preMarriage.TotalDays == 3m,
            "LV-03: marriage_self permits starting up to 2 days before EventDate");

        // LV-02 & LV-03: Self-approval blocked; HR Manager substitute approval works for Department Head's own leave; employee can self-cancel future approved leave
        var leaveApprovalSvc = new LeaveApprovalService(db, new AuditLogHelper(db, new HttpContextAccessor()), policy);
        var deptEntity = await db.Departments.SingleAsync(d => d.DepartmentId == department, ct);
        deptEntity.ManagerId = sOffF;
        await db.SaveChangesAsync(ct);

        await RejectStatus(() => leaveApprovalSvc.ApproveAsync(uOffF, Vnc.HRMS.Security.AccountRoles.DepartmentManager, preMarriage.RequestId, ct),
            403, "LV-02: Department head blocked from self-approving own leave request");

        var hrSubApproved = await leaveApprovalSvc.ApproveAsync(hrUser, Vnc.HRMS.Security.AccountRoles.HrManager, preMarriage.RequestId, ct);
        Check(hrSubApproved.Status == "approved",
            "LV-03: HR Manager can substitute-approve when requester is department head");

        var selfCancelled = await leaveSvc.CancelApprovedLeaveRequestAsync(uOffF, preMarriage.RequestId, "Thay đổi lịch gia đình", ct);
        Check(selfCancelled.Status == "withdrawn",
            "LV-03: Employee can self-cancel future approved leave when month unlocked");

        // LV-04: Batch quota summary matches single summary
        var batchQuotas = await policy.GetStaffQuotaSummariesBatchAsync([sOffF, sOffM, sPt], todayVnTest.Year, ct);
        var singleOffF = await policy.GetStaffQuotaSummaryAsync(sOffF, todayVnTest.Year, ct);
        Check(batchQuotas.Count == 3 && batchQuotas[sOffF].TotalEntitlementDays == singleOffF.TotalEntitlementDays
            && batchQuotas[sOffF].RemainingDays == singleOffF.RemainingDays,
            "LV-04: GetStaffQuotaSummariesBatchAsync matches GetStaffQuotaSummaryAsync accurately");

        // PR-05 & PR-03: Confirm period sends notifications, inline edit in approved keeps period 'approved',
        // inquiry exposes salary in approved period & blocks self-resolution, and Reopen -> Delete is blocked!
        var confirmedHol = await payrollWithPolicy.ConfirmPeriodAsync(hrUser, holMonthStr, new("Phát hành kiểm thử PR-05"), ct);
        Check(confirmedHol.Status == "approved", "PR-05: ConfirmPeriodAsync releases period as approved");
        var releaseNotifExists = await db.Notifications.AsNoTracking()
            .AnyAsync(n => n.RecipientId == uOffF && n.Type == "payslip_released", ct);
        Check(releaseNotifExists, "PR-05: ConfirmPeriodAsync notifies employee when payslip is released");

        var offSlipApproved = confirmedHol.Payslips.Single(p => p.StaffId == sOffF);
        var afterInlineOnApproved = await payrollWithPolicy.UpdatePayslipInlineAsync(hrUser, holMonthStr, offSlipApproved.PayslipId,
            new Vnc.HRMS.DTOs.Payroll.UpdatePayslipInlineRequest(
                offSlipApproved.WorkDays, offSlipApproved.OnCallDays, offSlipApproved.BasePay,
                offSlipApproved.AllowanceTotal, offSlipApproved.CommissionTotal, Note: "Hiệu chỉnh 1 phiếu sau phát hành"), ct);
        Check(afterInlineOnApproved.Status == "approved",
            $"PR-05: Inline edit on approved period keeps period status='approved' (got {afterInlineOnApproved.Status})");

        var inquirySvc = new PayrollInquiryService(
            new PayrollInquiryRepository(db),
            new PayrollPeriodRepository(db),
            new UnitOfWork(db),
            new AuditLogHelper(db, new HttpContextAccessor()));
        var createdInq = await inquirySvc.SubmitMyInquiryAsync(uOffF, new Vnc.HRMS.DTOs.Payroll.CreatePayrollInquiryRequest(
            PayMonth: holMonthStr, PayslipId: offSlipApproved.PayslipId, InquiryType: "other",
            Subject: "Kiểm tra số liệu thực lĩnh sau phát hành", Description: "Đề nghị kế toán kiểm tra giúp khoản phụ cấp.", Attachments: null), ct);
        Check(createdInq.SourceContext.FinalizedGrossPay.HasValue && createdInq.SourceContext.FinalizedNetPay.HasValue,
            "PR-05: PayrollInquiryService exposes salary figures to employee during approved (released) period");
        await RejectStatus(() => inquirySvc.ResolveAsync(uOffF, createdInq.ComplaintId,
            new Vnc.HRMS.DTOs.Payroll.ResolvePayrollInquiryRequest("resolved", "Tự xử lý khiếu nại của mình", null, null), ct),
            403, "PR-03: Self-resolution of own payroll inquiry is blocked");

        // Reopen -> Delete must be blocked because period was previously confirmed!
        await payrollWithPolicy.ReopenPeriodAsync(hrUser, holMonthStr, new("Mở lại kiểm thử PR-03"), ct);
        await RejectLeave(() => payrollWithPolicy.DeletePeriodAsync(hrUser, holMonthStr, ct),
            "PR-03: DeletePeriodAsync blocks deleting a period that was previously confirmed/finalized");

        Console.WriteLine("All leave policy, Sunday, My Payslip, BHXH & optimization integration checks passed.");
    }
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

sealed class StubFileService : IFileService
{
    public Task<UploadFileResponse> UploadAsync(Stream stream, string fileName, string contentType, long length, CancellationToken ct = default)
        => Task.FromResult(new UploadFileResponse("test", "/api/files/proof.pdf", "pdf", length));
}
