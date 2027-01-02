using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QUIZAPP;
using QUIZAPP.Models;
using QUIZAPP.Services;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // PIA flow, Assessment Team: batches whose training is approved -> align to an agency (agency is e-mailed)
    //   -> agency uploads results + attendance sheet + marks sheet -> approve (or return) -> certificates are generated.
    [Area("HRMS")]
    [Authorize(Roles = "AssessmentTeam")]
    public class GovAssessmentController : Controller
    {
        private readonly AppdbContext _db;
        private readonly EmailService _email;
        private readonly UserManager<AppUser> _users;
        private readonly IWebHostEnvironment _env;
        private readonly IConfiguration _config;
        private readonly CertificateService _certs;

        public GovAssessmentController(AppdbContext db, EmailService email, UserManager<AppUser> users, IWebHostEnvironment env, IConfiguration config, CertificateService certs)
        { _db = db; _email = email; _users = users; _env = env; _config = config; _certs = certs; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        private static string Root(string contentRoot) => Path.Combine(contentRoot, "App_Data", "gov-assessment");

        private async Task<List<AgencyOptionVM>> GetAgenciesAsync() =>
            await (from a in _db.AssessmentAgency.AsNoTracking()
                   join u in _users.Users.AsNoTracking() on a.UserId equals u.Id into uj
                   from u in uj.DefaultIfEmpty()
                   orderby a.AgencyName
                   select new AgencyOptionVM { Id = a.Id, Name = a.AgencyName, Email = u != null ? u.Email : null, IsActive = a.IsActive }).ToListAsync();

        private const string BatchSelect = @"SELECT b.Id, b.BatchId, b.ProjectId, p.ProjectName, j.JobRoleTitle, b.ExternalTPName, b.ExternalTCName, ISNULL(b.EnrolledCandidates, 0),
                (SELECT COUNT(*) FROM dbo.BatchCandidates bc WHERE bc.BatchRecordId = b.Id AND bc.Status = 'Enrolled'),
                b.AssessmentAgencyRefId, b.AssessmentScheduledDate, b.AssessmentStartTime, b.AssessmentMode,
                s.Status, s.Id, b.GovAssessmentApprovedOn, b.StartDate
            FROM dbo.Batches b
            JOIN dbo.GovProjectSetups gs ON gs.ProjectId = b.ProjectId AND gs.Status = 'Ready' AND gs.Mode = 'TrainingAndAssessment'
            LEFT JOIN dbo.AdminProjects p ON p.ProjectId = b.ProjectId
            LEFT JOIN dbo.JobRoles j ON j.Id = b.JobRoleId
            OUTER APPLY (SELECT TOP 1 x.Id, x.Status FROM dbo.GovAssessmentSubmissions x WHERE x.BatchRecordId = b.Id ORDER BY x.Id DESC) s
            WHERE b.TemplateType = 'Government' AND b.TrainingCompletedOn IS NOT NULL";   // training approved

        private static PiaAssessBatchVM MapBatch(DbDataReader r) => new()
        {
            Id = r.GetInt32(0), BatchId = r.GetString(1), ProjectId = r.GetInt32(2), ProjectName = Str(r, 3), JobRole = Str(r, 4), TP = Str(r, 5), TC = Str(r, 6),
            Declared = Convert.ToInt32(r.GetValue(7)), Candidates = Convert.ToInt32(r.GetValue(8)),
            AgencyId = r.IsDBNull(9) ? null : Convert.ToInt32(r.GetValue(9)),
            AssessmentDate = r.IsDBNull(10) ? null : Convert.ToDateTime(r.GetValue(10)),
            StartTime = r.IsDBNull(11) ? null : (TimeSpan)r.GetValue(11),
            Mode = Str(r, 12), SubStatus = Str(r, 13), SubmissionId = r.IsDBNull(14) ? null : Convert.ToInt32(r.GetValue(14)),
            Approved = !r.IsDBNull(15)
        };

        // ================= queue =================
        [HttpGet]
        public async Task<IActionResult> Index(string? scope)
        {
            scope = scope is "submitted" or "approved" or "all" ? scope : "todo";
            var agencies = (await GetAgenciesAsync()).ToDictionary(a => a.Id, a => a.Name);
            var all = await QueryAsync(BatchSelect + " ORDER BY b.Id DESC", MapBatch);
            foreach (var b in all) if (b.AgencyId.HasValue && agencies.TryGetValue(b.AgencyId.Value, out var n)) b.AgencyName = n;

            var vm = new PiaAssessIndexVM
            {
                Scope = scope, AllCount = all.Count,
                TodoCount = all.Count(b => !b.Approved && b.SubStatus != "Submitted"),
                SubmittedCount = all.Count(b => !b.Approved && b.SubStatus == "Submitted"),
                ApprovedCount = all.Count(b => b.Approved)
            };
            vm.Rows = scope switch
            {
                "submitted" => all.Where(b => !b.Approved && b.SubStatus == "Submitted").ToList(),
                "approved" => all.Where(b => b.Approved).ToList(),
                "all" => all,
                _ => all.Where(b => !b.Approved && b.SubStatus != "Submitted").ToList()
            };
            return View(vm);
        }

        // ================= align =================
        private async Task<PiaAlignVM?> BuildAlignAsync(int id)
        {
            var b = (await QueryAsync(BatchSelect + " AND b.Id = @id", r => (Row: MapBatch(r), Start: Convert.ToDateTime(r.GetValue(16))), ("@id", id))).FirstOrDefault();
            if (b.Row == null) return null;
            var agencies = await GetAgenciesAsync();
            var row = b.Row;
            var vm = new PiaAlignVM
            {
                Id = row.Id, BatchId = row.BatchId, ProjectId = row.ProjectId, ProjectName = row.ProjectName, JobRole = row.JobRole, TP = row.TP, TC = row.TC,
                BatchStart = b.Start, Candidates = row.Candidates, WasAligned = row.AgencyId.HasValue && row.AssessmentDate.HasValue,
                Agencies = agencies.Where(a => a.IsActive || a.Id == row.AgencyId).ToList(),
                AgencyId = row.AgencyId, AssessmentDate = row.AssessmentDate, Mode = row.Mode ?? "Online",
                StartTime = row.StartTime.HasValue ? row.StartTime.Value.ToString(@"hh\:mm") : null,
                Logs = await QueryAsync("SELECT TOP 20 Action, Note, ActionBy, ActionOn FROM dbo.GovAssessmentLogs WHERE BatchRecordId = @id ORDER BY Id DESC",
                    r => new PiaLogLineVM { Action = r.GetString(0), Note = Str(r, 1), By = Str(r, 2), On = Convert.ToDateTime(r.GetValue(3)) }, ("@id", id))
            };
            vm.Remarks = (await QueryAsync("SELECT AssessmentScheduleRemarks FROM dbo.Batches WHERE Id = @id", r => Str(r, 0), ("@id", id))).FirstOrDefault();
            vm.ReturnNote = (await QueryAsync("SELECT TOP 1 ReturnNote FROM dbo.GovAssessmentSubmissions WHERE BatchRecordId = @id AND Status = 'Returned' ORDER BY Id DESC",
                r => Str(r, 0), ("@id", id))).FirstOrDefault();
            return vm;
        }

        // editable until the agency has submitted results that are waiting for review, or the batch is approved
        private async Task<string?> AlignBlockAsync(int id)
        {
            var b = (await QueryAsync(BatchSelect + " AND b.Id = @id", MapBatch, ("@id", id))).FirstOrDefault();
            if (b == null) return "Batch not found.";
            if (b.Approved) return "The assessment of this batch is already approved.";
            if (b.SubStatus == "Submitted") return "The agency has already submitted results for review. Approve or return them first.";
            if (b.Candidates == 0) return "This batch has no approved candidates.";
            return null;
        }

        [HttpGet]
        public async Task<IActionResult> Align(int id)
        {
            var vm = await BuildAlignAsync(id);
            if (vm == null) return NotFound();
            var block = await AlignBlockAsync(id);
            if (block != null) { TempData["ErrorMessage"] = block; return RedirectToAction(nameof(Index)); }
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Align(int id, PiaAlignVM input)
        {
            var vm = await BuildAlignAsync(id);
            if (vm == null) return NotFound();
            var block = await AlignBlockAsync(id);
            if (block != null) { TempData["ErrorMessage"] = block; return RedirectToAction(nameof(Index)); }

            var agency = vm.Agencies.FirstOrDefault(a => a.Id == input.AgencyId && a.IsActive);
            if (agency == null) ModelState.AddModelError(nameof(input.AgencyId), "Select an assessment agency.");
            if (!input.AssessmentDate.HasValue) ModelState.AddModelError(nameof(input.AssessmentDate), "Enter the assessment date.");
            else if (input.AssessmentDate.Value.Date < DateTime.Today) ModelState.AddModelError(nameof(input.AssessmentDate), "The assessment date cannot be in the past.");
            else if (input.AssessmentDate.Value.Date < vm.BatchStart.Date) ModelState.AddModelError(nameof(input.AssessmentDate), "The assessment date cannot be before the batch start date.");
            TimeSpan? time = null;
            if (!string.IsNullOrWhiteSpace(input.StartTime))
            {
                if (TimeSpan.TryParseExact(input.StartTime.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var t)) time = t;
                else ModelState.AddModelError(nameof(input.StartTime), "Enter the time as HH:mm.");
            }
            if (input.Mode is not ("Online" or "Offline")) ModelState.AddModelError(nameof(input.Mode), "Select Online or Offline.");
            if ((input.Remarks?.Length ?? 0) > 500) ModelState.AddModelError(nameof(input.Remarks), "Remarks can be up to 500 characters.");
            if (!ModelState.IsValid)
            {
                vm.AgencyId = input.AgencyId; vm.AssessmentDate = input.AssessmentDate; vm.StartTime = input.StartTime; vm.Mode = input.Mode; vm.Remarks = input.Remarks;
                return View(vm);
            }

            var remarks = string.IsNullOrWhiteSpace(input.Remarks) ? null : input.Remarks.Trim();
            await ExecAsync(@"UPDATE dbo.Batches SET AssessmentAgencyRefId = @a, AssessmentAgencyName = @an, AssessmentScheduledDate = @d, AssessmentStartTime = @t, AssessmentMode = @m,
                    AssessmentScheduleRemarks = @r, AssessmentScheduledByUserId = @u, AssessmentScheduledOn = SYSUTCDATETIME(), IsAligned = 1,
                    AssignedDate = ISNULL(AssignedDate, CAST(SYSUTCDATETIME() AS DATE)), UpdatedOn = SYSUTCDATETIME()
                    WHERE Id = @id AND TemplateType = 'Government'",
                ("@a", agency!.Id), ("@an", agency.Name), ("@d", input.AssessmentDate!.Value.Date), ("@t", time), ("@m", input.Mode), ("@r", remarks), ("@u", UserId), ("@id", id));
            await LogAsync(id, vm.WasAligned ? "Re-aligned" : "Aligned", $"{agency.Name} on {input.AssessmentDate:dd/MM/yyyy}");

            // ---- e-mails (a failure never undoes the alignment) ----
            var me = await _users.GetUserAsync(User);
            var wasAligned = vm.WasAligned;
            Dictionary<string, string> Rep(string name) => new()
            {
                ["Name"] = name, ["Action"] = wasAligned ? "rescheduled" : "scheduled", ["BatchId"] = vm.BatchId, ["ProjectName"] = vm.ProjectName ?? "-",
                ["TPName"] = vm.TP ?? "-", ["CenterName"] = vm.TC ?? "-", ["JobRole"] = vm.JobRole ?? "-", ["AgencyName"] = agency.Name,
                ["AssessmentDate"] = input.AssessmentDate.Value.ToString("dd MMM yyyy"),
                ["StartTime"] = time.HasValue ? DateTime.Today.Add(time.Value).ToString("hh:mm tt") : "To be confirmed", ["Mode"] = input.Mode!,
                ["CandidateCount"] = vm.Candidates.ToString(), ["Remarks"] = remarks ?? "-", ["ScheduledBy"] = me?.UserName ?? "Assessment Team",
                ["BaseUrl"] = _config["AbsPath"] ?? "https://erp.tsscindia.com/"
            };
            var template = Path.Combine(_env.WebRootPath, "EmailTemplates", "AssessmentScheduled.html");
            var subject = $"Assessment {(wasAligned ? "Rescheduled" : "Scheduled")} - Batch {vm.BatchId}";
            var sent = new List<string>(); var failed = new List<string>();
            async Task Send(string? to, string label, string name)
            {
                if (string.IsNullOrWhiteSpace(to)) { failed.Add(label + " (no email address)"); return; }
                try { await _email.SendEmailAsync(to, subject, template, Rep(name)); sent.Add(label); } catch { failed.Add(label); }
            }
            await Send(agency.Email, "agency", agency.Name);
            await Send(me?.Email, "you", me?.UserName ?? "Assessment Team");

            TempData["SuccessMessage"] = $"Batch {vm.BatchId} {(wasAligned ? "re-aligned" : "aligned")} to {agency.Name} for {input.AssessmentDate:dd/MM/yyyy}. " +
                (sent.Count > 0 ? $"Email sent to: {string.Join(", ", sent)}. " : "") + (failed.Count > 0 ? $"Email could not be sent to: {string.Join(", ", failed)}." : "");
            return RedirectToAction(nameof(Index));
        }

        // ================= review =================
        [HttpGet]
        public async Task<IActionResult> Review(int id)       // id = batch record id; shows the latest submission
        {
            var subId = (await QueryAsync("SELECT TOP 1 Id FROM dbo.GovAssessmentSubmissions WHERE BatchRecordId = @id ORDER BY Id DESC", r => r.GetInt32(0), ("@id", id))).FirstOrDefault();
            if (subId == 0) { TempData["ErrorMessage"] = "The agency has not submitted results for this batch yet."; return RedirectToAction(nameof(Index)); }
            var vm = await BuildReviewAsync(subId);
            return vm == null ? NotFound() : View(vm);
        }

        private async Task<PiaReviewVM?> BuildReviewAsync(int subId)
        {
            var s = (await QueryAsync(@"SELECT s.Id, s.BatchRecordId, b.BatchId, p.ProjectName, j.JobRoleTitle, b.AssessmentAgencyRefId, b.AssessmentScheduledDate, s.Status, s.SubmittedOn, s.ReviewedOn,
                        s.ReturnNote, s.PassCount, s.FailCount, s.AbsentCount, s.ResultFileName, s.AttendanceFileName, s.MarksSheetFileName
                    FROM dbo.GovAssessmentSubmissions s JOIN dbo.Batches b ON b.Id = s.BatchRecordId
                    LEFT JOIN dbo.AdminProjects p ON p.ProjectId = b.ProjectId LEFT JOIN dbo.JobRoles j ON j.Id = b.JobRoleId WHERE s.Id = @s",
                r => new { Vm = new PiaReviewVM
                {
                    SubmissionId = r.GetInt32(0), BatchRecordId = r.GetInt32(1), BatchId = r.GetString(2), ProjectName = Str(r, 3), JobRole = Str(r, 4),
                    AlignedDate = r.IsDBNull(6) ? null : Convert.ToDateTime(r.GetValue(6)), Status = r.GetString(7), SubmittedOn = Convert.ToDateTime(r.GetValue(8)),
                    ReviewedOn = r.IsDBNull(9) ? null : Convert.ToDateTime(r.GetValue(9)), ReturnNote = Str(r, 10), PassCount = Convert.ToInt32(r.GetValue(11)),
                    FailCount = Convert.ToInt32(r.GetValue(12)), AbsentCount = Convert.ToInt32(r.GetValue(13)), ResultFileName = Str(r, 14), AttendanceFileName = Str(r, 15), MarksSheetFileName = Str(r, 16)
                }, Agency = r.IsDBNull(5) ? (int?)null : Convert.ToInt32(r.GetValue(5)) }, ("@s", subId))).FirstOrDefault();
            if (s == null) return null;
            var vm = s.Vm;
            if (s.Agency.HasValue) vm.AgencyName = await _db.AssessmentAgency.AsNoTracking().Where(a => a.Id == s.Agency.Value).Select(a => a.AgencyName).FirstOrDefaultAsync();
            vm.Rows = await QueryAsync(@"SELECT c.SourceCandidateId, c.CandidateName, r.AssessmentDate, r.TheoryMarks, r.PracticalMarks, r.TotalMarks, r.Result, r.Remarks
                    FROM dbo.GovAssessmentSubmissionRows r JOIN dbo.Candidates c ON c.Id = r.CandidateId WHERE r.SubmissionId = @s ORDER BY c.SourceCandidateId",
                r => new PiaReviewRowVM
                {
                    CandidateKey = Str(r, 0) ?? "", Name = Str(r, 1) ?? "", AssessmentDate = Convert.ToDateTime(r.GetValue(2)),
                    Theory = r.IsDBNull(3) ? null : Convert.ToDecimal(r.GetValue(3)), Practical = r.IsDBNull(4) ? null : Convert.ToDecimal(r.GetValue(4)),
                    Total = r.IsDBNull(5) ? null : Convert.ToDecimal(r.GetValue(5)), Result = r.GetString(6), Remarks = Str(r, 7)
                }, ("@s", subId));
            vm.Certificates = (await QueryAsync("SELECT COUNT(*) FROM dbo.BatchCertificates WHERE BatchRecordId = @b AND Status = 'Issued'", r => Convert.ToInt32(r.GetValue(0)), ("@b", vm.BatchRecordId))).FirstOrDefault();
            vm.Logs = await QueryAsync("SELECT TOP 20 Action, Note, ActionBy, ActionOn FROM dbo.GovAssessmentLogs WHERE BatchRecordId = @b ORDER BY Id DESC",
                r => new PiaLogLineVM { Action = r.GetString(0), Note = Str(r, 1), By = Str(r, 2), On = Convert.ToDateTime(r.GetValue(3)) }, ("@b", vm.BatchRecordId));
            return vm;
        }

        // ================= approve =================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Approve(int submissionId)
        {
            var s = (await QueryAsync("SELECT BatchRecordId, Status FROM dbo.GovAssessmentSubmissions WHERE Id = @s", r => (Batch: r.GetInt32(0), Status: r.GetString(1)), ("@s", submissionId))).FirstOrDefault();
            if (s.Batch == 0) return NotFound();
            if (s.Status != "Submitted") { TempData["ErrorMessage"] = "Only a submitted result can be approved."; return RedirectToAction(nameof(Review), new { id = s.Batch }); }

            await using (var tx = await _db.Database.BeginTransactionAsync())
            {
                try
                {
                    await ExecAsync("DELETE FROM dbo.BatchAssessmentResults WHERE BatchRecordId = @b AND AttemptNo = 1", ("@b", s.Batch));
                    await ExecAsync(@"INSERT INTO dbo.BatchAssessmentResults (BatchRecordId, CandidateId, AttemptNo, AssessmentDate, TheoryMarks, PracticalMarks, TotalMarks, Result, Remarks, UploadedByUserId, UploadedOn)
                        SELECT @b, r.CandidateId, 1, r.AssessmentDate, r.TheoryMarks, r.PracticalMarks, r.TotalMarks, r.Result, r.Remarks, @u, SYSUTCDATETIME()
                        FROM dbo.GovAssessmentSubmissionRows r WHERE r.SubmissionId = @s", ("@b", s.Batch), ("@u", UserId), ("@s", submissionId));
                    await ExecAsync(@"UPDATE bc SET AssessmentStatus = r.Result, AssessmentScore = r.TotalMarks
                        FROM dbo.BatchCandidates bc JOIN dbo.GovAssessmentSubmissionRows r ON r.CandidateId = bc.CandidateId AND r.SubmissionId = @s
                        WHERE bc.BatchRecordId = @b", ("@s", submissionId), ("@b", s.Batch));
                    await ExecAsync("UPDATE dbo.GovAssessmentSubmissions SET Status = 'Approved', ReviewedByUserId = @u, ReviewedOn = SYSUTCDATETIME(), ReturnNote = NULL WHERE Id = @s", ("@u", UserId), ("@s", submissionId));
                    await ExecAsync(@"UPDATE dbo.Batches SET GovAssessmentApprovedOn = SYSUTCDATETIME(), IsAssessmentCompleted = 1,
                            ActualAssessmentDate = (SELECT MAX(AssessmentDate) FROM dbo.GovAssessmentSubmissionRows WHERE SubmissionId = @s), UpdatedOn = SYSUTCDATETIME()
                        WHERE Id = @b", ("@s", submissionId), ("@b", s.Batch));
                    await tx.CommitAsync();
                }
                catch (Exception ex)
                {
                    await tx.RollbackAsync();
                    TempData["ErrorMessage"] = "Nothing was approved. The database rejected it: " + (ex.InnerException?.Message ?? ex.Message);
                    return RedirectToAction(nameof(Review), new { id = s.Batch });
                }
            }
            await LogAsync(s.Batch, "Approved", null);

            // certificates for passed candidates (a problem here does not undo the approval; the Certification Team can generate later)
            string certMsg;
            try
            {
                var (done, failed) = await _certs.GenerateAsync(s.Batch, UserId, null, false);
                certMsg = failed.Count == 0 ? $"{done} certificate(s) generated." : $"{done} certificate(s) generated; could not generate: {string.Join(", ", failed)}.";
                await LogAsync(s.Batch, "Certificates", certMsg);
            }
            catch (Exception ex) { certMsg = "Certificates were not generated (" + ex.Message + "). The Certification Team can generate them."; }

            TempData["SuccessMessage"] = "Results approved. " + certMsg;
            return RedirectToAction(nameof(Review), new { id = s.Batch });
        }

        // ================= return =================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Return(int submissionId, string? reason)
        {
            var s = (await QueryAsync(@"SELECT s.BatchRecordId, s.Status, b.BatchId, b.AssessmentAgencyRefId FROM dbo.GovAssessmentSubmissions s JOIN dbo.Batches b ON b.Id = s.BatchRecordId WHERE s.Id = @s",
                r => (Batch: r.GetInt32(0), Status: r.GetString(1), Code: r.GetString(2), Agency: r.IsDBNull(3) ? (int?)null : Convert.ToInt32(r.GetValue(3))), ("@s", submissionId))).FirstOrDefault();
            if (s.Batch == 0) return NotFound();
            if (s.Status != "Submitted") { TempData["ErrorMessage"] = "Only a submitted result can be returned."; return RedirectToAction(nameof(Review), new { id = s.Batch }); }
            if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
            { TempData["ErrorMessage"] = "Enter the reason for returning the results (up to 500 characters)."; return RedirectToAction(nameof(Review), new { id = s.Batch }); }

            await ExecAsync("UPDATE dbo.GovAssessmentSubmissions SET Status = 'Returned', ReturnNote = @n, ReviewedByUserId = @u, ReviewedOn = SYSUTCDATETIME() WHERE Id = @s", ("@n", reason.Trim()), ("@u", UserId), ("@s", submissionId));
            await LogAsync(s.Batch, "Returned", reason.Trim());

            string mail = "";
            try
            {
                var agency = s.Agency.HasValue ? (await GetAgenciesAsync()).FirstOrDefault(a => a.Id == s.Agency.Value) : null;
                var me = await _users.GetUserAsync(User);
                if (agency != null && !string.IsNullOrWhiteSpace(agency.Email))
                {
                    var template = Path.Combine(_env.WebRootPath, "EmailTemplates", "GovAssessmentReturned.html");
                    await _email.SendEmailAsync(agency.Email, $"Assessment results returned - Batch {s.Code}", template, new Dictionary<string, string>
                    { ["Name"] = agency.Name, ["BatchId"] = s.Code, ["Reason"] = reason.Trim(), ["ReturnedBy"] = me?.UserName ?? "Assessment Team", ["BaseUrl"] = _config["AbsPath"] ?? "https://erp.tsscindia.com/" });
                    mail = " The agency has been e-mailed.";
                }
            }
            catch { mail = " The e-mail to the agency could not be sent."; }

            TempData["SuccessMessage"] = "Results returned to the agency." + mail;
            return RedirectToAction(nameof(Index), new { scope = "todo" });
        }

        // ================= documents =================
        [HttpGet]
        public async Task<IActionResult> DownloadFile(int submissionId, string kind)
        {
            var col = kind switch { "attendance" => ("AttendanceFilePath", "AttendanceFileName"), "marks" => ("MarksSheetFilePath", "MarksSheetFileName"), "result" => ("ResultFilePath", "ResultFileName"), _ => default };
            if (col.Item1 == null) return NotFound();
            var f = (await QueryAsync($"SELECT {col.Item1}, {col.Item2} FROM dbo.GovAssessmentSubmissions WHERE Id = @s", r => (Path: Str(r, 0), Name: Str(r, 1)), ("@s", submissionId))).FirstOrDefault();
            if (string.IsNullOrEmpty(f.Path)) return NotFound();
            var root = Path.GetFullPath(Root(_env.ContentRootPath));
            var full = Path.GetFullPath(Path.Combine(root, f.Path));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(full)) return NotFound();
            var ext = Path.GetExtension(full).ToLowerInvariant();
            var type = ext switch { ".pdf" => "application/pdf", ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", _ => "application/octet-stream" };
            return PhysicalFile(full, type, f.Name ?? Path.GetFileName(full));
        }

        // ================= helpers =================
        private Task LogAsync(int batchId, string action, string? note) =>
            ExecAsync("INSERT INTO dbo.GovAssessmentLogs (BatchRecordId, Action, Note, ActionBy) VALUES (@b, @a, @n, @u)", ("@b", batchId), ("@a", action), ("@n", note), ("@u", User.Identity?.Name));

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
