using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;

namespace TSSC.Unified.Services;

public sealed record AttendanceRow(int RowNumber, int BatchCandidateId, string CandidateKey,
    DateTime Date, string Status, TimeSpan? InTime, TimeSpan? OutTime, string? Remarks);

public sealed class AttendanceParseResult
{
    public List<AttendanceRow> Rows { get; } = new();
    public List<ImportError> Errors { get; } = new();
    public int TotalRows { get; set; }
    public int Unmarked { get; set; }
    public bool Success => Errors.Count == 0 && Rows.Count > 0;
}

public static class AttendanceTemplate
{
    public static readonly string[] Headers =
        { "Batch ID", "Candidate ID", "Candidate Name", "Attendance Date", "Attendance Status", "In Time", "Out Time", "Remarks" };
    public static readonly string[] Statuses = { "Present", "Absent", "Leave" };
    public const int MaxRows = 20000;
}

public interface IAttendanceImportService
{
    AttendanceParseResult Parse(IFormFile file, string batchCode, DateTime start, DateTime end,
        IReadOnlyDictionary<string, (int Id, string Name)> candidates);

    /// <summary>Null when candidates x days exceeds the row limit.</summary>
    byte[]? GenerateTemplate(string batchCode, DateTime start, DateTime end,
        IReadOnlyList<(string Key, string Name)> candidates);
}

public class AttendanceImportService : IAttendanceImportService
{
    private const int MaxErrors = 500;
    private static readonly string[] DateFormats = { "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy" };
    private static readonly string[] TimeFormats = { "H:mm", "HH:mm", "h:mm tt", "hh:mm tt", "H:mm:ss", "HH:mm:ss", "h:mm:ss tt" };

