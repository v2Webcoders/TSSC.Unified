using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using System.Globalization;
using System.Text.RegularExpressions;

namespace TSSC.Unified.Services
{
    // Hook for calculating Pass/Fail from marks. Today the uploader enters the result.
    // If the client later wants it calculated: return "Pass"/"Fail" here (for example from a pass %
    // stored per job role or project). The upload then rejects any row whose entered result differs,
    // and the Result column can be dropped from the template.
    public static class AssessmentResultRules
    {
        public static string? Calculate(decimal? theory, decimal? practical, decimal? total) => null;
    }

    public class AssessmentMarkRow
    {
        public int Row { get; set; }
        public string CandidateKey { get; set; } = "";
        public DateTime AssessmentDate { get; set; }
        public decimal? Theory { get; set; }
        public decimal? Practical { get; set; }
        public decimal? Total { get; set; }
        public string Result { get; set; } = "";
        public string? Remarks { get; set; }
    }

    public class AssessmentMarksParseResult
    {
        public List<AssessmentMarkRow> Rows { get; set; } = new();
        public List<WeeklyError> Errors { get; set; } = new();
        public bool Success => Errors.Count == 0;
    }

    public static class AssessmentMarksHelper
    {
        public const decimal MaxMarks = 1000;
        public const long MaxFileBytes = 5 * 1024 * 1024;

        private static readonly string[] Headers =
            { "Candidate ID", "Candidate Name", "Assessment Date", "Theory Marks", "Practical Marks", "Total Marks", "Result", "Remarks" };

        private static string Norm(string? s) => Regex.Replace(s ?? "", @"\s+", "").ToLowerInvariant();

        public static async Task<string?> ValidateFileAsync(IFormFile? f)
        {
            if (f == null || f.Length == 0) return "Choose the marks Excel file.";
            if (f.Length > MaxFileBytes) return "The file must be 5 MB or smaller.";
            if (!Path.GetExtension(f.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase)) return "Only .xlsx files are supported.";
            var h = new byte[2];
            await using (var s = f.OpenReadStream()) _ = await s.ReadAsync(h, 0, 2);
            return h[0] == 0x50 && h[1] == 0x4B ? null : "The file is not a valid Excel file.";
        }

        // ---------- template ----------
        public static byte[] GenerateTemplate(string batchCode, int attempt, List<(string id, string name)> candidates)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Marks");
            for (int i = 0; i < Headers.Length; i++)
            {
                var c = ws.Cell(1, i + 1);
                c.Value = Headers[i];
                c.Style.Font.Bold = true;
                c.Style.Fill.BackgroundColor = XLColor.LightBlue;
            }
            int r = 2;
            foreach (var (id, name) in candidates) { ws.Cell(r, 1).SetValue(id); ws.Cell(r, 2).SetValue(name); r++; }
            var last = Math.Max(r - 1, 2);
            ws.Range(2, 1, last, 2).Style.NumberFormat.Format = "@";
            ws.Range(2, 3, last, 3).Style.NumberFormat.Format = "dd/MM/yyyy";
            ws.Range(2, 8, last, 8).Style.NumberFormat.Format = "@";

            var lists = wb.Worksheets.Add("Lists");
            lists.Cell(1, 1).Value = "Pass"; lists.Cell(2, 1).Value = "Fail"; lists.Cell(3, 1).Value = "Absent";
            lists.Visibility = XLWorksheetVisibility.Hidden;
            var dv = ws.Range(2, 7, last, 7).CreateDataValidation();
            dv.List(lists.Range(1, 1, 3, 1), true);
            dv.IgnoreBlanks = true;

            ws.SheetView.FreezeRows(1);
            ws.Columns().Width = 18; ws.Column(2).Width = 30; ws.Column(8).Width = 36;

