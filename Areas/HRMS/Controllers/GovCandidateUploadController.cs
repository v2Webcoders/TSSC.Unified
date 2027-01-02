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
    // Government projects: candidate list per batch (bulk upload). Candidates go into the same dbo.Candidates / dbo.BatchCandidates tables
    // as CSR and Paid, so scheduling, marks and certificates can use them later. The Government Candidate ID is stored in SourceCandidateId.
    [Area("HRMS")]
    [Authorize(Roles = "AssessmentTeam,GovProjectsTeam,Admin")]
    public class GovCandidateUploadController : Controller
    {
        private readonly AppdbContext _db;
        public GovCandidateUploadController(AppdbContext db) { _db = db; }

        private static readonly int[] GovTypes = { 3, 4, 5 };
        private bool CanUpload => User.IsInRole("AssessmentTeam");
        private const int MaxRows = 5000;
        private const string EnrolledStatus = "Enrolled";

        // ---------------------------------------------------------------------------------------------------------
        // THE SHEET FORMAT LIVES HERE. When the client sends its real candidate format, change this list (labels, aliases, required).
        // Key = internal name used below. Aliases are matched ignoring case, spaces and punctuation.
        // ---------------------------------------------------------------------------------------------------------
        private record Col(string Key, string Label, bool Required, string[] Aliases);
        private static readonly Col[] Cols =
        {
            new("batchid",       "Batch ID",         true,  new[] { "batchid" }),
            new("candidateid",   "Candidate ID",     true,  new[] { "candidateid", "sourcecandidateid", "govcandidateid", "candidateidportal" }),
            new("name",          "Candidate Name",   true,  new[] { "candidatename", "name", "fullname" }),
            new("dob",           "Date of Birth",    true,  new[] { "dateofbirth", "dob" }),
            new("gender",        "Gender",           true,  new[] { "gender", "sex" }),
            new("mobile",        "Mobile Number",    true,  new[] { "mobilenumber", "mobile", "mobileno", "phone" }),
            new("email",         "Email",            false, new[] { "email", "emailid", "emailaddress" }),
            new("qualification", "Qualification",    false, new[] { "qualification", "education" }),
            new("state",         "State",            false, new[] { "state" }),
            new("district",      "District",         false, new[] { "district" }),
        };
        private static string Norm(string? s) => Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]", "");

        // ================= index =================
        [HttpGet]
        public async Task<IActionResult> Index(int? projectId)
        {
            var ready = await (from s in _db.GovProjectSetups.AsNoTracking()
                               join p in _db.AdminProjects.AsNoTracking() on s.ProjectId equals p.ProjectId
                               where s.Status == "Ready" && s.Mode == "AssessmentOnly" && p.IsActive && GovTypes.Contains(p.ProjectTypeId)
                               orderby p.ProjectName
                               select new { p.ProjectId, p.ProjectName }).ToListAsync();
            var vm = new GovCandUploadIndexVM
            {
                CanUpload = CanUpload,
                Projects = ready.Select(r => new SelectListItem { Value = r.ProjectId.ToString(), Text = r.ProjectName, Selected = r.ProjectId == projectId }).ToList()
            };
            var sel = ready.FirstOrDefault(r => r.ProjectId == projectId);
            if (sel == null) return View(vm);
            vm.ProjectId = sel.ProjectId; vm.ProjectName = sel.ProjectName;

            vm.Batches = await QueryAsync(@"SELECT b.BatchId, j.JobRoleTitle, b.ExternalTPName, b.ExternalTCName, ISNULL(b.EnrolledCandidates, 0),
                        (SELECT COUNT(*) FROM dbo.BatchCandidates bc WHERE bc.BatchRecordId = b.Id)
                    FROM dbo.Batches b LEFT JOIN dbo.JobRoles j ON j.Id = b.JobRoleId
                    WHERE b.ProjectId = @p AND b.TemplateType = 'Government' ORDER BY b.Id",
                r => new GovCandBatchSummaryVM { BatchId = r.GetString(0), JobRole = Str(r, 1), TP = Str(r, 2), TC = Str(r, 3), Declared = Convert.ToInt32(r.GetValue(4)), Uploaded = Convert.ToInt32(r.GetValue(5)) },
                ("@p", sel.ProjectId));
            vm.BatchCount = vm.Batches.Count; vm.DeclaredTotal = vm.Batches.Sum(b => b.Declared); vm.UploadedTotal = vm.Batches.Sum(b => b.Uploaded);

            vm.Candidates = await QueryAsync(@"SELECT TOP 5000 b.BatchId, c.SourceCandidateId, c.CandidateName, c.DOB, c.Gender, c.MobileNumber, c.Email,
                        c.Qualification, c.State, c.District, bc.Status
                    FROM dbo.BatchCandidates bc
                    JOIN dbo.Batches b ON b.Id = bc.BatchRecordId
                    JOIN dbo.Candidates c ON c.Id = bc.CandidateId
                    WHERE b.ProjectId = @p AND b.TemplateType = 'Government' ORDER BY b.BatchId, c.CandidateName",
                r => new GovCandListRowVM
                {
                    BatchId = r.GetString(0), CandidateId = Str(r, 1), Name = Str(r, 2) ?? "", DOB = r.IsDBNull(3) ? null : Convert.ToDateTime(r.GetValue(3)),
                    Gender = Str(r, 4), Mobile = Str(r, 5), Email = Str(r, 6), Qualification = Str(r, 7), State = Str(r, 8), District = Str(r, 9), Status = Str(r, 10)
                }, ("@p", sel.ProjectId));
            return View(vm);
        }

        // ================= batch details =================
        [HttpGet]
        public async Task<IActionResult> Details(int projectId, string batchId)
        {
            var projectName = await ReadyProjectNameAsync(projectId);
            if (projectName == null || string.IsNullOrWhiteSpace(batchId)) return NotFound();

            var found = (await QueryAsync(@"SELECT b.BatchId, b.TrackerSource, b.GovernmentSchemeType, b.SchemeProgramModel, b.SubScheme, j.QPCode, j.JobRoleTitle,
                    b.GovernmentBatchType, b.BatchSize, b.StartDate, b.EndDate, b.ExternalTPName, b.ExternalTCName, b.State, b.EnrolledCandidates,
                    b.AssessmentAgencyName, b.AssessmentAgencyId, b.TPSpocName, b.TPSpocEmail, b.TPSpocMobile, b.IsAligned, b.BatchReceivedDate, b.AssignedDate,
                    b.Rate, b.Amount, b.Manager, b.CurrentStatus, b.IsAssessmentCompleted, b.ActualAssessmentDate, b.Status, b.Id
                FROM dbo.Batches b LEFT JOIN dbo.JobRoles j ON j.Id = b.JobRoleId
                WHERE b.ProjectId = @p AND b.TemplateType = 'Government' AND b.BatchId = @b",
                r => (Id: r.GetInt32(30), Batch: new GovExistingBatchVM
                {
                    BatchId = Str(r, 0) ?? "", TrackerSource = Str(r, 1), SchemeType = Str(r, 2), SchemeProgramModel = Str(r, 3), SubScheme = Str(r, 4),
                    QpCode = Str(r, 5), JobRole = Str(r, 6), BatchType = Str(r, 7), BatchSize = Int(r, 8), StartDate = Date(r, 9) ?? DateTime.MinValue, EndDate = Date(r, 10) ?? DateTime.MinValue,
                    TP = Str(r, 11), TC = Str(r, 12), State = Str(r, 13), Enrolled = Int(r, 14), AAName = Str(r, 15), AAId = Str(r, 16), SpocName = Str(r, 17), SpocEmail = Str(r, 18), SpocMobile = Str(r, 19),
                    Aligned = Bool(r, 20), ReceivedDate = Date(r, 21), AssignedDate = Date(r, 22), Rate = Dec(r, 23), Amount = Dec(r, 24), Manager = Str(r, 25), CurrentStatus = Str(r, 26),
                    AssessmentDone = Bool(r, 27), ActualAssessmentDate = Date(r, 28), Status = Str(r, 29)
                }), ("@p", projectId), ("@b", batchId))).FirstOrDefault();
            if (found.Batch == null) return NotFound();

            var vm = new GovCandBatchDetailsVM { ProjectId = projectId, ProjectName = projectName, Batch = found.Batch };
            vm.Candidates = await QueryAsync(@"SELECT c.SourceCandidateId, c.CandidateName, c.DOB, c.Gender, c.MobileNumber, c.Email, c.Qualification, c.State, c.District,
                    bc.ProgramId, bc.EnrollmentDate, bc.Status, bc.CourseOrJobRole, bc.TrainingStartDate, bc.TrainingEndDate, bc.AssessmentStatus, bc.AssessmentScore,
                    bc.CertificationStatus, bc.CertificateNumber, bc.PlacementStatus, bc.EmployerName, bc.PlacementDate, bc.ConsentOrRecordReference, bc.Remarks
                FROM dbo.BatchCandidates bc JOIN dbo.Candidates c ON c.Id = bc.CandidateId
                WHERE bc.BatchRecordId = @id ORDER BY c.SourceCandidateId",
                r => new GovCandDetailRowVM
                {
                    CandidateId = Str(r, 0), Name = Str(r, 1) ?? "", DOB = Date(r, 2), Gender = Str(r, 3), Mobile = Str(r, 4), Email = Str(r, 5), Qualification = Str(r, 6), State = Str(r, 7), District = Str(r, 8),
                    ProgramId = Str(r, 9), EnrollmentDate = Date(r, 10), Status = Str(r, 11), CourseOrJobRole = Str(r, 12), TrainingStartDate = Date(r, 13), TrainingEndDate = Date(r, 14),
                    AssessmentStatus = Str(r, 15), AssessmentScore = Dec(r, 16), CertificationStatus = Str(r, 17), CertificateNumber = Str(r, 18), PlacementStatus = Str(r, 19),
                    EmployerName = Str(r, 20), PlacementDate = Date(r, 21), ConsentOrRecordReference = Str(r, 22), Remarks = Str(r, 23)
                }, ("@id", found.Id));
            return View(vm);
        }

        // ================= template =================
        [HttpGet]
        public IActionResult Template()
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Candidates");
            for (int i = 0; i < Cols.Length; i++)
            {
                var c = ws.Cell(1, i + 1); c.Value = Cols[i].Label;
                c.Style.Font.Bold = true; c.Style.Fill.BackgroundColor = XLColor.FromHtml("#F4E3D3");
            }
            var sample = new[] { "2400101", "GOV-C-0001", "Sample Candidate", "15/08/2002", "Male", "9876500000", "sample@example.com", "12th Pass", "Himachal Pradesh", "Bilaspur" };
            for (int i = 0; i < sample.Length; i++) { var c = ws.Cell(2, i + 1); c.Style.NumberFormat.Format = "@"; c.Value = sample[i]; }
            ws.Columns().AdjustToContents(); ws.SheetView.FreezeRows(1);

            var info = wb.Worksheets.Add("Instructions");
            var req = string.Join(", ", Cols.Where(c => c.Required).Select(c => c.Label));
            var lines = new[]
            {
                "Delete the sample row (row 2) before uploading. Keep the header row as it is; column order does not matter.",
                "Required: " + req + ".",
                "Batch ID must be a Government batch already uploaded for the selected project.",
                "Candidate ID is the ID from the Government portal. It must be unique.",
                "Date of Birth: dd/MM/yyyy. Gender: Male / Female / Other. Mobile: 10 digits.",
                "The number of candidates for a batch cannot be above the Enrolled Candidates of that batch. A smaller number is allowed (you can upload the rest later).",
                "Maximum " + MaxRows + " rows per file."
            };
            for (int i = 0; i < lines.Length; i++) info.Cell(i + 1, 1).Value = lines[i];
            info.Column(1).Width = 140;
            using var ms = new MemoryStream(); wb.SaveAs(ms);
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Government_Candidate_Upload_Template.xlsx");
        }

        // ================= upload + validate =================
        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(10 * 1024 * 1024)]
        public async Task<IActionResult> Upload(int projectId, IFormFile? file)
        {
            if (!CanUpload) return Forbid();
            var projectName = await ReadyProjectNameAsync(projectId);
            if (projectName == null) { TempData["ErrorMessage"] = "Select an Assessment-only Government project whose setup is marked ready."; return RedirectToAction(nameof(Index)); }
            if (file == null || file.Length == 0 || !file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || file.Length > 5 * 1024 * 1024)
            { TempData["ErrorMessage"] = "Upload an .xlsx file of up to 5 MB."; return RedirectToAction(nameof(Index), new { projectId }); }

            var vm = new GovCandPreviewVM { ProjectId = projectId, ProjectName = projectName, FileName = Path.GetFileName(file.FileName) };

            // database facts, read once
            var meta = (await QueryAsync(@"SELECT COLUMN_NAME, CHARACTER_MAXIMUM_LENGTH, IS_NULLABLE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA='dbo' AND TABLE_NAME='Candidates'",
                r => (Name: r.GetString(0), Len: r.IsDBNull(1) ? (int?)null : Convert.ToInt32(r.GetValue(1)), Nullable: r.GetString(2) == "YES")))
                .ToDictionary(x => x.Name, x => (x.Len, x.Nullable), StringComparer.OrdinalIgnoreCase);
            int? MaxLen(string c) => meta.TryGetValue(c, out var m) && m.Len.HasValue && m.Len.Value > 0 ? m.Len : null;
            bool NotNull(string c) => meta.TryGetValue(c, out var m) && !m.Nullable;

            var batches = (await QueryAsync(@"SELECT b.Id, b.BatchId, ISNULL(b.EnrolledCandidates, ISNULL(b.BatchSize, 0)), b.State, j.JobRoleTitle,
                        (SELECT COUNT(*) FROM dbo.BatchCandidates bc WHERE bc.BatchRecordId = b.Id)
                    FROM dbo.Batches b LEFT JOIN dbo.JobRoles j ON j.Id = b.JobRoleId
                    WHERE b.ProjectId = @p AND b.TemplateType = 'Government'",
                r => (Id: r.GetInt32(0), Code: r.GetString(1), Declared: Convert.ToInt32(r.GetValue(2)), State: Str(r, 3), Role: Str(r, 4), Existing: Convert.ToInt32(r.GetValue(5))),
                ("@p", projectId))).ToDictionary(x => x.Code.Trim().ToUpperInvariant());
            var existingCands = (await QueryAsync("SELECT Id, SourceCandidateId, CandidateName, DOB FROM dbo.Candidates WHERE SourceCandidateId IS NOT NULL",
                r => (Id: r.GetInt32(0), Src: r.GetString(1), Name: Str(r, 2) ?? "", Dob: r.IsDBNull(3) ? (DateTime?)null : Convert.ToDateTime(r.GetValue(3)))))
                .GroupBy(x => x.Src.Trim().ToUpperInvariant()).ToDictionary(g => g.Key, g => g.First());
            var inProject = (await QueryAsync(@"SELECT bc.CandidateId, b.BatchId FROM dbo.BatchCandidates bc JOIN dbo.Batches b ON b.Id = bc.BatchRecordId
                    WHERE b.ProjectId = @p AND b.TemplateType = 'Government'", r => (Cand: r.GetInt32(0), Batch: r.GetString(1)), ("@p", projectId)))
                .GroupBy(x => x.Cand).ToDictionary(g => g.Key, g => g.First().Batch);
            var running = batches.Values.ToDictionary(b => b.Id, b => b.Existing);
            var inFileCount = new Dictionary<int, int>();

            try
            {
                using var stream = file.OpenReadStream();
                using var wb = new XLWorkbook(stream);
                var ws = wb.Worksheets.FirstOrDefault(w => Norm(w.Name) == "candidates") ?? wb.Worksheets.First();
                var last = ws.LastRowUsed()?.RowNumber() ?? 0;
                if (last < 2) { vm.FileErrors.Add("The sheet has no data rows."); return Preview(vm); }
                if (last - 1 > MaxRows) { vm.FileErrors.Add($"The sheet has {last - 1} rows; the maximum is {MaxRows} per file."); return Preview(vm); }

                // header -> column number by key
                var at = new Dictionary<string, int>();
                foreach (var c in ws.Row(1).CellsUsed())
                {
                    var h = Norm(c.GetString()); if (h == "") continue;
                    var def = Cols.FirstOrDefault(x => Norm(x.Label) == h || x.Aliases.Contains(h));
                    if (def != null && !at.ContainsKey(def.Key)) at[def.Key] = c.Address.ColumnNumber;
                }
                foreach (var rq in Cols.Where(c => c.Required)) if (!at.ContainsKey(rq.Key)) vm.FileErrors.Add($"Column '{rq.Label}' is missing in the header row.");
                if (vm.FileErrors.Count > 0) return Preview(vm);

                string Txt(IXLRow row, string key) => at.TryGetValue(key, out var c) ? row.Cell(c).GetString().Trim() : "";
                var seenId = new HashSet<string>(); var seenKey = new HashSet<string>(); var mobiles = new Dictionary<string, int>();

                for (int rn = 2; rn <= last; rn++)
                {
                    var row = ws.Row(rn);
                    if (row.IsEmpty() || row.CellsUsed().All(c => string.IsNullOrWhiteSpace(c.GetString()))) continue;

                    var r = new GovCandRowVM { RowNo = rn, BatchId = Txt(row, "batchid"), SourceCandidateId = Txt(row, "candidateid"), Name = Txt(row, "name"), Email = Txt(row, "email"),
                        Qualification = Txt(row, "qualification"), State = Txt(row, "state"), District = Txt(row, "district") };

                    // batch
                    (int Id, string Code, int Declared, string? State, string? Role, int Existing) b = default; bool haveBatch = false;
                    if (string.IsNullOrWhiteSpace(r.BatchId)) r.Errors.Add("Batch ID is required.");
                    else if (!batches.TryGetValue(r.BatchId.Trim().ToUpperInvariant(), out b)) r.Errors.Add($"Batch ID {r.BatchId} is not a Government batch of this project.");
                    else
                    {
                        haveBatch = true; r.BatchRecordId = b.Id;
                        running[b.Id] = running[b.Id] + 1;
                        inFileCount[b.Id] = (inFileCount.TryGetValue(b.Id, out var n0) ? n0 : 0) + 1;
                        if (running[b.Id] > b.Declared) r.Errors.Add($"Batch {r.BatchId} already has its {b.Declared} enrolled candidates; this row is extra.");
                    }

                    // name
                    if (string.IsNullOrWhiteSpace(r.Name)) r.Errors.Add("Candidate Name is required.");
                    else if (MaxLen("CandidateName") is int nl && r.Name.Length > nl) r.Errors.Add($"Candidate Name is longer than {nl} characters.");

                    // dob
                    r.DOB = ParseDate(row, at, "dob", r);
                    if (r.DOB.HasValue)
                    {
                        var age = (int)((DateTime.Today - r.DOB.Value).TotalDays / 365.25);
                        if (r.DOB.Value.Date > DateTime.Today) r.Errors.Add("Date of Birth is in the future.");
                        else if (r.DOB.Value.Year < 1940) r.Errors.Add("Date of Birth is before 1940.");
                        else if (age < 14 || age > 60) r.Warnings.Add($"Candidate age is {age}, which is unusual.");
                    }

                    // gender
                    r.Gender = NormGender(Txt(row, "gender"));
                    if (string.IsNullOrWhiteSpace(Txt(row, "gender"))) r.Errors.Add("Gender is required.");
                    else if (r.Gender == null) r.Errors.Add($"Gender '{Txt(row, "gender")}' is not Male, Female or Other.");

                    // mobile
                    var mob = Regex.Replace(Txt(row, "mobile"), @"\D", "");
                    if (mob.Length == 12 && mob.StartsWith("91")) mob = mob[2..];
                    if (mob.Length == 11 && mob.StartsWith("0")) mob = mob[1..];
                    r.Mobile = mob;
                    if (mob == "") r.Errors.Add("Mobile Number is required.");
                    else if (mob.Length != 10) r.Errors.Add("Mobile Number must be 10 digits.");
                    else
                    {
                        if (!Regex.IsMatch(mob, "^[6-9]")) r.Warnings.Add("Mobile Number does not start with 6-9.");
                        mobiles[mob] = (mobiles.TryGetValue(mob, out var mc) ? mc : 0) + 1;
                        if (mobiles[mob] == 2) r.Warnings.Add("This mobile number is used by another candidate in this file.");
                    }

                    // optional text fields (state defaults from the batch)
                    if (string.IsNullOrWhiteSpace(r.State) && haveBatch) r.State = b.State;
                    CheckText(r, r.Email, "Email", "Email", MaxLen, NotNull);
                    CheckText(r, r.Qualification, "Qualification", "Qualification", MaxLen, NotNull);
                    CheckText(r, r.State, "State", "State", MaxLen, NotNull);
                    CheckText(r, r.District, "District", "District", MaxLen, NotNull);
                    if (!string.IsNullOrWhiteSpace(r.Email) && !Regex.IsMatch(r.Email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) r.Warnings.Add("Email looks invalid.");

                    // candidate id: unique, and reuse an existing record only when it is the same person
                    if (string.IsNullOrWhiteSpace(r.SourceCandidateId)) r.Errors.Add("Candidate ID is required.");
                    else
                    {
                        var idKey = r.SourceCandidateId.Trim().ToUpperInvariant();
                        if (r.SourceCandidateId.Length > 50) r.Errors.Add("Candidate ID is longer than 50 characters.");
                        if (!seenId.Add(idKey)) r.Errors.Add($"Candidate ID {r.SourceCandidateId} appears more than once in this file.");
                        else if (existingCands.TryGetValue(idKey, out var ex))
                        {
                            bool same = string.Equals(ex.Name.Trim(), (r.Name ?? "").Trim(), StringComparison.OrdinalIgnoreCase) && ex.Dob?.Date == r.DOB?.Date;
                            if (!same) r.Errors.Add($"Candidate ID {r.SourceCandidateId} already belongs to a different candidate ({ex.Name}).");
                            else if (inProject.TryGetValue(ex.Id, out var inB)) r.Errors.Add($"Candidate {r.SourceCandidateId} is already in batch {inB} of this project.");
                            else { r.ExistingCandidateId = ex.Id; r.Warnings.Add("An existing candidate record with this ID will be linked."); }
                        }
                    }
                    // same person twice in one batch
                    if (haveBatch && r.DOB.HasValue && !string.IsNullOrWhiteSpace(r.Name) && !seenKey.Add($"{b.Id}|{r.Name!.Trim().ToUpperInvariant()}|{r.DOB:yyyyMMdd}|{r.Mobile}"))
                        r.Errors.Add("The same name, date of birth and mobile already appear in this batch.");

                    vm.Rows.Add(r);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                vm.FileErrors.Add("The file could not be read as an Excel workbook. Use the downloaded template. (" + ex.Message + ")");
                return Preview(vm);
            }

            foreach (var g in vm.Rows.Where(x => x.BatchRecordId.HasValue).GroupBy(x => x.BatchRecordId!.Value))
            {
                var b = batches.Values.First(x => x.Id == g.Key);
                vm.BatchChecks.Add(new GovCandBatchCheckVM { BatchRecordId = b.Id, BatchId = b.Code, JobRole = b.Role, Declared = b.Declared, Existing = b.Existing, InFile = g.Count() });
            }
            return Preview(vm);
        }

        // ================= helpers for validation =================
        private static void CheckText(GovCandRowVM r, string? value, string label, string column, Func<string, int?> maxLen, Func<string, bool> notNull)
        {
            if (string.IsNullOrWhiteSpace(value)) { if (notNull(column)) r.Errors.Add($"{label} is required."); return; }
            if (maxLen(column) is int m && value.Length > m) r.Errors.Add($"{label} is longer than {m} characters.");
        }

        private static string? NormGender(string t) => t.Trim().ToLowerInvariant() switch
        {
            "male" or "m" => "Male",
            "female" or "f" => "Female",
            "other" or "o" or "transgender" or "third gender" or "others" => "Other",
            _ => null
        };

        private static DateTime? ParseDate(IXLRow row, Dictionary<string, int> at, string key, GovCandRowVM r)
        {
            if (!at.TryGetValue(key, out var c)) return null;
            var cell = row.Cell(c);
            if (cell.IsEmpty()) { r.Errors.Add("Date of Birth is required."); return null; }
            if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime().Date;
            var t = cell.GetString().Trim();
            if (DateTime.TryParseExact(t, new[] { "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy-MM-dd", "MMM d, yyyy", "dd MMM yyyy", "d MMM yyyy" },
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d.Date;
            r.Errors.Add($"Date of Birth '{t}' is not a valid date (use dd/MM/yyyy)."); return null;
        }

        // keeps the result on the server (temp file) so Confirm does not trust the browser
        private IActionResult Preview(GovCandPreviewVM vm)
        {
            vm.Token = Guid.NewGuid().ToString("N");
            System.IO.File.WriteAllText(TempFile(vm.Token), JsonSerializer.Serialize(new Stored { UserId = UserId, Vm = vm }));
            return View("Preview", vm);
        }
        private class Stored { public string? UserId { get; set; } public GovCandPreviewVM Vm { get; set; } = new(); }
        private static string TempFile(string token) => Path.Combine(Path.GetTempPath(), "govcand_" + token + ".json");
        private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);
        private Stored? Load(string? token)
        {
            if (string.IsNullOrEmpty(token) || !Regex.IsMatch(token, "^[0-9a-f]{32}$")) return null;
            var f = TempFile(token); if (!System.IO.File.Exists(f)) return null;
            var s = JsonSerializer.Deserialize<Stored>(System.IO.File.ReadAllText(f));
            return s != null && s.UserId == UserId ? s : null;
        }

        // ================= error report =================
        [HttpGet]
        public IActionResult ErrorReport(string token)
        {
            var s = Load(token); if (s == null) return NotFound();
            using var wb = new XLWorkbook(); var ws = wb.Worksheets.Add("Errors");
            string[] h = { "Excel row", "Batch ID", "Candidate ID", "Candidate Name", "Errors", "Warnings" };
            for (int i = 0; i < h.Length; i++) { ws.Cell(1, i + 1).Value = h[i]; ws.Cell(1, i + 1).Style.Font.Bold = true; }
            int n = 2;
            foreach (var e in s.Vm.FileErrors) { ws.Cell(n, 5).Value = e; n++; }
            foreach (var r in s.Vm.Rows.Where(x => x.Errors.Count > 0 || x.Warnings.Count > 0))
            {
                ws.Cell(n, 1).Value = r.RowNo; ws.Cell(n, 2).Value = r.BatchId; ws.Cell(n, 3).Value = r.SourceCandidateId; ws.Cell(n, 4).Value = r.Name;
                ws.Cell(n, 5).Value = string.Join("; ", r.Errors); ws.Cell(n, 6).Value = string.Join("; ", r.Warnings); n++;
            }
            ws.Columns().AdjustToContents(); ws.Column(5).Width = 70; ws.Column(6).Width = 70; ws.Column(5).Style.Alignment.WrapText = true; ws.Column(6).Style.Alignment.WrapText = true;
            using var ms = new MemoryStream(); wb.SaveAs(ms);
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Government_Candidate_Upload_Errors.xlsx");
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
            if (await ReadyProjectNameAsync(vm.ProjectId) == null) { TempData["ErrorMessage"] = "The project is no longer ready."; return RedirectToAction(nameof(Index)); }

            // re-check capacity (someone may have uploaded in the meantime)
            var nowCounts = (await QueryAsync(@"SELECT b.Id, ISNULL(b.EnrolledCandidates, ISNULL(b.BatchSize, 0)), (SELECT COUNT(*) FROM dbo.BatchCandidates bc WHERE bc.BatchRecordId = b.Id)
                    FROM dbo.Batches b WHERE b.ProjectId = @p AND b.TemplateType = 'Government'",
                r => (Id: r.GetInt32(0), Cap: Convert.ToInt32(r.GetValue(1)), Now: Convert.ToInt32(r.GetValue(2))), ("@p", vm.ProjectId))).ToDictionary(x => x.Id);
            foreach (var g in vm.Rows.GroupBy(x => x.BatchRecordId!.Value))
                if (!nowCounts.TryGetValue(g.Key, out var bc) || bc.Now + g.Count() > bc.Cap)
                { TempData["ErrorMessage"] = "Batch candidate counts changed since the file was checked. Upload the file again."; return RedirectToAction(nameof(Index), new { projectId = vm.ProjectId }); }

            var batchInfo = (await QueryAsync(@"SELECT b.Id, j.JobRoleTitle, b.ExternalJobRoleName, b.StartDate, b.EndDate FROM dbo.Batches b LEFT JOIN dbo.JobRoles j ON j.Id = b.JobRoleId
                    WHERE b.ProjectId = @p AND b.TemplateType = 'Government'",
                r => (Id: r.GetInt32(0), Role: Str(r, 1) ?? Str(r, 2), Start: r.IsDBNull(3) ? (DateTime?)null : Convert.ToDateTime(r.GetValue(3)), End: r.IsDBNull(4) ? (DateTime?)null : Convert.ToDateTime(r.GetValue(4))),
                ("@p", vm.ProjectId))).ToDictionary(x => x.Id);

            const string insCand = @"INSERT INTO dbo.Candidates (CandidateName, DOB, MobileNumber, Email, Gender, Qualification, State, District, CreatedOn, SourceCandidateId)
                OUTPUT INSERTED.Id VALUES (@Name, @Dob, @Mobile, @Email, @Gender, @Qual, @State, @District, SYSUTCDATETIME(), @Src)";
            const string insLink = @"INSERT INTO dbo.BatchCandidates (BatchRecordId, CandidateId, SourceCandidateId, ProgramId, EnrollmentDate, Status, CourseOrJobRole, TrainingStartDate, TrainingEndDate, CreatedOn)
                VALUES (@Batch, @Cand, @Src, NULL, SYSUTCDATETIME(), @Status, @Role, @TStart, @TEnd, SYSUTCDATETIME())";

            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                foreach (var r in vm.Rows)
                {
                    int candId;
                    if (r.ExistingCandidateId.HasValue) candId = r.ExistingCandidateId.Value;
                    else
                    {
                        var ids = await QueryAsync(insCand, rd => Convert.ToInt32(rd.GetValue(0)),
                            ("@Name", r.Name!.Trim()), ("@Dob", r.DOB), ("@Mobile", r.Mobile), ("@Email", Nz(r.Email)), ("@Gender", r.Gender),
                            ("@Qual", Nz(r.Qualification)), ("@State", Nz(r.State)), ("@District", Nz(r.District)), ("@Src", r.SourceCandidateId!.Trim()));
                        candId = ids.First();
                    }
                    var bi = batchInfo[r.BatchRecordId!.Value];
                    await ExecAsync(insLink, ("@Batch", r.BatchRecordId), ("@Cand", candId), ("@Src", r.SourceCandidateId!.Trim()), ("@Status", EnrolledStatus),
                        ("@Role", bi.Role), ("@TStart", bi.Start?.Date), ("@TEnd", bi.End?.Date));
                }
                await tx.CommitAsync();
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                TempData["ErrorMessage"] = "Nothing was saved. The database rejected the import: " + (ex.InnerException?.Message ?? ex.Message);
                return RedirectToAction(nameof(Index), new { projectId = vm.ProjectId });
            }
            try { System.IO.File.Delete(TempFile(token)); } catch { }
            TempData["SuccessMessage"] = $"{vm.Rows.Count} candidates imported into {vm.ProjectName}.";
            return RedirectToAction(nameof(Index), new { projectId = vm.ProjectId });
        }

        // ================= helpers =================
        private static string? Nz(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        private static string? Str(DbDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i));

        private static int? Int(DbDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i));
        private static DateTime? Date(DbDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToDateTime(r.GetValue(i));
        private static decimal? Dec(DbDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToDecimal(r.GetValue(i));
        private static bool? Bool(DbDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToBoolean(r.GetValue(i));

        private async Task<string?> ReadyProjectNameAsync(int projectId) =>
            await (from s in _db.GovProjectSetups.AsNoTracking()
                   join a in _db.AdminProjects.AsNoTracking() on s.ProjectId equals a.ProjectId
                   where s.ProjectId == projectId && s.Status == "Ready" && s.Mode == "AssessmentOnly" && a.IsActive && GovTypes.Contains(a.ProjectTypeId)
                   select a.ProjectName).FirstOrDefaultAsync();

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
