using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using ExcelDataReader;
using Vnc.HRMS.Common.Exceptions;

namespace Vnc.HRMS.Common.Excel;

public static class SimpleXlsxHelper
{
    public const int MaximumFileBytes = 10 * 1024 * 1024;
    public const int MaximumRows = 5_000;

    public static List<string[]> ReadFirstSheet(byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length > MaximumFileBytes)
        {
            throw new AppException(400, "Tệp Excel phải có dung lượng từ 1 byte đến 10 MB.");
        }

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        try
        {
            using var source = new MemoryStream(bytes, writable: false);
            if (bytes.Length >= 2 && bytes[0] == 'P' && bytes[1] == 'K')
            {
                using (var zip = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true))
                {
                    if (zip.Entries.Count > 2000 || zip.Entries.Sum(x => x.Length) > 100L * 1024 * 1024)
                    {
                        throw new AppException(400, "Nội dung giải nén của tệp Excel quá lớn.");
                    }
                }
                source.Position = 0;
            }

            using var reader = ExcelReaderFactory.CreateReader(source);
            var rows = new List<string[]>();
            while (reader.Read())
            {
                if (rows.Count >= MaximumRows)
                {
                    throw new AppException(400, $"Tệp Excel vượt quá giới hạn tối đa {MaximumRows:N0} dòng.");
                }

                var values = new string[reader.FieldCount];
                var hasAny = false;
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    var text = FormatCell(reader.GetValue(i));
                    values[i] = text;
                    if (!string.IsNullOrWhiteSpace(text)) hasAny = true;
                }