            var info = wb.Worksheets.Add("Info");
            info.Cell(1, 1).Value = "Batch ID"; info.Cell(1, 2).SetValue(batchCode);
            info.Cell(2, 1).Value = "Attempt"; info.Cell(2, 2).Value = attempt;
            info.Cell(4, 1).Value = "Enter the assessment date (dd/MM/yyyy), marks and the result for every candidate listed.";
            info.Cell(5, 1).Value = "Pass or Fail: Theory, Practical and Total marks are required, and Total must equal Theory + Practical.";
            info.Cell(6, 1).Value = "Absent: leave all marks blank.";
            info.Cell(7, 1).Value = "Do not add, remove or change the Candidate IDs.";
            info.Column(1).Width = 18; info.Column(2).Width = 30;

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ---------- parse + validate ----------
        public static AssessmentMarksParseResult Parse(Stream stream, string batchCode, int attempt,
            DateTime batchStart, List<(string id, string name)> expected)
        {
            var res = new AssessmentMarksParseResult();
            void Err(int row, string col, string msg) => res.Errors.Add(new WeeklyError { Row = row, Column = col, Message = msg });

            XLWorkbook wb;
            try { wb = new XLWorkbook(stream); }
            catch { Err(0, "File", "The file is not a valid Excel file."); return res; }

            using (wb)
            {
                var info = wb.Worksheets.FirstOrDefault(w => Norm(w.Name) == "info");
                if (info == null ||
                    !string.Equals(info.Cell(1, 2).GetString().Trim(), batchCode, StringComparison.OrdinalIgnoreCase) ||
                    info.Cell(2, 2).GetString().Trim() != attempt.ToString())
                {
                    Err(0, "File", $"This is not the marks template for batch {batchCode}, attempt {attempt}. Download the template again.");
                    return res;
                }
                var ws = wb.Worksheets.FirstOrDefault(w => Norm(w.Name) == "marks");
                if (ws == null) { Err(0, "File", "The 'Marks' sheet is missing."); return res; }

                var col = new Dictionary<string, int>();
                foreach (var c in ws.Row(1).CellsUsed()) col[Norm(c.GetString())] = c.Address.ColumnNumber;
                var missing = Headers.Where(h => !col.ContainsKey(Norm(h))).ToList();
                if (missing.Count > 0) { Err(1, "Header", "Missing columns: " + string.Join(", ", missing)); return res; }

                var want = expected.ToDictionary(e => e.id, e => e.name, StringComparer.OrdinalIgnoreCase);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var last = ws.LastRowUsed()?.RowNumber() ?? 1;

                for (int r = 2; r <= last; r++)
                {
                    string S(string h) => ws.Cell(r, col[Norm(h)]).GetString().Trim();
                    if (Headers.All(h => string.IsNullOrWhiteSpace(S(h)))) continue;

                    var key = S("Candidate ID");
                    if (key.Length == 0) { Err(r, "Candidate ID", "Candidate ID is required."); continue; }
                    if (!want.ContainsKey(key)) { Err(r, "Candidate ID", $"{key} is not expected for this attempt."); continue; }
                    if (!seen.Add(key)) { Err(r, "Candidate ID", $"{key} appears more than once."); continue; }

                    var row = new AssessmentMarkRow { Row = r, CandidateKey = key };
                    int before = res.Errors.Count;

                    // date
                    var dc = ws.Cell(r, col[Norm("Assessment Date")]);
                    DateTime d; bool dOk;
                    if (dc.DataType == XLDataType.DateTime) { d = dc.GetDateTime().Date; dOk = true; }
                    else dOk = DateTime.TryParseExact(dc.GetString().Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
                    if (!dOk) Err(r, "Assessment Date", "Enter the assessment date as dd/MM/yyyy.");
                    else if (d.Date > DateTime.Today) Err(r, "Assessment Date", "The assessment date cannot be in the future.");
                    else if (d.Date < batchStart.Date) Err(r, "Assessment Date", "The assessment date cannot be before the batch start date.");
                    else row.AssessmentDate = d.Date;

                    // result
                    var result = S("Result");
                    var norm = result.ToLowerInvariant();
                    if (norm is "pass") row.Result = "Pass";
                    else if (norm is "fail") row.Result = "Fail";
                    else if (norm is "absent") row.Result = "Absent";
                    else Err(r, "Result", "Result must be Pass, Fail or Absent.");

                    // marks
                    decimal? Num(string h)
                    {
                        var cell = ws.Cell(r, col[Norm(h)]);
                        var t = cell.GetString().Trim();
                        if (t.Length == 0) return null;
                        decimal v;
                        if (cell.DataType == XLDataType.Number) v = (decimal)cell.GetDouble();
                        else if (!decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out v))
                        { Err(r, h, "Enter a number."); return null; }
                        if (v < 0 || v > MaxMarks) { Err(r, h, $"Marks must be between 0 and {MaxMarks}."); return null; }
                        return Math.Round(v, 2);
                    }
                    int errsBeforeMarks = res.Errors.Count;
                    row.Theory = Num("Theory Marks");
                    row.Practical = Num("Practical Marks");
                    row.Total = Num("Total Marks");

                    if (res.Errors.Count == errsBeforeMarks && row.Result is "Pass" or "Fail")
                    {
                        if (row.Theory == null) Err(r, "Theory Marks", "Theory marks are required for Pass or Fail.");
                        if (row.Practical == null) Err(r, "Practical Marks", "Practical marks are required for Pass or Fail.");
                        if (row.Total == null) Err(r, "Total Marks", "Total marks are required for Pass or Fail.");
                        if (row.Theory != null && row.Practical != null && row.Total != null &&
                            Math.Abs(row.Theory.Value + row.Practical.Value - row.Total.Value) > 0.001m)
                            Err(r, "Total Marks", "Total must equal Theory + Practical.");

                        var calc = AssessmentResultRules.Calculate(row.Theory, row.Practical, row.Total);
                        if (calc != null && calc != row.Result)
                            Err(r, "Result", $"The marks give a result of {calc}.");
                    }
                    else if (row.Result == "Absent" &&
                             (row.Theory != null || row.Practical != null || row.Total != null))
                        Err(r, "Result", "Leave the marks blank for an Absent candidate.");

                    row.Remarks = string.IsNullOrWhiteSpace(S("Remarks")) ? null : S("Remarks");
                    if (row.Remarks?.Length > 500) Err(r, "Remarks", "Maximum 500 characters.");

                    if (res.Errors.Count == before) res.Rows.Add(row);
                }

                foreach (var (id, _) in expected)
                    if (!seen.Contains(id)) Err(0, "Candidate ID", $"Candidate {id} is missing from the file.");
                if (res.Rows.Count == 0 && res.Errors.Count == 0) Err(0, "File", "The file has no rows.");
            }
            return res;
        }
    }
}
