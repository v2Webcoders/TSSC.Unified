using System.Data;
using System.Data.Common;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QUIZAPP;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

// ASSUMPTION: your Agency area uses this namespace. Change it to match your existing AgencyController file.
namespace TSSC.Unified.Areas.Agency.Controllers
{
    // Assessment agency login: batches aligned to this agency (Government), result upload with attendance sheet and marks sheet.
    [Area("Agency")]
    [Authorize(Roles = "Agency")]
    public class GovAssessmentController : Controller
    {
        private readonly AppdbContext _db;
        private readonly IWebHostEnvironment _env;
        public GovAssessmentController(AppdbContext db, IWebHostEnvironment env) { _db = db; _env = env; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        private static string Root(string contentRoot) => Path.Combine(contentRoot, "App_Data", "gov-assessment");
        private const long MaxDoc = 5 * 1024 * 1024;

        // the agency record of the logged-in user (AssessmentAgency.UserId -> AspNetUsers.Id, as in Step 8)
        private Task<int?> AgencyIdAsync() =>
            _db.AssessmentAgency.AsNoTracking().Where(a => a.UserId == UserId && a.IsActive).Select(a => (int?)a.Id).FirstOrDefaultAsync();

        private const string BatchSelect = @"SELECT b.Id, b.BatchId, p.ProjectName, j.JobRoleTitle,
                (SELECT COUNT(*) FROM dbo.BatchCandidates bc WHERE bc.BatchRecordId = b.Id AND bc.Status = 'Enrolled'),
                b.AssessmentScheduledDate, b.AssessmentStartTime, b.AssessmentMode, b.AssessmentScheduleRemarks, s.Status, s.Id, s.ReturnNote, b.GovAssessmentApprovedOn, b.StartDate
            FROM dbo.Batches b
            LEFT JOIN dbo.AdminProjects p ON p.ProjectId = b.ProjectId
            LEFT JOIN dbo.JobRoles j ON j.Id = b.JobRoleId
            OUTER APPLY (SELECT TOP 1 x.Id, x.Status, x.ReturnNote FROM dbo.GovAssessmentSubmissions x WHERE x.BatchRecordId = b.Id ORDER BY x.Id DESC) s
            WHERE b.TemplateType = 'Government' AND b.AssessmentAgencyRefId = @agency AND b.AssessmentScheduledDate IS NOT NULL";

        private static PiaAgencyBatchVM Map(DbDataReader r) => new()
        {
            Id = r.GetInt32(0), BatchId = r.GetString(1), ProjectName = Str(r, 2), JobRole = Str(r, 3), Candidates = Convert.ToInt32(r.GetValue(4)),
            AssessmentDate = r.IsDBNull(5) ? null : Convert.ToDateTime(r.GetValue(5)), StartTime = r.IsDBNull(6) ? null : (TimeSpan)r.GetValue(6),
            Mode = Str(r, 7), Remarks = Str(r, 8), SubStatus = Str(r, 9), SubmissionId = r.IsDBNull(10) ? null : Convert.ToInt32(r.GetValue(10)),
            ReturnNote = Str(r, 11), Approved = !r.IsDBNull(12)
        };

        // ================= list =================
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var agency = await AgencyIdAsync();
            if (agency == null) return View(new List<PiaAgencyBatchVM>());
            var rows = await QueryAsync(BatchSelect + " ORDER BY b.AssessmentScheduledDate DESC, b.Id DESC", Map, ("@agency", agency.Value));
            return View(rows);
        }

        private async Task<(PiaAgencyBatchVM? Vm, DateTime Start)> GetBatchAsync(int id)
        {
            var agency = await AgencyIdAsync();
            if (agency == null) return (null, default);
            var x = (await QueryAsync(BatchSelect + " AND b.Id = @id", r => (Vm: Map(r), Start: Convert.ToDateTime(r.GetValue(13))), ("@agency", agency.Value), ("@id", id))).FirstOrDefault();
            return x.Vm == null ? (null, default) : (x.Vm, x.Start);
        }

        private async Task<List<(int Id, string Key, string Name)>> ExpectedAsync(int batchId) =>
            await QueryAsync(@"SELECT c.Id, c.SourceCandidateId, c.CandidateName FROM dbo.BatchCandidates bc JOIN dbo.Candidates c ON c.Id = bc.CandidateId
                WHERE bc.BatchRecordId = @b AND bc.Status = 'Enrolled' AND c.SourceCandidateId IS NOT NULL ORDER BY c.SourceCandidateId",
                r => (r.GetInt32(0), r.GetString(1), r.GetString(2)), ("@b", batchId));