    public AttendanceParseResult Parse(IFormFile file, string batchCode, DateTime start, DateTime end,
        IReadOnlyDictionary<string, (int Id, string Name)> candidates)
    {
        var result = new AttendanceParseResult();
        try
        {
            using var stream = file.OpenReadStream();
            using var wb = new XLWorkbook(stream);
            var ws = wb.Worksheets.FirstOrDefault(w => w.Name.Equals("Attendance", StringComparison.OrdinalIgnoreCase))
                     ?? wb.Worksheets.First();

            // headers, matched by name
            var map = new Dictionary<string, int>();
            var raw = new Dictionary<string, string>();
            var lastCol = ws.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 0;
            for (var c = 1; c <= lastCol; c++)
            {
                var h = ws.Cell(1, c).GetString();
                if (string.IsNullOrWhiteSpace(h)) continue;
                var key = Norm(h); raw[key] = h.Trim();
                if (!map.TryAdd(key, c)) result.Errors.Add(new(1, h.Trim(), $"Duplicate column '{h.Trim()}'."));
            }
            var known = AttendanceTemplate.Headers.Select(Norm).ToHashSet();
            foreach (var k in map.Keys.Where(k => !known.Contains(k)))
                result.Errors.Add(new(1, raw[k], $"Unexpected column '{raw[k]}'. Please download and use the latest attendance template."));
            foreach (var h in new[] { "Batch ID", "Candidate ID", "Attendance Date", "Attendance Status" }.Where(h => !map.ContainsKey(Norm(h))))
                result.Errors.Add(new(1, h, $"Required column '{h}' is missing."));
            if (result.Errors.Count > 0) return result;

            int? Col(string h) => map.TryGetValue(Norm(h), out var c) ? c : null;
            string? Txt(int row, string h) => Col(h) is int c ? ReadText(ws.Cell(row, c)) : null;

            var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;
            var seen = new HashSet<string>();
            var marked = new Dictionary<DateTime, HashSet<string>>();

            for (var r = 2; r <= lastRow; r++)
            {
                if (result.Errors.Count >= MaxErrors)
                { result.Errors.Add(new(0, "", $"Too many errors. Showing the first {MaxErrors}.")); break; }

                if (AttendanceTemplate.Headers.All(h => Col(h) is not int c || ws.Cell(r, c).IsEmpty())) continue;
                if (++result.TotalRows > AttendanceTemplate.MaxRows)
                { result.Errors.Add(new(r, "", $"The file has more than {AttendanceTemplate.MaxRows} rows.")); break; }

                var statusText = Txt(r, "Attendance Status");
                var inCell = Col("In Time") is int ic ? ws.Cell(r, ic) : null;
                var outCell = Col("Out Time") is int oc ? ws.Cell(r, oc) : null;
                var remarks = Txt(r, "Remarks");

                // prefilled row left blank = not marked (Sunday, holiday)
                if (statusText == null && (inCell?.IsEmpty() ?? true) && (outCell?.IsEmpty() ?? true) && remarks == null)
                { result.Unmarked++; continue; }

                var before = result.Errors.Count;

                var batchText = Txt(r, "Batch ID");
                if (batchText == null) result.Errors.Add(new(r, "Batch ID", "Required."));
                else if (!batchText.Equals(batchCode, StringComparison.OrdinalIgnoreCase))
                    result.Errors.Add(new(r, "Batch ID", $"Batch ID '{batchText}' does not match '{batchCode}'."));

                var key = Txt(r, "Candidate ID"); (int Id, string Name) cand = default; var found = false;
                if (key == null) result.Errors.Add(new(r, "Candidate ID", "Required."));
                else if (!(found = candidates.TryGetValue(key, out cand)))
                    result.Errors.Add(new(r, "Candidate ID", $"Candidate ID '{key}' is not in this batch."));

                var (date, dBad) = ReadDate(ws.Cell(r, Col("Attendance Date")!.Value));
                if (dBad) result.Errors.Add(new(r, "Attendance Date", "Invalid date. Use dd/MM/yyyy."));
                else if (date == null) result.Errors.Add(new(r, "Attendance Date", "Required."));
                else if (date.Value.Date < start.Date || date.Value.Date > end.Date)
                    result.Errors.Add(new(r, "Attendance Date", $"Date must be between {start:dd/MM/yyyy} and {end:dd/MM/yyyy}."));

                var status = statusText == null ? null
                    : AttendanceTemplate.Statuses.FirstOrDefault(s => s.Equals(statusText, StringComparison.OrdinalIgnoreCase));
                if (statusText == null) result.Errors.Add(new(r, "Attendance Status", "Required when a time or remark is entered."));
                else if (status == null) result.Errors.Add(new(r, "Attendance Status", $"'{statusText}' is not allowed. Use Present, Absent or Leave."));

                TimeSpan? tin = null, tout = null;
                if (inCell != null) { var (t, bad) = ReadTime(inCell); if (bad) result.Errors.Add(new(r, "In Time", "Invalid time. Use hh:mm.")); tin = t; }
                if (outCell != null) { var (t, bad) = ReadTime(outCell); if (bad) result.Errors.Add(new(r, "Out Time", "Invalid time. Use hh:mm.")); tout = t; }
                if (tin != null && tout != null && tout <= tin) result.Errors.Add(new(r, "Out Time", "Out time must be later than in time."));
                if (remarks != null && remarks.Length > 500) result.Errors.Add(new(r, "Remarks", "Maximum 500 characters."));

                if (found && date != null && !seen.Add($"{key!.ToUpperInvariant()}|{date.Value:yyyyMMdd}"))
                    result.Errors.Add(new(r, "Attendance Date", $"Duplicate row for candidate '{key}' on {date.Value:dd/MM/yyyy}."));

                if (result.Errors.Count == before && found && date != null && status != null)
                {
                    var d = date.Value.Date;
                    result.Rows.Add(new AttendanceRow(r, cand.Id, key!, d, status,
                        tin == null ? null : new TimeSpan(tin.Value.Hours, tin.Value.Minutes, 0),
                        tout == null ? null : new TimeSpan(tout.Value.Hours, tout.Value.Minutes, 0), remarks));
                    if (!marked.TryGetValue(d, out var set)) marked[d] = set = new(StringComparer.OrdinalIgnoreCase);
                    set.Add(key!);
                }
            }

            // completeness, reported only when every row is otherwise valid
            if (result.Errors.Count == 0)
            {
                if (result.Rows.Count == 0)
                    result.Errors.Add(new(0, "", "No attendance has been marked. Fill the Attendance Status column."));
                foreach (var kv in candidates.OrderBy(c => c.Key))
                    if (!result.Rows.Any(x => x.CandidateKey.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)))
                        result.Errors.Add(new(0, "Candidate ID", $"No attendance is marked for {kv.Key} ({kv.Value.Name})."));
                foreach (var day in marked.Keys.OrderBy(d => d))
                    foreach (var kv in candidates.OrderBy(c => c.Key).Where(c => !marked[day].Contains(c.Key)))
                    {
                        if (result.Errors.Count >= MaxErrors) break;
                        result.Errors.Add(new(0, "Attendance Date", $"{day:dd/MM/yyyy}: attendance is not marked for {kv.Key} ({kv.Value.Name})."));
                    }
            }
        }
        catch (Exception)
        {
            result.Errors.Add(new(0, "", "The Excel file could not be read. Please check its format."));
        }
        return result;
    }

    public byte[]? GenerateTemplate(string batchCode, DateTime start, DateTime end, IReadOnlyList<(string Key, string Name)> candidates)
    {
        var days = (end.Date - start.Date).Days + 1;
        if (days <= 0 || (long)days * candidates.Count > AttendanceTemplate.MaxRows) return null;

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Attendance");
        ws.Style.Font.FontName = "Arial"; ws.Style.Font.FontSize = 10;
        for (var i = 0; i < AttendanceTemplate.Headers.Length; i++)
        {
            var c = ws.Cell(1, i + 1); c.Value = AttendanceTemplate.Headers[i];
            c.Style.Font.Bold = true; c.Style.Font.FontColor = XLColor.White;
            c.Style.Fill.BackgroundColor = XLColor.FromHtml(i is 0 or 1 or 3 or 4 ? "#1F4E79" : "#5B9BD5");
        }
        var row = 2;
        for (var d = start.Date; d <= end.Date; d = d.AddDays(1))
            foreach (var (key, name) in candidates)
            {
                ws.Cell(row, 1).Value = batchCode; ws.Cell(row, 2).Value = key; ws.Cell(row, 3).Value = name;
                ws.Cell(row, 4).Value = d; row++;
            }
        var last = Math.Max(row - 1, 2);
        ws.Range(2, 1, last, 3).Style.NumberFormat.Format = "@";
        ws.Range(2, 4, last, 4).Style.NumberFormat.Format = "dd/MM/yyyy";
        ws.Range(2, 6, last, 7).Style.NumberFormat.Format = "hh:mm";
        var dv = ws.Range(2, 5, last, 5).CreateDataValidation();
        dv.List("\"" + string.Join(",", AttendanceTemplate.Statuses) + "\"", true);
        dv.IgnoreBlanks = true;
        dv.InCellDropdown = true;
        ws.Columns().Width = 20; ws.Column(3).Width = 32; ws.Column(8).Width = 40;
        ws.SheetView.FreezeRows(1);

        var info = wb.Worksheets.Add("Instructions");
        string[] lines =
        {
            $"Attendance for batch {batchCode} ({start:dd/MM/yyyy} to {end:dd/MM/yyyy}).",
            "Every candidate and every date is prefilled. Choose Present, Absent or Leave in Attendance Status.",
            "Leave the status blank for days with no training (Sundays, holidays). Delete rows if you prefer.",
            "On any day you mark, every candidate must be marked. Do not change Batch ID, Candidate ID or the date columns.",
            "In Time and Out Time are optional (hh:mm). Maximum 20000 rows."
        };
        for (var i = 0; i < lines.Length; i++) info.Cell(i + 1, 1).Value = lines[i];
        info.Column(1).Width = 120;

        using var ms = new MemoryStream(); wb.SaveAs(ms); return ms.ToArray();
    }

    // ----------------------------------------------------------------- helpers
    private static string Norm(string s) => Regex.Replace(s.Replace("*", ""), @"\s+", " ").Trim().ToLowerInvariant();

    private static string? ReadText(IXLCell cell)
    {
        if (cell.IsEmpty()) return null;
        var s = cell.DataType switch
        {
            XLDataType.Number => ((decimal)cell.GetDouble()).ToString(CultureInfo.InvariantCulture),
            XLDataType.DateTime => cell.GetDateTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            _ => cell.GetString()
        };
        s = s?.Trim();
        return string.IsNullOrWhiteSpace(s) || s.Equals("NA", StringComparison.OrdinalIgnoreCase) ? null : s;
    }

    private static (DateTime? Value, bool Invalid) ReadDate(IXLCell cell)
    {
        if (cell.IsEmpty()) return (null, false);
        if (cell.DataType == XLDataType.DateTime) return (cell.GetDateTime(), false);
        if (cell.DataType == XLDataType.Number)
        { try { return (DateTime.FromOADate(cell.GetDouble()), false); } catch { return (null, true); } }
        var s = cell.GetString().Trim();
        if (s.Length == 0) return (null, false);
        return DateTime.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? (d, false) : (null, true);
    }

    private static (TimeSpan? Value, bool Invalid) ReadTime(IXLCell cell)
    {
        if (cell.IsEmpty()) return (null, false);
        if (cell.DataType == XLDataType.DateTime) return (cell.GetDateTime().TimeOfDay, false);
        if (cell.DataType == XLDataType.TimeSpan) return (cell.GetTimeSpan(), false);
        if (cell.DataType == XLDataType.Number)
        { var v = cell.GetDouble(); return v is >= 0 and < 1 ? (TimeSpan.FromDays(v), false) : (null, true); }
        var s = cell.GetString().Trim();
        if (s.Length == 0 || s.Equals("NA", StringComparison.OrdinalIgnoreCase)) return (null, false);
        return DateTime.TryParseExact(s, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? (d.TimeOfDay, false) : (null, true);
    }
}