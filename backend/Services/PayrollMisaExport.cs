using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Vnc.HRMS.Common.Exceptions;
using Vnc.HRMS.Models;

namespace Vnc.HRMS.Services;

// Export saved payroll results only; never recalculate with today's tax/insurance settings.
public static class PayrollMisaExport
{
    public static readonly string[] Headers = [
        "Mã nhân viên (*)", "Chức danh", "Hệ số lương", "Lương cơ bản",
        "Phụ cấp thuộc quỹ lương", "Phụ cấp khác", "Tổng số", "Số tiền tạm ứng",
        "Lương đóng BH", "BHXH nhân viên đóng", "BHYT nhân viên đóng", "BHTN nhân viên đóng",
        "KPCĐ nhân viên đóng", "Thuế TNCN", "Cộng các khoản khấu trừ", "Giảm trừ gia cảnh",
        "Tổng thu nhập chịu thuế TNCN", "Thu nhập tính thuế TNCN", "Số tiền còn được lĩnh",
        "BHXH công ty đóng", "BHYT công ty đóng", "BHTN công ty đóng", "KPCĐ công ty đóng"
    ];

    public static object?[] Map(Payslip p, string code, string? position, IReadOnlyList<PayslipDeduction> deductions, decimal maternity = 0m)
    {
        void Reject(string reason) => throw new AppException(400, $"Nhân viên {code}: {reason}");
        if (string.IsNullOrWhiteSpace(code)) Reject("thiếu mã nhân viên MISA.");
        if (p.BasePay is null || p.GrossPay is null || p.NetPay is null || p.InsuranceDeduction is null
            || p.TaxDeduction is null || p.OtherDeduction is null || p.TaxableIncome is null
            || p.PersonalDeduction is null || p.DependentDeduction is null || p.InsuranceSalaryBase is null)
            Reject("phiếu lương thiếu kết quả đã lưu; cần tính và chốt lại kỳ lương.");
        decimal social = 0, health = 0, unemployment = 0;
        foreach (var d in deductions.Where(d => d.Payer == "employee" && d.DeductionType == "insurance"))
        {
            // Only accept the individual names produced by BuildDeductionLines.
            switch (d.DeductionName)
            {
                case "BHXH (NLĐ)": social += d.Amount; break;
                case "BHTNLĐ (NLĐ)": social += d.Amount; break;
                case "BHYT (NLĐ)": health += d.Amount; break;
                case "BHTN (NLĐ)": unemployment += d.Amount; break;
                default: if (d.Amount != 0) Reject("bảo hiểm chưa tách đủ BHXH/BHYT/BHTN; cần cập nhật chi tiết trước khi xuất."); break;
            }
        }
        if (Math.Abs(social + health + unemployment - p.InsuranceDeduction!.Value) > 0.01m)
            Reject("tổng chi tiết bảo hiểm không khớp phiếu lương.");
        var union = deductions.Where(d => d.Payer == "employee" && d.DeductionType == "union_fee").Sum(d => d.Amount);
        var attendancePenalty = deductions.Where(d => d.Payer == "employee" && d.DeductionType == "attendance_penalty").Sum(d => d.Amount);
        if (Math.Abs(union + attendancePenalty - p.OtherDeduction!.Value) > 0.01m)
            Reject("khoản khấu trừ khác chưa ánh xạ được vào KPCĐ / khấu trừ chấm công của mẫu MISA.");
        var gross = p.GrossPay!.Value;
        var basePay = p.BasePay!.Value;
        if (new[] { basePay, gross, p.NetPay!.Value, p.InsuranceSalaryBase!.Value,
            social, health, unemployment, union, attendancePenalty, p.TaxDeduction!.Value,
            p.PersonalDeduction!.Value, p.DependentDeduction!.Value, p.TaxableIncome!.Value, maternity }.Any(v => v < 0m))
            Reject("có số tiền âm; cần đối soát trước khi xuất MISA.");
        if (maternity > gross) Reject("trợ cấp thai sản lớn hơn tổng thu nhập.");
        if (gross < basePay) Reject("tổng thu nhập nhỏ hơn lương cơ bản.");
        var totalDeductions = social + health + unemployment + union + attendancePenalty + p.TaxDeduction!.Value;
        // Preserve rounding of take-home pay, but reject inconsistent saved results.
        if (Math.Abs(gross - totalDeductions - p.NetPay!.Value) > 500m)
            Reject("thực lĩnh không khớp thu nhập và khấu trừ (chênh lệch vượt 500 đồng).");
        return [code, position, null, basePay, 0m, gross - basePay, gross, 0m,
            p.InsuranceSalaryBase ?? 0m, social, health, unemployment, union, p.TaxDeduction,
            totalDeductions, (p.PersonalDeduction ?? 0m) + (p.DependentDeduction ?? 0m),
            Math.Max(0m, gross - maternity), p.TaxableIncome ?? 0m, p.NetPay,
            null, null, null, null];
    }

