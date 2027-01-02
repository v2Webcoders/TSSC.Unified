using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QUIZAPP;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // Government projects, step 2: bulk batch upload (Format_Batch_1.xlsx). Check first, then import.
    [Area("HRMS")]
    [Authorize(Roles = "GovProjectsTeam,PIATeam,PIAHead,Admin")]
    public class GovBatchUploadController : Controller
    {
        private readonly AppdbContext _db;
        public GovBatchUploadController(AppdbContext db) { _db = db; }

        private static readonly int[] GovTypes = { 3, 4, 5 };
        private bool CanUpload => User.IsInRole("GovProjectsTeam") || User.IsInRole("Admin");
        private const int MaxRows = 2000;
        private const string DefaultBatchStatus = "Approved";   // CHANGE if your Government batches use another starting status

        // header (normalised) -> meaning
        private static readonly string[] Headers =
        {
            "S.No","Tracker Source","Scheme(PMKVY/NON-PMKVY)","Scheme/Program/Model","Sub Scheme","Batch ID","Job Role - (QP Code)","Batch Type",
            "Batch Size","Batch Start Date","Batch End Date","TP Name","TC Name","State","Enrolled Candidates","Assessment Agency Name (AA ID)",
            "TP Spoc Name","TP Spoc Email Id","TP Spoc Mobile No","Aligned Status Yes/No","Batch Received Date","Assigned Date","Rate","Amount",
            "Manager","Current status","Assessment Status Yes/No","Actual Assessment Date"
        };
        private static string Norm(string? s) => Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]", "");

        // ================= index =================
        [HttpGet]
        public async Task<IActionResult> Index(int? projectId)
        {
            var ready = await (from s in _db.GovProjectSetups.AsNoTracking()
                               join p in _db.AdminProjects.AsNoTracking() on s.ProjectId equals p.ProjectId
                               where s.Status == "Ready" && p.IsActive && GovTypes.Contains(p.ProjectTypeId)
                               orderby p.ProjectName
                               select new { p.ProjectId, p.ProjectName, s.Mode }).ToListAsync();

            var vm = new GovBatchUploadIndexVM
            {
                CanUpload = CanUpload,
                Projects = ready.Select(r => new SelectListItem { Value = r.ProjectId.ToString(), Text = r.ProjectName, Selected = r.ProjectId == projectId }).ToList()
            };
            var sel = ready.FirstOrDefault(r => r.ProjectId == projectId);
            if (sel != null)
            {
                vm.ProjectId = sel.ProjectId; vm.ProjectName = sel.ProjectName; vm.Mode = sel.Mode;
                vm.Batches = await QueryAsync(@"SELECT b.BatchId, b.TrackerSource, b.GovernmentSchemeType, b.SchemeProgramModel, b.SubScheme, j.QPCode, j.JobRoleTitle,
                        b.GovernmentBatchType, b.BatchSize, b.StartDate, b.EndDate, b.ExternalTPName, b.ExternalTCName, b.State, b.EnrolledCandidates,
                        b.AssessmentAgencyName, b.AssessmentAgencyId, b.TPSpocName, b.TPSpocEmail, b.TPSpocMobile, b.IsAligned, b.BatchReceivedDate, b.AssignedDate,
                        b.Rate, b.Amount, b.Manager, b.CurrentStatus, b.IsAssessmentCompleted, b.ActualAssessmentDate, b.Status
                    FROM dbo.Batches b LEFT JOIN dbo.JobRoles j ON j.Id = b.JobRoleId
                    WHERE b.ProjectId = @p AND b.TemplateType = 'Government' ORDER BY b.Id DESC",
                    r =>
                    {
                        string? S(int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i));
                        int? I(int i) => r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i));
                        DateTime? D(int i) => r.IsDBNull(i) ? null : Convert.ToDateTime(r.GetValue(i));
                        decimal? M(int i) => r.IsDBNull(i) ? null : Convert.ToDecimal(r.GetValue(i));
                        bool? B(int i) => r.IsDBNull(i) ? null : Convert.ToBoolean(r.GetValue(i));
                        return new GovExistingBatchVM
                        {
                            BatchId = S(0) ?? "",
                            TrackerSource = S(1),
                            SchemeType = S(2),
                            SchemeProgramModel = S(3),
                            SubScheme = S(4),
                            QpCode = S(5),
                            JobRole = S(6),
                            BatchType = S(7),
                            BatchSize = I(8),
                            StartDate = D(9) ?? DateTime.MinValue,
                            EndDate = D(10) ?? DateTime.MinValue,
                            TP = S(11),
                            TC = S(12),
                            State = S(13),
                            Enrolled = I(14),
                            AAName = S(15),
                            AAId = S(16),
                            SpocName = S(17),
                            SpocEmail = S(18),
                            SpocMobile = S(19),
                            Aligned = B(20),
                            ReceivedDate = D(21),
                            AssignedDate = D(22),
                            Rate = M(23),
                            Amount = M(24),
                            Manager = S(25),
                            CurrentStatus = S(26),
                            AssessmentDone = B(27),
                            ActualAssessmentDate = D(28),
                            Status = S(29)
                        };
                    }, ("@p", sel.ProjectId));
                vm.BatchCount = vm.Batches.Count;
                vm.EnrolledTotal = vm.Batches.Sum(b => b.Enrolled ?? 0);
            }
            return View(vm);
        }

        // ================= template =================
        [HttpGet]
        public IActionResult Template()
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Batches");
            for (int i = 0; i < Headers.Length; i++)
            {
                var c = ws.Cell(1, i + 1); c.Value = Headers[i];
                c.Style.Font.Bold = true; c.Style.Fill.BackgroundColor = XLColor.FromHtml("#F4E3D3"); c.Style.Alignment.WrapText = true;
            }
            var sample = new object[] { 1, "New batch", "Non PMKVY", "NON-PMKVY feeBased", "HPKVN - Himachal Pradesh Skill Development Project", "2335648",
                "5G Network Installation Technician - (TSSC/SAMPLE/003)", "Regular", 30, "27/07/2023", "11/10/2023", "Telecom Sector Skill Council",
                "TSSC Skill Centre,Bilaspur", "HIMACHAL PRADESH", 30, "MSAG SKILL INDIA LLP. - AA_100441", "Chetan Thakur", "chetan.thakur@tsscindia.com",
                "9560030632", "Yes", "22/12/2023", "25/10/2023", 1000, 30000, "RK Sharma", "", "Yes", "03/11/2023" };
            for (int i = 0; i < sample.Length; i++) ws.Cell(2, i + 1).Value = sample[i]?.ToString();
            ws.Row(1).Height = 32; ws.Columns().AdjustToContents(); ws.SheetView.FreezeRows(1);

            var info = wb.Worksheets.Add("Instructions");
            var lines = new[]
            {
                "Delete the sample row (row 2) before uploading. Keep the header row as it is; column order does not matter.",
                "Required: Batch ID, Job Role - (QP Code), Batch Start Date, Batch End Date, TP Name, TC Name, State, Enrolled Candidates.",
                "Batch ID is the ID from the Government portal. It must be unique in this portal.",
                "Job Role must contain the QP code in brackets, for example (TSSC/SAMPLE/003). The job role must be in this project's target allocation.",
                "Dates: dd/MM/yyyy, yyyy-MM-dd or 'Dec 22, 2023'. Aligned and Assessment Status: Yes / No / NA.",
                "Assessment Agency: 'Name - AA ID', for example MSAG SKILL INDIA LLP. - AA_100441.",
                "Amount is Rate x Enrolled Candidates; leave it blank to calculate it. Maximum " + MaxRows + " rows per file."
            };
            for (int i = 0; i < lines.Length; i++) info.Cell(i + 1, 1).Value = lines[i];
            info.Column(1).Width = 140;

            using var ms = new MemoryStream(); wb.SaveAs(ms);
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Government_Batch_Upload_Template.xlsx");
        }

        // ================= upload + validate =================
        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(10 * 1024 * 1024)]
        public async Task<IActionResult> Upload(int projectId, IFormFile? file)
        {
            if (!CanUpload) return Forbid();
            var project = await ReadyProjectAsync(projectId);
            if (project == null) { TempData["ErrorMessage"] = "Select a Government project whose setup is marked ready."; return RedirectToAction(nameof(Index)); }

            if (file == null || file.Length == 0 || !file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || file.Length > 5 * 1024 * 1024)
            { TempData["ErrorMessage"] = "Upload an .xlsx file of up to 5 MB."; return RedirectToAction(nameof(Index), new { projectId }); }

            var vm = new GovUploadPreviewVM { ProjectId = projectId, ProjectName = project.Value.Name, FileName = Path.GetFileName(file.FileName) };

            // masters
            var roles = await QueryAsync("SELECT Id, QPCode, JobRoleTitle FROM dbo.JobRoles WHERE IsActive = 1",
                r => (Id: r.GetInt32(0), Code: r.GetString(1), Title: r.GetString(2)));
            var roleByCode = new Dictionary<string, (int Id, string Title)>();
            foreach (var r in roles) { var k = r.Code.Trim().ToUpperInvariant(); if (!roleByCode.ContainsKey(k)) roleByCode[k] = (r.Id, r.Title); }
            var targets = await _db.GovProjectTargets.AsNoTracking().Where(t => t.ProjectId == projectId)
                .GroupBy(t => t.JobRoleId).Select(g => new { g.Key, Sum = g.Sum(x => x.Target) }).ToDictionaryAsync(x => x.Key, x => x.Sum);
            var existingIds = (await QueryAsync("SELECT BatchId FROM dbo.Batches", r => r.GetString(0))).Select(x => x.Trim().ToUpperInvariant()).ToHashSet();
            var existingEnrolled = (await QueryAsync(
                "SELECT JobRoleId, SUM(ISNULL(EnrolledCandidates,0)) FROM dbo.Batches WHERE ProjectId=@p AND TemplateType='Government' AND JobRoleId IS NOT NULL GROUP BY JobRoleId",
                r => (Role: r.GetInt32(0), Sum: Convert.ToInt32(r.GetValue(1))), ("@p", projectId))).ToDictionary(x => x.Role, x => x.Sum);

            // read workbook
            try
            {
                using var stream = file.OpenReadStream();
                using var wb = new XLWorkbook(stream);
                var ws = wb.Worksheets.FirstOrDefault(w => Norm(w.Name) == "batches") ?? wb.Worksheets.First();
                var last = ws.LastRowUsed()?.RowNumber() ?? 0;
                if (last < 2) { vm.FileErrors.Add("The sheet has no data rows."); return Preview(vm); }
                if (last - 1 > MaxRows) { vm.FileErrors.Add($"The sheet has {last - 1} rows; the maximum is {MaxRows} per file."); return Preview(vm); }

                var col = new Dictionary<string, int>();
                foreach (var c in ws.Row(1).CellsUsed()) { var k = Norm(c.GetString()); if (k != "" && !col.ContainsKey(k)) col[k] = c.Address.ColumnNumber; }
                var required = new (string Key, string Label)[] {
                    ("batchid","Batch ID"),("jobroleqpcode","Job Role - (QP Code)"),("batchstartdate","Batch Start Date"),("batchenddate","Batch End Date"),
                    ("tpname","TP Name"),("tcname","TC Name"),("state","State"),("enrolledcandidates","Enrolled Candidates") };
                foreach (var rq in required) if (!col.ContainsKey(rq.Key)) vm.FileErrors.Add($"Column '{rq.Label}' is missing in the header row.");
                if (vm.FileErrors.Count > 0) return Preview(vm);

                string Txt(IXLRow row, string key) => col.TryGetValue(key, out var c) ? row.Cell(c).GetString().Trim() : "";
                DateTime? Dt(IXLRow row, string key, GovBatchRowVM r, string label, bool req)
                {
                    if (!col.TryGetValue(key, out var c)) return null;
                    var cell = row.Cell(c);
                    if (cell.IsEmpty()) { if (req) r.Errors.Add($"{label} is required."); return null; }
                    if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime().Date;
                    var t = cell.GetString().Trim();
                    if (DateTime.TryParseExact(t, new[] { "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy-MM-dd", "MMM d, yyyy", "MMM dd, yyyy", "d MMM yyyy", "dd MMM yyyy", "MMMM d, yyyy" },
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d.Date;
                    r.Errors.Add($"{label} '{t}' is not a valid date (use dd/MM/yyyy)."); return null;
                }
                int? Int(IXLRow row, string key, GovBatchRowVM r, string label, bool req)
                {
                    var t = Txt(row, key);
                    if (t == "" || t.Equals("NA", StringComparison.OrdinalIgnoreCase) || t == "-") { if (req) r.Errors.Add($"{label} is required."); return null; }
                    if (decimal.TryParse(t, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) && v == Math.Floor(v) && v >= 0 && v < int.MaxValue) return (int)v;
                    r.Errors.Add($"{label} '{t}' is not a whole number."); return null;
                }
                decimal? Dec(IXLRow row, string key, GovBatchRowVM r, string label)
                {
                    var t = Txt(row, key).Replace(",", "");
                    if (t == "" || t.Equals("NA", StringComparison.OrdinalIgnoreCase)) return null;
                    if (decimal.TryParse(t, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) && v >= 0) return v;
                    r.Errors.Add($"{label} '{t}' is not a valid amount."); return null;
                }
                bool? YesNo(string t, GovBatchRowVM r, string label)
                {
                    if (t == "" || t.Equals("NA", StringComparison.OrdinalIgnoreCase)) return null;
                    if (t.Equals("yes", StringComparison.OrdinalIgnoreCase) || t.Equals("y", StringComparison.OrdinalIgnoreCase)) return true;
                    if (t.Equals("no", StringComparison.OrdinalIgnoreCase) || t.Equals("n", StringComparison.OrdinalIgnoreCase)) return false;
                    r.Warnings.Add($"{label} '{t}' is not Yes/No; ignored."); return null;
                }

                var seen = new HashSet<string>();
                for (int rn = 2; rn <= last; rn++)
                {
                    var row = ws.Row(rn);
                    if (row.IsEmpty() || row.CellsUsed().All(c => string.IsNullOrWhiteSpace(c.GetString()))) continue;

                    var r = new GovBatchRowVM { RowNo = rn };
                    r.TrackerSource = Txt(row, "trackersource"); r.SchemeType = Txt(row, "schemepmkvynonpmkvy");
                    r.SchemeProgramModel = Txt(row, "schemeprogrammodel"); r.SubScheme = Txt(row, "subscheme");
                    r.BatchId = Txt(row, "batchid"); r.JobRoleText = Txt(row, "jobroleqpcode"); r.BatchType = Txt(row, "batchtype");
                    r.TPName = Txt(row, "tpname"); r.TCName = Txt(row, "tcname"); r.State = Txt(row, "state");
                    r.SpocName = Txt(row, "tpspocname"); r.SpocEmail = Txt(row, "tpspocemailid"); r.SpocMobile = Txt(row, "tpspocmobileno");
                    r.Manager = Txt(row, "manager"); r.CurrentStatus = Txt(row, "currentstatus");

                    // batch id
                    if (string.IsNullOrWhiteSpace(r.BatchId)) r.Errors.Add("Batch ID is required.");
                    else
                    {
                        if (r.BatchId.Length > 50) r.Errors.Add("Batch ID is longer than 50 characters.");
                        var key = r.BatchId.ToUpperInvariant();
                        if (existingIds.Contains(key)) r.Errors.Add($"Batch ID {r.BatchId} already exists in the portal.");
                        else if (!seen.Add(key)) r.Errors.Add($"Batch ID {r.BatchId} appears more than once in this file.");
                    }

                    // job role by QP code, must be in the project's target split
                    var m = Regex.Match(r.JobRoleText ?? "", @"\(([A-Za-z0-9]{2,10}(?:/[A-Za-z0-9\-]+)+)\)");
                    if (!m.Success) m = Regex.Match(r.JobRoleText ?? "", @"([A-Za-z]{2,10}(?:/[A-Za-z0-9\-]+)+)");
                    if (!m.Success) r.Errors.Add("Job Role has no QP code in brackets, for example (TSSC/SAMPLE/003).");
                    else
                    {
                        r.QpCode = m.Groups[1].Value.Trim().ToUpperInvariant();
                        var baseCode = Regex.Replace(r.QpCode, @"-SI\d+$", "");
                        if (roleByCode.TryGetValue(r.QpCode, out var jr) || roleByCode.TryGetValue(baseCode, out jr))
                        {
                            r.JobRoleId = jr.Id; r.JobRoleTitle = jr.Title;
                            if (!targets.ContainsKey(jr.Id)) r.Errors.Add($"Job role {r.QpCode} is not in this project's target allocation.");
                        }
                        else r.Errors.Add($"QP code {r.QpCode} was not found in the job roles master.");
                    }

                    r.StartDate = Dt(row, "batchstartdate", r, "Batch Start Date", true);
                    r.EndDate = Dt(row, "batchenddate", r, "Batch End Date", true);
                    if (r.StartDate.HasValue && r.EndDate.HasValue && r.EndDate < r.StartDate) r.Errors.Add("Batch End Date is before the Batch Start Date.");
                    if (r.StartDate.HasValue && r.EndDate.HasValue && (r.StartDate < project.Value.Start || r.EndDate > project.Value.End))
                        r.Warnings.Add($"Batch dates fall outside the project dates ({project.Value.Start:dd/MM/yyyy} - {project.Value.End:dd/MM/yyyy}).");

                    r.BatchSize = Int(row, "batchsize", r, "Batch Size", false);
                    r.Enrolled = Int(row, "enrolledcandidates", r, "Enrolled Candidates", true);
                    if (r.Enrolled.HasValue && r.Enrolled == 0) r.Errors.Add("Enrolled Candidates must be above 0.");
                    if (r.BatchSize.HasValue && r.Enrolled.HasValue && r.Enrolled > r.BatchSize) r.Errors.Add($"Enrolled Candidates ({r.Enrolled}) is above the Batch Size ({r.BatchSize}).");

                    foreach (var (v, label, max) in new[] { (r.TPName, "TP Name", 200), (r.TCName, "TC Name", 200), (r.State, "State", 100) })
                    {
                        if (string.IsNullOrWhiteSpace(v)) r.Errors.Add($"{label} is required.");
                        else if (v!.Length > max) r.Errors.Add($"{label} is longer than {max} characters.");
                    }

                    // assessment agency "Name - AA_100441"
                    var aa = Txt(row, "assessmentagencynameaaid");
                    if (aa != "")
                    {
                        var ix = aa.LastIndexOf(" - ", StringComparison.Ordinal);
                        if (ix > 0) { r.AAName = aa[..ix].Trim(); r.AAId = aa[(ix + 3)..].Trim(); } else r.AAName = aa;
                        if ((r.AAName?.Length ?? 0) > 200 || (r.AAId?.Length ?? 0) > 100) r.Errors.Add("Assessment Agency text is too long.");
                    }

                    if (!string.IsNullOrWhiteSpace(r.SpocEmail) && !Regex.IsMatch(r.SpocEmail, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) r.Warnings.Add("TP SPOC email looks invalid.");
                    if (!string.IsNullOrWhiteSpace(r.SpocMobile) && !Regex.IsMatch(r.SpocMobile, @"^\d{10}$")) r.Warnings.Add("TP SPOC mobile is not a 10-digit number.");
                    if ((r.SpocName?.Length ?? 0) > 200 || (r.SpocEmail?.Length ?? 0) > 200 || (r.SpocMobile?.Length ?? 0) > 20) r.Errors.Add("A TP SPOC value is too long.");
                    foreach (var (v, label, max) in new[] { (r.TrackerSource, "Tracker Source", 200), (r.SchemeProgramModel, "Scheme/Program/Model", 200), (r.SubScheme, "Sub Scheme", 200),
                                                              (r.BatchType, "Batch Type", 100), (r.Manager, "Manager", 200), (r.CurrentStatus, "Current status", 100), (r.SchemeType, "Scheme", 30) })
                        if ((v?.Length ?? 0) > max) r.Errors.Add($"{label} is longer than {max} characters.");

                    r.Aligned = YesNo(Txt(row, "alignedstatusyesno"), r, "Aligned Status");
                    r.AssessmentDone = YesNo(Txt(row, "assessmentstatusyesno"), r, "Assessment Status");
                    r.ReceivedDate = Dt(row, "batchreceiveddate", r, "Batch Received Date", false);
                    r.AssignedDate = Dt(row, "assigneddate", r, "Assigned Date", false);
                    r.ActualAssessmentDate = Dt(row, "actualassessmentdate", r, "Actual Assessment Date", false);
                    if (r.AssessmentDone == true && !r.ActualAssessmentDate.HasValue) r.Warnings.Add("Assessment is marked Yes but there is no Actual Assessment Date.");

                    r.Rate = Dec(row, "rate", r, "Rate"); r.Amount = Dec(row, "amount", r, "Amount");
                    if (r.Rate.HasValue && r.Enrolled.HasValue)
                    {
                        var calc = r.Rate.Value * r.Enrolled.Value;
                        if (!r.Amount.HasValue) r.Amount = calc;
                        else if (r.Amount != calc) r.Warnings.Add($"Amount {r.Amount:N0} differs from Rate x Enrolled ({calc:N0}).");
                    }
                    vm.Rows.Add(r);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                vm.FileErrors.Add("The file could not be read as an Excel workbook. Use the downloaded template. (" + ex.Message + ")");
                return Preview(vm);
            }

            // target check per job role (valid rows only)
            var titles = roles.ToDictionary(x => x.Id, x => x.Title);
            foreach (var g in vm.Rows.Where(x => x.IsValid && x.JobRoleId.HasValue).GroupBy(x => x.JobRoleId!.Value))
            {
                var chk = new GovRoleCheckVM
                {
                    JobRole = titles.TryGetValue(g.Key, out var tt) ? tt : g.Key.ToString(),
                    Target = targets.TryGetValue(g.Key, out var tg) ? tg : 0,
                    Existing = existingEnrolled.TryGetValue(g.Key, out var ex2) ? ex2 : 0,
                    InFile = g.Sum(x => x.Enrolled ?? 0)
                };
                vm.RoleChecks.Add(chk);
                if (chk.Over) foreach (var rr in g) rr.Warnings.Add($"Job role total ({chk.After:N0}) goes above its target ({chk.Target:N0}).");
            }
            return Preview(vm);
        }

        // keeps the result on the server (temp file) so Confirm does not trust the browser
        private IActionResult Preview(GovUploadPreviewVM vm)
        {
            vm.Token = Guid.NewGuid().ToString("N");
            var payload = JsonSerializer.Serialize(new Stored { UserId = UserId, Vm = vm });
            System.IO.File.WriteAllText(TempFile(vm.Token), payload);
            return View("Preview", vm);
        }

        private class Stored { public string? UserId { get; set; } public GovUploadPreviewVM Vm { get; set; } = new(); }
        private static string TempFile(string token) => Path.Combine(Path.GetTempPath(), "govbatch_" + token + ".json");
        private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);
        private Stored? Load(string? token)
        {
            if (string.IsNullOrEmpty(token) || !Regex.IsMatch(token, "^[0-9a-f]{32}$")) return null;
            var f = TempFile(token);
            if (!System.IO.File.Exists(f)) return null;
            var s = JsonSerializer.Deserialize<Stored>(System.IO.File.ReadAllText(f));
            return s != null && s.UserId == UserId ? s : null;
        }

        // ================= error report =================
        [HttpGet]
        public IActionResult ErrorReport(string token)
        {
            var s = Load(token); if (s == null) return NotFound();
            using var wb = new XLWorkbook(); var ws = wb.Worksheets.Add("Errors");
            string[] h = { "Excel row", "Batch ID", "Errors", "Warnings" };
            for (int i = 0; i < h.Length; i++) { ws.Cell(1, i + 1).Value = h[i]; ws.Cell(1, i + 1).Style.Font.Bold = true; }
            int n = 2;
            foreach (var e in s.Vm.FileErrors) { ws.Cell(n, 3).Value = e; n++; }
            foreach (var r in s.Vm.Rows.Where(x => x.Errors.Count > 0 || x.Warnings.Count > 0))
            { ws.Cell(n, 1).Value = r.RowNo; ws.Cell(n, 2).Value = r.BatchId; ws.Cell(n, 3).Value = string.Join("; ", r.Errors); ws.Cell(n, 4).Value = string.Join("; ", r.Warnings); n++; }
            ws.Columns().AdjustToContents(); ws.Column(3).Width = 70; ws.Column(4).Width = 70; ws.Column(3).Style.Alignment.WrapText = true; ws.Column(4).Style.Alignment.WrapText = true;
            using var ms = new MemoryStream(); wb.SaveAs(ms);
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Government_Batch_Upload_Errors.xlsx");
        }

        // ================= confirm / import =================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Confirm(string token)
        {
            if (!CanUpload) return Forbid();
            var s = Load(token);
            if (s == null) { TempData["ErrorMessage"] = "The upload has expired. Upload the file again."; return RedirectToAction(nameof(Index)); }
            var vm = s.Vm;
            if (!vm.CanImport) { TempData["ErrorMessage"] = "The file still has errors. Fix them and upload again."; return RedirectToAction(nameof(Index), new { projectId = vm.ProjectId }); }
            if (await ReadyProjectAsync(vm.ProjectId) == null) { TempData["ErrorMessage"] = "The project is no longer ready."; return RedirectToAction(nameof(Index)); }

            // re-check duplicates (someone may have uploaded in the meantime)
            var existing = (await QueryAsync("SELECT BatchId FROM dbo.Batches", r => r.GetString(0))).Select(x => x.Trim().ToUpperInvariant()).ToHashSet();
            var dup = vm.Rows.FirstOrDefault(r => existing.Contains(r.BatchId!.Trim().ToUpperInvariant()));
            if (dup != null) { TempData["ErrorMessage"] = $"Batch ID {dup.BatchId} was added by someone else in the meantime. Upload the file again."; return RedirectToAction(nameof(Index), new { projectId = vm.ProjectId }); }

            const string sql = @"INSERT INTO dbo.Batches
                (BatchId, TemplateType, StartDate, EndDate, ProjectId, JobRoleId, ExternalJobRoleName, ExternalTPName, ExternalTCName, TrackerSource, GovernmentSchemeType,
                 SchemeProgramModel, SubScheme, GovernmentBatchType, BatchSize, State, EnrolledCandidates, AssessmentAgencyName, AssessmentAgencyId,
                 TPSpocName, TPSpocEmail, TPSpocMobile, IsAligned, BatchReceivedDate, AssignedDate, Rate, Amount, Manager, CurrentStatus,
                 IsAssessmentCompleted, ActualAssessmentDate, Status, CreatedOn, CreatedByUserId)
                VALUES
                (@BatchId, 'Government', @Start, @End, @Project, @Role, @RoleText, @TP, @TC, @Tracker, @SchemeType,
                 @Model, @Sub, @BType, @Size, @State, @Enrolled, @AAName, @AAId,
                 @SpocName, @SpocEmail, @SpocMobile, @Aligned, @Received, @Assigned, @Rate, @Amount, @Manager, @Cur,
                 @Done, @ActualDate, @Status, SYSUTCDATETIME(), @By)";

            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                foreach (var r in vm.Rows)
                {
                    await ExecAsync(sql,
                        ("@BatchId", r.BatchId!.Trim()), ("@Start", r.StartDate), ("@End", r.EndDate), ("@Project", vm.ProjectId), ("@Role", r.JobRoleId),
                        ("@RoleText", r.JobRoleText), ("@TP", r.TPName), ("@TC", r.TCName), ("@Tracker", Nz(r.TrackerSource)), ("@SchemeType", Nz(r.SchemeType)),
                        ("@Model", Nz(r.SchemeProgramModel)), ("@Sub", Nz(r.SubScheme)), ("@BType", Nz(r.BatchType)), ("@Size", r.BatchSize), ("@State", r.State),
                        ("@Enrolled", r.Enrolled), ("@AAName", Nz(r.AAName)), ("@AAId", Nz(r.AAId)), ("@SpocName", Nz(r.SpocName)), ("@SpocEmail", Nz(r.SpocEmail)),
                        ("@SpocMobile", Nz(r.SpocMobile)), ("@Aligned", r.Aligned), ("@Received", r.ReceivedDate), ("@Assigned", r.AssignedDate), ("@Rate", r.Rate),
                        ("@Amount", r.Amount), ("@Manager", Nz(r.Manager)), ("@Cur", Nz(r.CurrentStatus)), ("@Done", r.AssessmentDone), ("@ActualDate", r.ActualAssessmentDate),
                        ("@Status", DefaultBatchStatus), ("@By", UserId));
                }
                await tx.CommitAsync();
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                TempData["ErrorMessage"] = "Nothing was saved. The database rejected the import: " + ex.Message;
                return RedirectToAction(nameof(Index), new { projectId = vm.ProjectId });
            }

            try { System.IO.File.Delete(TempFile(token)); } catch { }
            TempData["SuccessMessage"] = $"{vm.Rows.Count} batches imported into {vm.ProjectName}.";
            return RedirectToAction(nameof(Index), new { projectId = vm.ProjectId });
        }

        // ================= helpers =================
        private static string? Nz(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        private async Task<(string Name, DateTime Start, DateTime End)?> ReadyProjectAsync(int projectId)
        {
            var p = await (from s in _db.GovProjectSetups.AsNoTracking()
                           join a in _db.AdminProjects.AsNoTracking() on s.ProjectId equals a.ProjectId
                           where s.ProjectId == projectId && s.Status == "Ready" && a.IsActive && GovTypes.Contains(a.ProjectTypeId)
                           select new { a.ProjectName, a.StartDate, a.EndDate }).FirstOrDefaultAsync();
            return p == null ? null : (p.ProjectName, p.StartDate, p.EndDate);
        }

        private async Task<List<T>> QueryAsync<T>(string sql, Func<DbDataReader, T> map, params (string, object?)[] ps)
        {
            var conn = _db.Database.GetDbConnection();
            bool opened = conn.State != ConnectionState.Open;
            if (opened) await conn.OpenAsync();
            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = sql; cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
                foreach (var (n, v) in ps) { var p = cmd.CreateParameter(); p.ParameterName = n; p.Value = v ?? DBNull.Value; cmd.Parameters.Add(p); }
                var list = new List<T>();
                await using var rd = await cmd.ExecuteReaderAsync();
                while (await rd.ReadAsync()) list.Add(map(rd));
                return list;
            }
            finally { if (opened) await conn.CloseAsync(); }
        }

        private async Task ExecAsync(string sql, params (string, object?)[] ps)
        {
            var conn = _db.Database.GetDbConnection();
            bool opened = conn.State != ConnectionState.Open;
            if (opened) await conn.OpenAsync();
            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = sql; cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
                foreach (var (n, v) in ps) { var p = cmd.CreateParameter(); p.ParameterName = n; p.Value = v ?? DBNull.Value; cmd.Parameters.Add(p); }
                await cmd.ExecuteNonQueryAsync();
            }
            finally { if (opened) await conn.CloseAsync(); }
        }
    }
}