using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.ViewModel;
using System.Text.RegularExpressions;

namespace TSSC.Unified.Services
{
    public record WeekInfo(int WeekNo, DateTime Start, DateTime End)
    {
        // A week opens on its first day, so the current unfinished week can be submitted too.
        public bool IsOpen => Start.Date <= DateTime.Today;
    }

    public class WeeklyError
    {
        public int Row { get; set; }
        public string Column { get; set; } = "";
        public string Message { get; set; } = "";
    }

    public class WeeklyAttendanceResult
    {
        public List<WeeklyError> Errors { get; set; } = new();
        public int Total { get; set; }
        public int Present { get; set; }
        // key = Candidate ID (SourceCandidateId) as written in the file
        public Dictionary<string, (int Marked, int Present)> PerCandidate { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);
        public bool Success => Errors.Count == 0;
    }

    public static class WeeklyTrainingHelper
    {
        public const long MaxPhotoBytes = 5 * 1024 * 1024;
        public const long MaxExcelBytes = 10 * 1024 * 1024;
        public const int MaxPhotos = 10;
        public const int MaxVideoLinks = 3;
        public const double EligibilityThreshold = 75; // % attendance for assessment eligibility

        // ---------- weeks ----------
        public static List<WeekInfo> Weeks(DateTime start, DateTime end)
        {
            var list = new List<WeekInfo>();
            var s = start.Date;
            var n = 1;
            while (s <= end.Date)
            {
                var e = s.AddDays(6);
                if (e > end.Date) e = end.Date;
                list.Add(new WeekInfo(n++, s, e));
                s = s.AddDays(7);
            }
            return list;
        }

        // ---------- storage ----------
        public static string Root(string contentRoot) => Path.Combine(contentRoot, "App_Data", "batch-weekly");

        public static async Task<string> SaveAsync(string contentRoot, int batchId, int weekNo, IFormFile file)
        {
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            var rel = Path.Combine(batchId.ToString(), $"week{weekNo}", $"{Guid.NewGuid():N}{ext}");
            var full = Path.Combine(Root(contentRoot), rel);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await using var fs = new FileStream(full, FileMode.CreateNew);
            await file.CopyToAsync(fs);
            return rel.Replace('\\', '/');
        }

        public static string? Resolve(string contentRoot, string? rel)
        {
            if (string.IsNullOrWhiteSpace(rel)) return null;
            var root = Path.GetFullPath(Root(contentRoot));
            var full = Path.GetFullPath(Path.Combine(root, rel));
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(full) ? full : null;
        }

        public static void Delete(string contentRoot, string? rel)
        {
            var full = Resolve(contentRoot, rel);
            if (full != null) { try { File.Delete(full); } catch { } }
        }

        // ---------- file checks ----------
        public static async Task<string?> ValidatePhotoAsync(IFormFile f)
        {
            if (f.Length == 0) return $"{f.FileName}: the file is empty.";
            if (f.Length > MaxPhotoBytes) return $"{f.FileName}: a photo must be 5 MB or smaller.";
            var ext = Path.GetExtension(f.FileName).ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg" or ".png")) return $"{f.FileName}: only JPG or PNG photos are allowed.";

            var h = new byte[4];
            await using (var s = f.OpenReadStream()) _ = await s.ReadAsync(h, 0, 4);
            bool jpg = h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF;
            bool png = h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47;
            return (ext == ".png" ? png : jpg) ? null : $"{f.FileName}: the content is not a real {ext.TrimStart('.').ToUpper()} image.";
        }