    public static byte[] Write(string month, IReadOnlyList<object?[]> rows)
    {
        XNamespace s = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        List<object?[]> data = [
            ["BẢNG LƯƠNG CỐ ĐỊNH"],
            [$"Kỳ lương: {month}"],
            Headers.Cast<object?>().ToArray()
        ];
        data.AddRange(rows);
        var sheetData = new XElement(s + "sheetData");
        for (var i = 0; i < data.Count; i++)
        {
            var row = new XElement(s + "row", new XAttribute("r", i + 1),
                new XAttribute("ht", i == 0 ? 20.4 : i == 1 ? 20.4 : i == 2 ? 33.8 : 13.8), new XAttribute("customHeight", 1));
            for (var j = 0; j < data[i].Length; j++)
            {
                var value = data[i][j];
                var cell = new XElement(s + "c", new XAttribute("r", $"{(char)('A' + j)}{i + 1}"),
                    new XAttribute("s", i == 0 ? 1 : i == 1 ? 2 : i == 2 ? 3 : j < 2 ? 4 : 5));
                if (value is null) { row.Add(cell); continue; }
                if (value is decimal number)
                    cell.Add(new XElement(s + "v", number.ToString(CultureInfo.InvariantCulture)));
                else
                    cell.Add(new XAttribute("t", "inlineStr"), new XElement(s + "is", new XElement(s + "t", value.ToString())));
                row.Add(cell);
            }
            sheetData.Add(row);
        }
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            void Entry(string path, XDocument document) { using var output = zip.CreateEntry(path).Open(); document.Save(output); }
            XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
            XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships";
            Entry("[Content_Types].xml", new(new XElement(types + "Types",
                new XElement(types + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(types + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                new XElement(types + "Override", new XAttribute("PartName", "/xl/workbook.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
                new XElement(types + "Override", new XAttribute("PartName", "/xl/styles.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml")),
                new XElement(types + "Override", new XAttribute("PartName", "/xl/worksheets/sheet1.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")))));
            Entry("_rels/.rels", new(new XElement(rel + "Relationships", new XElement(rel + "Relationship", new XAttribute("Id", "rId1"), new XAttribute("Type", r.NamespaceName + "/officeDocument"), new XAttribute("Target", "xl/workbook.xml")))));
            Entry("xl/workbook.xml", new(new XElement(s + "workbook", new XElement(s + "sheets", new XElement(s + "sheet", new XAttribute("name", "Bảng lương cố định"), new XAttribute("sheetId", "1"), new XAttribute(r + "id", "rId1"))))));
            Entry("xl/_rels/workbook.xml.rels", new(new XElement(rel + "Relationships",
                new XElement(rel + "Relationship", new XAttribute("Id", "rId1"), new XAttribute("Type", r.NamespaceName + "/worksheet"), new XAttribute("Target", "worksheets/sheet1.xml")),
                new XElement(rel + "Relationship", new XAttribute("Id", "rId2"), new XAttribute("Type", r.NamespaceName + "/styles"), new XAttribute("Target", "styles.xml")))));
            Entry("xl/styles.xml", XDocument.Parse("""
                <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
                  <fonts count="3">
                    <font><sz val="10"/><name val="Arial Unicode MS"/></font>
                    <font><b/><sz val="16"/><color rgb="FF000000"/><name val="Times New Roman"/></font>
                    <font><b/><sz val="11"/><name val="Times New Roman"/></font>
                  </fonts>
                  <fills count="4"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FFB7DEE8"/><bgColor indexed="64"/></patternFill></fill><fill><patternFill patternType="solid"><fgColor rgb="FFFDE9D9"/><bgColor indexed="64"/></patternFill></fill></fills>
                  <borders count="2"><border/><border><left style="thin"><color rgb="FF000000"/></left><right style="thin"><color rgb="FF000000"/></right><top style="thin"><color rgb="FF000000"/></top><bottom style="thin"><color rgb="FF000000"/></bottom></border></borders>
                  <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
                  <cellXfs count="6">
                    <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
                    <xf numFmtId="0" fontId="1" fillId="3" borderId="0" xfId="0" applyAlignment="1"><alignment horizontal="left" vertical="center"/></xf>
                    <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment horizontal="left" vertical="center"/></xf>
                    <xf numFmtId="0" fontId="2" fillId="2" borderId="1" xfId="0" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
                    <xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1" applyAlignment="1"><alignment vertical="center"/></xf>
                    <xf numFmtId="3" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1" applyNumberFormat="1" applyAlignment="1"><alignment horizontal="right" vertical="center"/></xf>
                  </cellXfs>
                  <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
                </styleSheet>
                """));
            Entry("xl/worksheets/sheet1.xml", new(new XElement(s + "worksheet",
                new XElement(s + "sheetViews", new XElement(s + "sheetView", new XAttribute("workbookViewId", 0), new XAttribute("showGridLines", 0),
                    new XElement(s + "pane", new XAttribute("xSplit", 2), new XAttribute("ySplit", 3), new XAttribute("topLeftCell", "C4"), new XAttribute("activePane", "bottomRight"), new XAttribute("state", "frozen")))),
                new XElement(s + "cols",
                    new XElement(s + "col", new XAttribute("min", 1), new XAttribute("max", 23), new XAttribute("width", 20.67), new XAttribute("customWidth", 1))),
                sheetData,
                new XElement(s + "autoFilter", new XAttribute("ref", $"A3:W{data.Count}")),
                new XElement(s + "mergeCells", new XAttribute("count", 2), new XElement(s + "mergeCell", new XAttribute("ref", "A1:W1")), new XElement(s + "mergeCell", new XAttribute("ref", "A2:W2"))))));
        }
        return stream.ToArray();
    }
}
