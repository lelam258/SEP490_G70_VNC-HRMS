using ExcelDataReader;
using System.IO.Compression;
using System.Xml.Linq;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.Models;
using Vnc.HRMS.Services;

static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
static void Reject(Action action, string message)
{
    try { action(); } catch (AppException) { return; }
    throw new Exception(message);
}
var p = new Payslip {
    BasePay = 20_000_000m, GrossPay = 25_000_000m, NetPay = 23_450_000m,
    InsuranceSalaryBase = 10_000_000m, InsuranceDeduction = 1_050_000m,
    TaxDeduction = 400_000m, OtherDeduction = 100_000m,
    PersonalDeduction = 15_500_000m, DependentDeduction = 0, TaxableIncome = 8_350_000m
};
PayslipDeduction Line(string type, string name, decimal amount) => new() {
    DeductionType = type, DeductionName = name, Amount = amount, Payer = "employee"
};
var deductions = new[] {
    Line("insurance", "BHXH (NLĐ)", 800_000), Line("insurance", "BHYT (NLĐ)", 150_000),
    Line("insurance", "BHTN (NLĐ)", 100_000), Line("union_fee", "Trừ quỹ Công đoàn", 100_000)
};
var row = PayrollMisaExport.Map(p, "000001", "Nhân viên & kiểm thử", deductions);
Check((decimal)row[5]! == 5_000_000m && (decimal)row[14]! == 1_550_000m, "Income/deduction mapping incorrect");
Check(row.Skip(19).All(v => v is null), "Unknown employer costs must stay blank");
Reject(() => PayrollMisaExport.Map(p, "NV1", null, []), "Must reject missing insurance breakdown");
Reject(() => PayrollMisaExport.Map(p, "NV1", null, [Line("insurance", "Bảo hiểm bắt buộc (BHXH, BHYT, BHTN)", 1_050_000)]), "Must reject combined legacy insurance");
p.OtherDeduction = 150_000;
Reject(() => PayrollMisaExport.Map(p, "NV1", null, deductions), "Must reject unmapped deductions");
p.OtherDeduction = 100_000;
p.NetPay = 1;
Reject(() => PayrollMisaExport.Map(p, "NV1", null, deductions), "Must reject inconsistent net pay");
p.NetPay = 23_450_000;
var maternityRow = PayrollMisaExport.Map(p, "NV1", null, deductions, 1_000_000);
Check((decimal)maternityRow[16]! == 24_000_000, "Maternity must be excluded from taxable gross");
p.NetPay += 499;
Check((decimal)PayrollMisaExport.Map(p, "NV1", null, deductions)[18]! == p.NetPay, "Preserve saved rounded net");

// Independent reader verifies actual XLSX packaging, numeric cells and text employee codes.
var bytes = PayrollMisaExport.Write("2026-12", [row, PayrollMisaExport.Map(p, "=1+1", null, deductions)]);
using (var archive = new ZipArchive(new MemoryStream(bytes)))
{
    XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    using var sheet = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
    var xml = XDocument.Load(sheet);
    Check(xml.Descendants(ns + "mergeCell").Count() == 2, "Missing merged title/month");
    Check(xml.Descendants(ns + "pane").Single().Attribute("ySplit")!.Value == "3", "Freeze must follow row 3 header");
    Check(!xml.Descendants(ns + "t").Any(t => t.Value.Contains("Chọn dòng tiêu đề")), "Notes must not be exported");
    Check(archive.GetEntry("xl/styles.xml") != null, "Missing formatting styles");
}
System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
using var reader = ExcelReaderFactory.CreateReader(new MemoryStream(bytes));
for (var i = 1; i <= 3; i++) Check(reader.Read(), "Missing title/header row");
Check(reader.FieldCount == 23 && reader.GetString(0) == "Mã nhân viên (*)", "Incorrect template layout");
Check(reader.Read() && reader.GetString(0) == "000001", "Leading zeros lost");
Check(reader.GetDouble(3) == 20_000_000 && reader.GetDouble(18) == 23_450_000, "Numeric results changed");
Check(reader.GetString(1) == "Nhân viên & kiểm thử", "Unicode/XML escaping broken");
Check(reader.Read() && reader.GetString(0) == "=1+1", "Employee code must remain text, never a formula");
Console.WriteLine("PASS: MISA export mapping, validation and XLSX round-trip.");
if (args.Length == 1)
{
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0]))!);
    File.WriteAllBytes(args[0], bytes);
}