        public static async Task<string?> ValidateExcelFileAsync(IFormFile f)
        {
            if (f.Length == 0) return "The attendance file is empty.";
            if (f.Length > MaxExcelBytes) return "The attendance file must be 10 MB or smaller.";
            if (!Path.GetExtension(f.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
                return "Attendance must be an .xlsx file.";
            var h = new byte[2];
            await using (var s = f.OpenReadStream()) _ = await s.ReadAsync(h, 0, 2);
            return (h[0] == 0x50 && h[1] == 0x4B) ? null : "The attendance file is not a valid Excel file.";
        }

        public static (List<string> urls, string? error) ParseLinks(string? text)
        {
            var urls = new List<string>();
            if (string.IsNullOrWhiteSpace(text)) return (urls, null);
            foreach (var line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var u = line.Trim();
                if (u.Length == 0) continue;
                if (u.Length > 500) return (urls, "A video link is too long (500 characters maximum).");
                if (!Uri.TryCreate(u, UriKind.Absolute, out var uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    return (urls, $"'{u}' is not a valid http/https link.");
                urls.Add(u);
            }
            if (urls.Count > MaxVideoLinks) return (urls, $"A maximum of {MaxVideoLinks} video links is allowed per week.");
            return (urls, null);
        }

        // ---------- attendance template ----------
        public static byte[] GenerateTemplate(string batchCode, WeekInfo week,
            List<(string id, string name)> candidates)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Attendance");
            ws.Cell(1, 1).Value = "Candidate ID";
            ws.Cell(1, 2).Value = "Candidate Name";

            var dates = new List<DateTime>();
            for (var d = week.Start.Date; d <= week.End.Date; d = d.AddDays(1)) dates.Add(d);

            for (int i = 0; i < dates.Count; i++)
            {
                var c = ws.Cell(1, 3 + i);
                c.SetValue(dates[i].ToString("dd-MM-yyyy"));
                c.Style.NumberFormat.Format = "@";
            }
            ws.Range(1, 1, 1, 2 + dates.Count).Style.Font.Bold = true;
            ws.Range(1, 1, 1, 2 + dates.Count).Style.Fill.BackgroundColor = XLColor.LightBlue;

            int r = 2;
            foreach (var (id, name) in candidates)
            {
                ws.Cell(r, 1).SetValue(id);
                ws.Cell(r, 2).SetValue(name);
                r++;
            }
            if (candidates.Count > 0)
            {
                var rng = ws.Range(2, 3, 1 + candidates.Count, 2 + dates.Count);
                rng.CreateDataValidation().List("\"Present,Absent,Leave\"");
            }
            ws.SheetView.FreezeRows(1);
            ws.SheetView.FreezeColumns(2);
            ws.Columns().AdjustToContents();

            var info = wb.Worksheets.Add("Info");
            info.Cell(1, 1).Value = "Batch ID"; info.Cell(1, 2).SetValue(batchCode);
            info.Cell(2, 1).Value = "Week"; info.Cell(2, 2).Value = week.WeekNo;
            info.Cell(3, 1).Value = "Dates";
            info.Cell(3, 2).Value = $"{week.Start:dd-MM-yyyy} to {week.End:dd-MM-yyyy}";
            info.Cell(5, 1).Value = "Fill Present / Absent / Leave for each candidate and each training day.";
            info.Cell(6, 1).Value = "Leave a whole date column blank if there was no training that day.";
            info.Cell(7, 1).Value = "Do not change the Batch ID, week, candidate IDs or date headers.";
            info.Column(1).Width = 18; info.Column(2).Width = 30;

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        // ---------- attendance validation ----------
        private static string Norm(string? s) => Regex.Replace(s ?? "", @"\s+", "").ToLowerInvariant();

        public static WeeklyAttendanceResult ParseAttendance(Stream stream, string batchCode, WeekInfo week,
            List<(string id, string name)> candidates)
        {
            var res = new WeeklyAttendanceResult();
            void Err(int row, string col, string msg) => res.Errors.Add(new WeeklyError { Row = row, Column = col, Message = msg });

            XLWorkbook wb;
            try { wb = new XLWorkbook(stream); }
            catch { Err(0, "File", "The file is not a valid Excel file."); return res; }

            using (wb)
            {
                var info = wb.Worksheets.FirstOrDefault(w => Norm(w.Name) == "info");
                if (info == null ||
                    !string.Equals(info.Cell(2, 2).GetString().Trim(), week.WeekNo.ToString()) ||
                    !string.Equals(info.Cell(1, 2).GetString().Trim(), batchCode, StringComparison.OrdinalIgnoreCase))
                {
                    Err(0, "File", $"This is not the attendance template for batch {batchCode}, week {week.WeekNo}. Download the template for this week.");
                    return res;
                }

                var ws = wb.Worksheets.FirstOrDefault(w => Norm(w.Name) == "attendance");
                if (ws == null) { Err(0, "File", "The 'Attendance' sheet is missing."); return res; }

                // headers
                int idCol = 0;
                var dateCols = new Dictionary<int, DateTime>();
                foreach (var c in ws.Row(1).CellsUsed())
                {
                    var text = c.GetString().Trim();
                    if (Norm(text) == "candidateid") { idCol = c.Address.ColumnNumber; continue; }
                    DateTime d;
                    if (c.DataType == XLDataType.DateTime) d = c.GetDateTime().Date;
                    else if (!DateTime.TryParseExact(text, "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                    dateCols[c.Address.ColumnNumber] = d.Date;
                }
                if (idCol == 0) { Err(1, "Candidate ID", "The 'Candidate ID' column is missing."); return res; }

                var expected = new List<DateTime>();
                for (var d = week.Start.Date; d <= week.End.Date; d = d.AddDays(1)) expected.Add(d);
                var found = dateCols.Values.OrderBy(x => x).ToList();
                if (!found.SequenceEqual(expected))
                {
                    Err(1, "Dates", $"The date columns must be exactly {week.Start:dd-MM-yyyy} to {week.End:dd-MM-yyyy}. Download the template for this week.");
                    return res;
                }

                // rows
                var want = candidates.ToDictionary(c => c.id, c => c.name, StringComparer.OrdinalIgnoreCase);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var per = new Dictionary<string, (int Marked, int Present)>(StringComparer.OrdinalIgnoreCase);
                var marks = new Dictionary<int, List<(int row, string status)>>();
                foreach (var col in dateCols.Keys) marks[col] = new();

                var last = ws.LastRowUsed()?.RowNumber() ?? 1;
                for (int r = 2; r <= last; r++)
                {
                    var id = ws.Cell(r, idCol).GetString().Trim();
                    var anyMark = dateCols.Keys.Any(c => !string.IsNullOrWhiteSpace(ws.Cell(r, c).GetString()));
                    if (id.Length == 0 && !anyMark) continue;
                    if (id.Length == 0) { Err(r, "Candidate ID", "Candidate ID is required."); continue; }
                    if (!want.ContainsKey(id)) { Err(r, "Candidate ID", $"{id} is not a candidate of this batch."); continue; }
                    if (!seen.Add(id)) { Err(r, "Candidate ID", $"{id} appears more than once."); continue; }

                    foreach (var col in dateCols.Keys)
                    {
                        var v = ws.Cell(r, col).GetString().Trim();
                        if (v.Length == 0) continue;
                        var norm = v.ToLowerInvariant();
                        if (norm is "present" or "absent" or "leave")
                        {
                            marks[col].Add((r, norm));
                            per.TryGetValue(id, out var pc);
                            per[id] = (pc.Marked + 1, pc.Present + (norm == "present" ? 1 : 0));
                        }
                        else Err(r, dateCols[col].ToString("dd-MM-yyyy"), "Use Present, Absent or Leave.");
                    }
                }

                foreach (var (id, _) in candidates)
                    if (!seen.Contains(id)) Err(0, "Candidate ID", $"Candidate {id} is missing from the file.");

                // a date column is either fully blank (no training) or fully marked
                int markedDates = 0;
                foreach (var (col, list) in marks)
                {
                    if (list.Count == 0) continue;
                    markedDates++;
                    if (list.Count != candidates.Count && res.Errors.Count == 0)
                        Err(0, dateCols[col].ToString("dd-MM-yyyy"),
                            "Mark every candidate for this date, or leave the whole date blank if there was no training.");
                }
                if (markedDates == 0 && res.Errors.Count == 0)
                    Err(0, "File", "No attendance is marked. Mark at least one training day.");

                if (res.Errors.Count == 0)
                {
                    res.Total = marks.Values.Sum(l => l.Count);
                    res.Present = marks.Values.Sum(l => l.Count(x => x.status == "present"));
                    res.PerCandidate = per;
                }
            }
            return res;
        }

        // ---------- eligibility (attendance % per candidate across all weeks) ----------
        public static async Task<List<WeeklyEligibilityRowVM>> LoadEligibilityAsync(AppdbContext db, int batchId)
        {
            var marks = await db.BatchWeeklyCandidateAttendance.AsNoTracking()
                .Where(m => m.Submission!.BatchRecordId == batchId)
                .GroupBy(m => m.CandidateId)
                .Select(g => new { CandidateId = g.Key, Marked = g.Sum(x => x.MarkedDays), Present = g.Sum(x => x.PresentDays) })
                .ToListAsync();

            var cands = await db.BatchCandidates.AsNoTracking()
                .Where(x => x.BatchRecordId == batchId)
                .OrderBy(x => x.SourceCandidateId)
                .Select(x => new { x.CandidateId, x.SourceCandidateId, x.Candidate!.CandidateName })
                .ToListAsync();

            return cands.Select(c =>
            {
                var m = marks.FirstOrDefault(x => x.CandidateId == c.CandidateId);
                return new WeeklyEligibilityRowVM
                {
                    CandidateId = c.CandidateId,
                    SourceCandidateId = c.SourceCandidateId ?? "",
                    CandidateName = c.CandidateName,
                    MarkedDays = m?.Marked ?? 0,
                    PresentDays = m?.Present ?? 0
                };
            }).ToList();
        }
    }
}