                if (hasAny)
                {
                    rows.Add(values);
                }
            }

            if (rows.Count == 0)
            {
                throw new AppException(400, "Tệp Excel không có dữ liệu.");
            }

            return rows;
        }
        catch (Exception ex) when (ex is not AppException && ex is not OperationCanceledException
            && (ex is IOException or InvalidDataException or ArgumentException or NotSupportedException
                || ex.GetType().Namespace?.StartsWith("ExcelDataReader", StringComparison.Ordinal) == true))
        {
            throw new AppException(400, "Tệp Excel không hợp lệ, bị hỏng hoặc có mật khẩu bảo vệ. Vui lòng sử dụng file .xlsx hoặc .xls.");
        }
    }

    public static string NormalizeKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            var lower = ch switch
            {
                'đ' or 'Đ' => 'd',
                _ => char.ToLowerInvariant(ch)
            };
            if (char.IsLetterOrDigit(lower))
            {
                sb.Append(lower);
            }
        }
        return sb.ToString();
    }

    public static string CollapseSpaces(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        return string.Join(' ', value.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    public static bool TryParseMoney(string? raw, out decimal amount)
    {
        amount = 0m;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var cleaned = raw.Trim()
            .Replace("VNĐ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("VND", "", StringComparison.OrdinalIgnoreCase)
            .Replace("đ", "", StringComparison.OrdinalIgnoreCase)
            .Replace("₫", "", StringComparison.OrdinalIgnoreCase)
            .Replace(" ", "");

        if (string.IsNullOrWhiteSpace(cleaned)) return false;

        // If string contains both '.' and ',' assume the last separator with <= 2 digits after is decimal
        var dotCount = cleaned.Count(c => c == '.');
        var commaCount = cleaned.Count(c => c == ',');

        if (dotCount > 0 && commaCount == 0)
        {
            var lastDot = cleaned.LastIndexOf('.');
            var digitsAfter = cleaned.Length - lastDot - 1;
            if (dotCount > 1 || digitsAfter == 3)
            {
                cleaned = cleaned.Replace(".", "");
            }
        }
        else if (commaCount > 0 && dotCount == 0)
        {
            var lastComma = cleaned.LastIndexOf(',');
            var digitsAfter = cleaned.Length - lastComma - 1;
            if (commaCount > 1 || digitsAfter == 3)
            {
                cleaned = cleaned.Replace(",", "");
            }
            else
            {
                cleaned = cleaned.Replace(',', '.');
            }
        }
        else if (dotCount > 0 && commaCount > 0)
        {
            var lastDot = cleaned.LastIndexOf('.');
            var lastComma = cleaned.LastIndexOf(',');
            if (lastComma > lastDot)
            {
                cleaned = cleaned.Replace(".", "").Replace(',', '.');
            }
            else
            {
                cleaned = cleaned.Replace(",", "");
            }
        }

        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
    }

    public static byte[] BuildTemplateXlsx(string sheetName, string[] headers, string[][] sampleRows)
    {
        var safeSheet = string.IsNullOrWhiteSpace(sheetName)
            ? "Template"
            : new string(sheetName.Where(c => c is not (':' or '\\' or '/' or '?' or '*' or '[' or ']')).Take(31).ToArray());

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteZipEntry(zip, "[Content_Types].xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" +
                """<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""" +
                """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""" +
                """<Default Extension="xml" ContentType="application/xml"/>""" +
                """<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>""" +
                """<Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""" +
                """<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""" +
                """</Types>""");

            WriteZipEntry(zip, "_rels/.rels",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" +
                """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""" +
                """<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>""" +
                """</Relationships>""");

            WriteZipEntry(zip, "xl/_rels/workbook.xml.rels",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" +
                """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""" +
                """<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>""" +
                """<Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>""" +
                """</Relationships>""");

            WriteZipEntry(zip, "xl/workbook.xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" +
                """<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">""" +
                $"""<sheets><sheet name="{XmlEscape(safeSheet)}" sheetId="1" r:id="rId1"/></sheets>""" +
                """</workbook>""");

            WriteZipEntry(zip, "xl/styles.xml",
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" +
                """<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""" +
                """<fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font></fonts>""" +
                """<fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF0369A1"/><bgColor indexed="64"/></patternFill></fill></fills>""" +
                """<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""" +
                """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""" +
                """<cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/></cellXfs>""" +
                """</styleSheet>""");

            var sheetXml = new StringBuilder();
            sheetXml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
            sheetXml.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><cols>""");
            for (var c = 0; c < headers.Length; c++)
            {
                sheetXml.Append($"""<col min="{c + 1}" max="{c + 1}" width="24" customWidth="1"/>""");
            }
            sheetXml.Append("</cols><sheetData>");

            AppendRow(sheetXml, 1, headers, styleIndex: 1);
            for (var r = 0; r < sampleRows.Length; r++)
            {
                AppendRow(sheetXml, r + 2, sampleRows[r], styleIndex: 0);
            }

            sheetXml.Append("</sheetData></worksheet>");
            WriteZipEntry(zip, "xl/worksheets/sheet1.xml", sheetXml.ToString());
        }

        return ms.ToArray();
    }

    private static void AppendRow(StringBuilder sb, int rowIndex, string[] cells, int styleIndex)
    {
        sb.Append($"""<row r="{rowIndex}">""");
        for (var c = 0; c < cells.Length; c++)
        {
            var colRef = ColumnLetter(c) + rowIndex;
            var val = cells[c] ?? string.Empty;
            sb.Append($"""<c r="{colRef}" t="inlineStr" s="{styleIndex}"><is><t>{XmlEscape(val)}</t></is></c>""");
        }
        sb.Append("</row>");
    }

    private static string ColumnLetter(int zeroBasedIndex)
    {
        var dividend = zeroBasedIndex + 1;
        var name = string.Empty;
        while (dividend > 0)
        {
            var modulo = (dividend - 1) % 26;
            name = Convert.ToChar('A' + modulo) + name;
            dividend = (dividend - modulo) / 26;
        }
        return name;
    }

    private static string XmlEscape(string text)
        => SecurityElement.Escape(text) ?? string.Empty;

    private static void WriteZipEntry(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(content);
    }

    private static string FormatCell(object? value) => value switch
    {
        null => string.Empty,
        string s => s.Trim(),
        DateTime dt => dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture).Trim(),
        _ => value.ToString()?.Trim() ?? string.Empty
    };
}