        // ================= template =================
        [HttpGet]
        public async Task<IActionResult> Template(int id)
        {
            var (b, _) = await GetBatchAsync(id);
            if (b == null) return NotFound();
            var expected = await ExpectedAsync(id);
            if (expected.Count == 0) return NotFound();
            var bytes = AssessmentMarksHelper.GenerateTemplate(b.BatchId, 1, expected.Select(e => (e.Key, e.Name)).ToList());
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Results_{b.BatchId}.xlsx");
        }

        // ================= upload =================
        [HttpGet]
        public async Task<IActionResult> Upload(int id)
        {
            var (b, _) = await GetBatchAsync(id);
            if (b == null) return NotFound();
            return View(new PiaAgencyUploadVM { Batch = b });
        }

        private static async Task<string?> ValidateDocAsync(IFormFile? f, string label)
        {
            if (f == null || f.Length == 0) return $"{label} is required.";
            if (f.Length > MaxDoc) return $"{label} must be 5 MB or smaller.";
            var ext = Path.GetExtension(f.FileName).ToLowerInvariant();
            if (ext is not (".pdf" or ".jpg" or ".jpeg" or ".png")) return $"{label} must be a PDF, JPG or PNG file.";
            var h = new byte[4];
            await using (var s = f.OpenReadStream()) _ = await s.ReadAsync(h, 0, 4);
            bool ok = ext == ".pdf" ? h[0] == 0x25 && h[1] == 0x50 && h[2] == 0x44 && h[3] == 0x46
                    : ext == ".png" ? h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47
                    : h[0] == 0xFF && h[1] == 0xD8;
            return ok ? null : $"{label} is not a valid {ext.TrimStart('.').ToUpperInvariant()} file.";
        }

        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(25 * 1024 * 1024)]
        public async Task<IActionResult> Upload(int id, IFormFile? resultFile, IFormFile? attendanceFile, IFormFile? marksSheetFile)
        {
            var (b, start) = await GetBatchAsync(id);
            if (b == null) return NotFound();
            var vm = new PiaAgencyUploadVM { Batch = b };
            void Err(string col, string msg) => vm.Errors.Add(new PiaUploadErrorVM { Column = col, Message = msg });

            if (b.Approved) { Err("Batch", "The results of this batch are already approved."); return View(vm); }
            if (b.SubStatus == "Submitted") { Err("Batch", "Results are already submitted and waiting for the Assessment Team's review."); return View(vm); }

            var e1 = await AssessmentMarksHelper.ValidateFileAsync(resultFile); if (e1 != null) Err("Results file", e1);
            var e2 = await ValidateDocAsync(attendanceFile, "Attendance sheet"); if (e2 != null) Err("Attendance sheet", e2);
            var e3 = await ValidateDocAsync(marksSheetFile, "Marks sheet"); if (e3 != null) Err("Marks sheet", e3);
            if (vm.Errors.Count > 0) return View(vm);

            var expected = await ExpectedAsync(id);
            if (expected.Count == 0) { Err("Batch", "This batch has no candidates yet. Contact the Assessment Team."); return View(vm); }

            AssessmentMarksParseResult parsed;
            await using (var s = resultFile!.OpenReadStream())
                parsed = AssessmentMarksHelper.Parse(s, b.BatchId, 1, start, expected.Select(e => (e.Key, e.Name)).ToList());
            if (!parsed.Success)
            {
                foreach (var e in parsed.Errors) vm.Errors.Add(new PiaUploadErrorVM { Row = e.Row, Column = e.Column, Message = e.Message });
                return View(vm);
            }

            var byKey = expected.ToDictionary(e => e.Key, e => e.Id, StringComparer.OrdinalIgnoreCase);
            var folder = Path.Combine(Root(_env.ContentRootPath), id.ToString());
            Directory.CreateDirectory(folder);
            var saved = new List<string>();
            async Task<string> Save(IFormFile f, string prefix)
            {
                var name = $"{prefix}_{Guid.NewGuid():N}{Path.GetExtension(f.FileName).ToLowerInvariant()}";
                var full = Path.Combine(folder, name);
                await using var fs = new FileStream(full, FileMode.CreateNew);
                await f.CopyToAsync(fs);
                saved.Add(full);
                return $"{id}/{name}";
            }

            try
            {
                var resPath = await Save(resultFile, "result"); var attPath = await Save(attendanceFile!, "attendance"); var mkPath = await Save(marksSheetFile!, "marksheet");
                await using var tx = await _db.Database.BeginTransactionAsync();
                var subId = (await QueryAsync(@"INSERT INTO dbo.GovAssessmentSubmissions
                        (BatchRecordId, AttemptNo, Status, ResultFileName, ResultFilePath, AttendanceFileName, AttendanceFilePath, MarksSheetFileName, MarksSheetFilePath,
                         [RowCount], PassCount, FailCount, AbsentCount, SubmittedByUserId)
                    OUTPUT INSERTED.Id VALUES (@b, 1, 'Submitted', @rn, @rp, @an, @ap, @mn, @mp, @rc, @pc, @fc, @ac, @u)",
                    r => Convert.ToInt32(r.GetValue(0)),
                    ("@b", id), ("@rn", Path.GetFileName(resultFile.FileName)), ("@rp", resPath), ("@an", Path.GetFileName(attendanceFile!.FileName)), ("@ap", attPath),
                    ("@mn", Path.GetFileName(marksSheetFile!.FileName)), ("@mp", mkPath), ("@rc", parsed.Rows.Count), ("@pc", parsed.Rows.Count(r => r.Result == "Pass")),
                    ("@fc", parsed.Rows.Count(r => r.Result == "Fail")), ("@ac", parsed.Rows.Count(r => r.Result == "Absent")), ("@u", UserId))).First();
                foreach (var row in parsed.Rows)
                    await ExecAsync(@"INSERT INTO dbo.GovAssessmentSubmissionRows (SubmissionId, CandidateId, AssessmentDate, TheoryMarks, PracticalMarks, TotalMarks, Result, Remarks)
                        VALUES (@s, @c, @d, @t, @p, @tt, @r, @rm)",
                        ("@s", subId), ("@c", byKey[row.CandidateKey]), ("@d", row.AssessmentDate), ("@t", row.Theory), ("@p", row.Practical), ("@tt", row.Total), ("@r", row.Result), ("@rm", row.Remarks));
                await ExecAsync("INSERT INTO dbo.GovAssessmentLogs (BatchRecordId, Action, Note, ActionBy) VALUES (@b, 'Results submitted', @n, @u)",
                    ("@b", id), ("@n", $"{parsed.Rows.Count} candidates: {parsed.Rows.Count(r => r.Result == "Pass")} pass, {parsed.Rows.Count(r => r.Result == "Fail")} fail, {parsed.Rows.Count(r => r.Result == "Absent")} absent"), ("@u", User.Identity?.Name));
                await tx.CommitAsync();
            }
            catch (Exception ex)
            {
                foreach (var f in saved) if (System.IO.File.Exists(f)) System.IO.File.Delete(f);
                _db.ChangeTracker.Clear();
                Err("Save", "Could not save the results. Nothing was submitted. " + (ex.InnerException?.Message ?? ex.Message));
                return View(vm);
            }

            TempData["SuccessMessage"] = $"Results submitted for batch {b.BatchId}. The Assessment Team will review them.";
            return RedirectToAction(nameof(Index));
        }

