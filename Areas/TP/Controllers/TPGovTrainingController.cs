using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Models;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.TP.Controllers
{
    // PIA flow: trainer, daily attendance (same Excel and parser as Paid/CSR), weekly evidence, completion.
    [Area("TP")]
    [Authorize(Roles = "TrainingPartner")]
    public class TPGovTrainingController : Controller
    {
        private readonly AppdbContext _db;
        private readonly IWebHostEnvironment _env;
        private readonly IAttendanceImportService _attendance;
        public TPGovTrainingController(AppdbContext db, IWebHostEnvironment env, IAttendanceImportService attendance) { _db = db; _env = env; _attendance = attendance; }

        // *** REPLACE with the AttendanceRoot line from your TP controller, so files are saved in the same place ***
        private string AttendanceRoot => Path.Combine(_env.ContentRootPath, "App_Data", "batch-attendance");

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        private async Task<PiaBatchVM?> MyBatchAsync(int id)
        {
            var tp = await _db.TPRegistrations.AsNoTracking().Where(t => t.ApplicationUserId == UserId).Select(t => (int?)t.Id).FirstOrDefaultAsync();
            return tp == null ? null : (await PiaCandidateStore.BatchesAsync(_db, tp, id)).FirstOrDefault();
        }

        private IActionResult Back(int id, string message, bool ok = false)
        {
            TempData[ok ? "SuccessMessage" : "ErrorMessage"] = message;
            return RedirectToAction(nameof(Batch), new { id });
        }

        private async Task<GovTrainingPageVM> PageAsync(PiaBatchVM b)
        {
            var vm = await GovTrainingStore.PageAsync(_db, b);
            vm.Trainers = await _db.QueryAsync(@"SELECT t.Id, t.CandidateName, j.JobRoleTitle, t.Status FROM dbo.TrainerRegistration t
                    LEFT JOIN dbo.JobRoles j ON j.Id = t.JobRoleId WHERE t.TPId = @tp AND ISNULL(t.IsActive, 0) = 1 ORDER BY t.CandidateName",
                r => new GovTrainerOptionVM { Id = r.GetInt32(0), Name = r.Str(1) ?? "", JobRole = r.Str(2), Status = r.Str(3) }, ("@tp", b.TpId));
            return vm;
        }

        // open = not submitted and not approved
        private async Task<bool> IsOpenAsync(int id) =>
            (await _db.QueryAsync("SELECT Id FROM dbo.Batches WHERE Id = @b AND TrainingSubmittedOn IS NULL AND TrainingCompletedOn IS NULL", r => r.GetInt32(0), ("@b", id))).Any();

        [HttpGet]
        public async Task<IActionResult> Batch(int id)
        {
            var b = await MyBatchAsync(id);
            return b == null ? NotFound() : View(await PageAsync(b));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Trainer(int id, int trainerId)
        {
            var b = await MyBatchAsync(id);
            if (b == null) return NotFound();
            if (!await IsOpenAsync(id)) return Back(id, "Training is submitted and cannot be changed.");
            var n = await _db.ExecAsync(@"UPDATE dbo.Batches SET TrainerRegistrationId = @t, UpdatedOn = SYSUTCDATETIME() WHERE Id = @b
                    AND EXISTS (SELECT 1 FROM dbo.TrainerRegistration WHERE Id = @t AND TPId = @tp AND ISNULL(IsActive, 0) = 1)",
                ("@b", id), ("@t", trainerId), ("@tp", b.TpId));
            return Back(id, n > 0 ? "Trainer saved." : "Select one of your active trainers.", n > 0);
        }

        // ================= attendance =================
        private async Task<List<(int Id, string Key, string Name)>> EnrolledAsync(int batchId) =>
            await _db.QueryAsync(@"SELECT bc.Id, bc.SourceCandidateId, c.CandidateName FROM dbo.BatchCandidates bc JOIN dbo.Candidates c ON c.Id = bc.CandidateId
                    WHERE bc.BatchRecordId = @b AND bc.Status = 'Enrolled' AND bc.SourceCandidateId IS NOT NULL ORDER BY bc.SourceCandidateId",
                r => (r.GetInt32(0), r.GetString(1), r.Str(2) ?? ""), ("@b", batchId));

        [HttpGet]
        public async Task<IActionResult> Template(int id)
        {
            var b = await MyBatchAsync(id);
            if (b == null || !b.StartDate.HasValue || !b.EndDate.HasValue) return NotFound();
            var cands = await EnrolledAsync(id);
            if (cands.Count == 0) return Back(id, "No approved candidates.");
            var bytes = _attendance.GenerateTemplate(b.BatchId, b.StartDate.Value, b.EndDate.Value, cands.Select(c => (c.Key, c.Name)).ToList());
            if (bytes == null) return Back(id, "The batch period is too long for one template.");
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Attendance_{b.BatchId}.xlsx");
        }

        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(11 * 1024 * 1024)]
        public async Task<IActionResult> Upload(int id, IFormFile? file)
        {
            var b = await MyBatchAsync(id);
            if (b == null || !b.StartDate.HasValue || !b.EndDate.HasValue) return NotFound();
            if (!await IsOpenAsync(id)) return Back(id, "Training is submitted. Attendance can no longer be changed.");
            if (file == null || file.Length == 0 || !string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase) || file.Length > 10 * 1024 * 1024)
                return Back(id, "Select an .xlsx attendance file of up to 10 MB.");

            var cands = await EnrolledAsync(id);
            if (cands.Count == 0) return Back(id, "No approved candidates.");
            var enrolled = cands.GroupBy(c => c.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => (g.First().Id, g.First().Name), StringComparer.OrdinalIgnoreCase);

            var parse = _attendance.Parse(file, b.BatchId, b.StartDate.Value, b.EndDate.Value, enrolled);
            var errors = parse.Errors.Select(e => GovTrainingStore.ErrorText(e)).ToList();
            if (parse.Success && parse.Rows.Any(r => r.Date > DateTime.Today)) errors.Add("Attendance cannot be marked for a future date.");
            if (errors.Count > 0 || !parse.Success)
            {
                var vm = await PageAsync(b);
                vm.Errors = errors.Count > 0 ? errors : new List<string> { "No attendance found in the file." };
                return View(nameof(Batch), vm);
            }

            var folder = Path.Combine(AttendanceRoot, id.ToString());
            Directory.CreateDirectory(folder);
            var stored = $"{Guid.NewGuid():N}.xlsx";
            var fullPath = Path.Combine(folder, stored);
            var relative = $"batch-attendance/{id}/{stored}";

            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                await using (var fs = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write)) await file.CopyToAsync(fs);
                if (AttendanceFiles.Resolve(_env, relative) == null)
                    throw new InvalidOperationException("AttendanceRoot in TPGovTrainingController does not match your attendance file folder.");

                // same behaviour as Paid/CSR: the new file replaces the batch attendance, history is kept
                await _db.ExecAsync("DELETE FROM dbo.BatchAttendance WHERE BatchRecordId = @b", ("@b", id));
                await _db.ExecAsync("UPDATE dbo.BatchAttendanceUploads SET IsCurrent = 0 WHERE BatchRecordId = @b", ("@b", id));
                var uploadId = (await _db.QueryAsync(@"INSERT INTO dbo.BatchAttendanceUploads (BatchRecordId, FileName, FilePath, UploadedOn, UploadedBy, UploadedByUserId, TotalRows, MarkedRows, IsCurrent)
                        OUTPUT INSERTED.Id VALUES (@b, @n, @p, SYSUTCDATETIME(), @u, @uid, @total, @marked, 1)",
                    r => r.GetInt32(0), ("@b", id), ("@n", Path.GetFileName(file.FileName)), ("@p", relative), ("@u", User.Identity?.Name), ("@uid", UserId),
                    ("@total", parse.TotalRows), ("@marked", parse.Rows.Count))).First();

                foreach (var row in parse.Rows)
                    await _db.ExecAsync(@"INSERT INTO dbo.BatchAttendance (BatchRecordId, BatchCandidateId, UploadId, AttendanceDate, Status, InTime, OutTime, Remarks)
                            VALUES (@b, @c, @u, @d, @s, @i, @o, @r)",
                        ("@b", id), ("@c", row.BatchCandidateId), ("@u", uploadId), ("@d", row.Date), ("@s", row.Status), ("@i", row.InTime), ("@o", row.OutTime), ("@r", row.Remarks));
                await tx.CommitAsync();
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                if (System.IO.File.Exists(fullPath)) System.IO.File.Delete(fullPath);
                return Back(id, "Nothing was saved. " + ex.Message);
            }
            return Back(id, $"Attendance uploaded: {parse.Rows.Count} marked entries" + (parse.Unmarked > 0 ? $" ({parse.Unmarked} unmarked rows skipped)." : "."), true);
        }

        [HttpGet]
        public async Task<IActionResult> AttendanceFile(int id, int uploadId)
        {
            if (await MyBatchAsync(id) == null) return NotFound();
            var f = (await _db.QueryAsync("SELECT FilePath, FileName FROM dbo.BatchAttendanceUploads WHERE Id = @u AND BatchRecordId = @b",
                r => (Path: r.GetString(0), Name: r.GetString(1)), ("@u", uploadId), ("@b", id))).FirstOrDefault();
            var full = f.Path == null ? null : AttendanceFiles.Resolve(_env, f.Path);
            return full == null ? NotFound() : PhysicalFile(full, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", f.Name);
        }

        // ================= weekly evidence (same tables as CSR) =================
        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(60 * 1024 * 1024)]
        public async Task<IActionResult> Evidence(int id, int week, List<IFormFile>? photos, string? videoLinks)
        {
            var b = await MyBatchAsync(id);
            if (b == null || !b.StartDate.HasValue || !b.EndDate.HasValue) return NotFound();
            if (!await IsOpenAsync(id)) return Back(id, "Training is submitted. Evidence can no longer be changed.");
            var w = WeeklyTrainingHelper.Weeks(b.StartDate.Value, b.EndDate.Value).FirstOrDefault(x => x.WeekNo == week);
            if (w == null || !w.IsOpen) return Back(id, "Select a week that has started.");

            var list = (photos ?? new()).Where(p => p.Length > 0).ToList();
            var (links, linkError) = WeeklyTrainingHelper.ParseLinks(videoLinks);
            if (linkError != null) return Back(id, linkError);
            if (list.Count == 0 && links.Count == 0) return Back(id, "Choose photos or enter video links.");
            foreach (var p in list)
                if (await WeeklyTrainingHelper.ValidatePhotoAsync(p) is string problem) return Back(id, problem);

            var sub = await _db.BatchWeeklySubmissions.Include(s => s.Media).FirstOrDefaultAsync(s => s.BatchRecordId == id && s.WeekNo == week);
            if (sub == null)
            {
                sub = new BatchWeeklySubmission { BatchRecordId = id, WeekNo = week, WeekStart = w.Start, WeekEnd = w.End, SubmittedOn = DateTime.UtcNow, SubmittedByUserId = UserId };
                _db.BatchWeeklySubmissions.Add(sub);
            }
            else { sub.UpdatedOn = DateTime.UtcNow; sub.UpdatedByUserId = UserId; }

            if (sub.Media.Count(m => m.MediaType == "Photo") + list.Count > WeeklyTrainingHelper.MaxPhotos)
                return Back(id, $"A maximum of {WeeklyTrainingHelper.MaxPhotos} photos is allowed per week.");
            foreach (var p in list)
            {
                var rel = await WeeklyTrainingHelper.SaveAsync(_env.ContentRootPath, id, week, p);
                sub.Media.Add(new BatchWeeklyMedia { MediaType = "Photo", FilePath = rel, OriginalName = Path.GetFileName(p.FileName),
                    ContentType = Path.GetExtension(p.FileName).ToLowerInvariant() == ".png" ? "image/png" : "image/jpeg", UploadedOn = DateTime.UtcNow });
            }
            if (links.Count > 0)
            {
                foreach (var old in sub.Media.Where(m => m.MediaType == "Video").ToList()) _db.BatchWeeklyMedia.Remove(old);
                foreach (var u in links) sub.Media.Add(new BatchWeeklyMedia { MediaType = "Video", Url = u, UploadedOn = DateTime.UtcNow });
            }
            await _db.SaveChangesAsync();
            return Back(id, $"Week {week} evidence saved.", true);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteMedia(int id, int mediaId)
        {
            if (await MyBatchAsync(id) == null) return NotFound();
            if (!await IsOpenAsync(id)) return Back(id, "Evidence can no longer be changed.");
            var m = await _db.BatchWeeklyMedia.FirstOrDefaultAsync(x => x.Id == mediaId && x.Submission!.BatchRecordId == id);
            if (m == null) return NotFound();
            _db.BatchWeeklyMedia.Remove(m);
            await _db.SaveChangesAsync();
            WeeklyTrainingHelper.Delete(_env.ContentRootPath, m.FilePath);
            return Back(id, "Removed.", true);
        }

        [HttpGet]
        public async Task<IActionResult> Photo(int id, int mediaId)
        {
            if (await MyBatchAsync(id) == null) return NotFound();
            var m = await _db.BatchWeeklyMedia.AsNoTracking().FirstOrDefaultAsync(x => x.Id == mediaId && x.MediaType == "Photo" && x.Submission!.BatchRecordId == id);
            var full = m == null ? null : WeeklyTrainingHelper.Resolve(_env.ContentRootPath, m.FilePath);
            return full == null ? NotFound() : PhysicalFile(full, m!.ContentType ?? "image/jpeg");
        }

        // ================= completion =================
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Submit(int id, string? remarks)
        {
            var b = await MyBatchAsync(id);
            if (b == null) return NotFound();
            var vm = await GovTrainingStore.PageAsync(_db, b);
            remarks = remarks?.Trim();
            if (!vm.IsOpen) return Back(id, "Training is already submitted.");
            if (b.EndDate.HasValue && DateTime.Today < b.EndDate.Value.Date) return Back(id, $"Completion can be submitted on or after {b.EndDate:dd/MM/yyyy}.");
            if (!vm.Uploads.Any(u => u.IsCurrent)) return Back(id, "Upload attendance before submitting.");
            if (b.Pending > 0) return Back(id, "Some candidates are still pending approval.");
            if (vm.MissingWeeks.Count > 0 && string.IsNullOrEmpty(remarks))
                return Back(id, "No photos for week(s) " + string.Join(", ", vm.MissingWeeks) + ". Enter a reason to submit anyway.");
            if (remarks?.Length > 500) remarks = remarks[..500];

            await _db.ExecAsync(@"UPDATE dbo.Batches SET TrainingSubmittedOn = SYSUTCDATETIME(), TrainingCompletionRemarks = @r, TrainingReturnRemarks = NULL, UpdatedOn = SYSUTCDATETIME()
                    WHERE Id = @b AND TrainingSubmittedOn IS NULL", ("@b", id), ("@r", string.IsNullOrEmpty(remarks) ? null : remarks));
            await PiaCandidateStore.LogAsync(_db, id, "Training submitted", remarks, User.Identity?.Name);
            return Back(id, "Training submitted to the Gov Projects Team.", true);
        }
    }
}