        // ================= own documents =================
        [HttpGet]
        public async Task<IActionResult> DownloadFile(int submissionId, string kind)
        {
            var agency = await AgencyIdAsync();
            if (agency == null) return NotFound();
            var col = kind switch { "attendance" => ("AttendanceFilePath", "AttendanceFileName"), "marks" => ("MarksSheetFilePath", "MarksSheetFileName"), "result" => ("ResultFilePath", "ResultFileName"), _ => default };
            if (col.Item1 == null) return NotFound();
            var f = (await QueryAsync($@"SELECT s.{col.Item1}, s.{col.Item2} FROM dbo.GovAssessmentSubmissions s JOIN dbo.Batches b ON b.Id = s.BatchRecordId
                    WHERE s.Id = @s AND b.AssessmentAgencyRefId = @a", r => (Path: Str(r, 0), Name: Str(r, 1)), ("@s", submissionId), ("@a", agency.Value))).FirstOrDefault();
            if (string.IsNullOrEmpty(f.Path)) return NotFound();
            var root = Path.GetFullPath(Root(_env.ContentRootPath));
            var full = Path.GetFullPath(Path.Combine(root, f.Path));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(full)) return NotFound();
            var ext = Path.GetExtension(full).ToLowerInvariant();
            var type = ext switch { ".pdf" => "application/pdf", ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", _ => "application/octet-stream" };
            return PhysicalFile(full, type, f.Name ?? Path.GetFileName(full));
        }

        // ================= helpers =================
        private static string? Str(DbDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i));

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
