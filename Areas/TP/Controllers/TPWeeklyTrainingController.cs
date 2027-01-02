using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System.Security.Claims;
using TSSC.Unified.Models;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.TP.Controllers
{
    // CSR batches only: weekly attendance (Excel), photos and video links.
    [Area("TP")]
    [Authorize(Roles = "TrainingPartner")]
    public class TPWeeklyTrainingController : Controller
    {
        private readonly AppdbContext _db;
        private readonly IWebHostEnvironment _env;
        public TPWeeklyTrainingController(AppdbContext db, IWebHostEnvironment env) { _db = db; _env = env; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        private async Task<int?> GetTpIdAsync()
        {
            var uid = UserId;
            return await _db.TPRegistrations.Where(t => t.ApplicationUserId == uid)
                .Select(t => (int?)t.Id).FirstOrDefaultAsync();
        }

        private async Task<Batch?> GetBatchAsync(int id, int tpId) =>
            await _db.Batches.FirstOrDefaultAsync(b => b.Id == id && b.TPId == tpId && b.TemplateType == "CSR");

        private async Task<List<(string id, string name)>> GetCandidatesAsync(int batchId) =>
            (await _db.BatchCandidates.AsNoTracking()
                .Where(x => x.BatchRecordId == batchId)
                .OrderBy(x => x.SourceCandidateId)
                .Select(x => new { x.SourceCandidateId, x.Candidate!.CandidateName })
                .ToListAsync())
            .Where(x => !string.IsNullOrWhiteSpace(x.SourceCandidateId))
            .Select(x => (x.SourceCandidateId!, x.CandidateName)).ToList();

        // ---------------- weeks list ----------------
        [HttpGet]
        public async Task<IActionResult> Index(int id)
        {
            var tpId = await GetTpIdAsync();
            if (!tpId.HasValue) return Forbid();
            var batch = await GetBatchAsync(id, tpId.Value);
            if (batch == null) return NotFound();

            var subs = await _db.BatchWeeklySubmissions.AsNoTracking()
                .Where(s => s.BatchRecordId == id)
                .Select(s => new
                {
                    s.Id, s.WeekNo, s.AttendanceFilePath, s.AttendanceTotalMarks, s.AttendancePresentMarks, s.UpdatedOn, s.SubmittedOn,
                    Photos = s.Media.Count(m => m.MediaType == "Photo"),
                    Videos = s.Media.Count(m => m.MediaType == "Video")
                }).ToListAsync();

            var vm = new WeeklyIndexVM
            {
                BatchRecordId = batch.Id,
                BatchCode = batch.BatchId,
                StartDate = batch.StartDate,
                EndDate = batch.EndDate,
                CandidateCount = await _db.BatchCandidates.CountAsync(x => x.BatchRecordId == id),
                ProjectName = await _db.AdminProjects.Where(p => p.ProjectId == batch.ProjectId)
                    .Select(p => p.ProjectName).FirstOrDefaultAsync()
            };

            foreach (var w in WeeklyTrainingHelper.Weeks(batch.StartDate, batch.EndDate))
            {
                var s = subs.FirstOrDefault(x => x.WeekNo == w.WeekNo);
                vm.Weeks.Add(new WeeklyRowVM
                {
                    WeekNo = w.WeekNo, Start = w.Start, End = w.End, IsOpen = w.IsOpen,
                    SubmissionId = s?.Id,
                    HasAttendance = s?.AttendanceFilePath != null,
                    AttendanceTotal = s?.AttendanceTotalMarks,
                    AttendancePresent = s?.AttendancePresentMarks,
                    PhotoCount = s?.Photos ?? 0,
                    VideoCount = s?.Videos ?? 0,
                    UpdatedOn = s?.UpdatedOn ?? s?.SubmittedOn
                });
            }
            var total = vm.Weeks.Sum(w => w.AttendanceTotal ?? 0);
            var present = vm.Weeks.Sum(w => w.AttendancePresent ?? 0);
            vm.OverallAttendancePct = total > 0 ? Math.Round(present * 100.0 / total, 1) : null;

            vm.CompletedOn = batch.TrainingCompletedOn;
            vm.CompletionRemarks = batch.TrainingCompletionRemarks;
            vm.AllWeeksComplete = vm.Weeks.All(w => w.IsComplete);
            vm.MissingWeeks = vm.Weeks.Where(w => !w.IsComplete).Select(w => w.WeekNo).ToList();
            //if (!vm.IsCompleted)
            //{
            //    if (DateTime.Today < batch.EndDate.Date)
            //        vm.CompleteBlockedReason = $"Training can be marked complete on or after the end date ({batch.EndDate:dd/MM/yyyy}).";
            //    else if (vm.CandidateCount == 0)
            //        vm.CompleteBlockedReason = "This batch has no candidates.";
            //    vm.CanComplete = vm.CompleteBlockedReason == null;
            //}
            if (!vm.IsCompleted)
            {
                if (vm.CandidateCount == 0)
                    vm.CompleteBlockedReason = "This batch has no candidates.";
                vm.CanComplete = vm.CompleteBlockedReason == null;
            }
            vm.Eligibility = await WeeklyTrainingHelper.LoadEligibilityAsync(_db, id);
            return View(vm);
        }

        // ---------------- one week ----------------
        private async Task<WeeklyWeekVM?> BuildWeekAsync(Batch batch, int week)
        {
            var w = WeeklyTrainingHelper.Weeks(batch.StartDate, batch.EndDate).FirstOrDefault(x => x.WeekNo == week);
            if (w == null) return null;

            var vm = new WeeklyWeekVM
            {
                BatchRecordId = batch.Id, BatchCode = batch.BatchId,
                WeekNo = w.WeekNo, Start = w.Start, End = w.End
            };
            var sub = await _db.BatchWeeklySubmissions.AsNoTracking().Include(s => s.Media)
                .FirstOrDefaultAsync(s => s.BatchRecordId == batch.Id && s.WeekNo == week);
            if (sub != null)
            {
                vm.SubmissionId = sub.Id;
                vm.AttendanceFileName = sub.AttendanceFileName;
                vm.AttendanceTotal = sub.AttendanceTotalMarks;
                vm.AttendancePresent = sub.AttendancePresentMarks;
                vm.Photos = sub.Media.Where(m => m.MediaType == "Photo").OrderBy(m => m.Id)
                    .Select(m => new WeeklyMediaVM { Id = m.Id, MediaType = "Photo", OriginalName = m.OriginalName }).ToList();
                vm.Videos = sub.Media.Where(m => m.MediaType == "Video").OrderBy(m => m.Id)
                    .Select(m => new WeeklyMediaVM { Id = m.Id, MediaType = "Video", Url = m.Url }).ToList();
                vm.VideoLinksText = string.Join("\n", vm.Videos.Select(v => v.Url));
            }
            return vm;
        }

        [HttpGet]
        public async Task<IActionResult> Week(int id, int week)
        {
            var tpId = await GetTpIdAsync();
            if (!tpId.HasValue) return Forbid();
            var batch = await GetBatchAsync(id, tpId.Value);
            if (batch == null) return NotFound();

            if (batch.TrainingCompletedOn.HasValue)
            {
                TempData["ErrorMessage"] = "Training is marked as completed. Weekly submissions are locked.";
                return RedirectToAction(nameof(Index), new { id });
            }

            var vm = await BuildWeekAsync(batch, week);
            if (vm == null) return NotFound();
            if (vm.Start.Date > DateTime.Today)
            {
                TempData["ErrorMessage"] = $"Week {week} starts on {vm.Start:dd/MM/yyyy}. It can be submitted from that date.";
                return RedirectToAction(nameof(Index), new { id });
            }
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> DownloadTemplate(int id, int week)
        {
            var tpId = await GetTpIdAsync();
            if (!tpId.HasValue) return Forbid();
            var batch = await GetBatchAsync(id, tpId.Value);
            if (batch == null) return NotFound();

            var w = WeeklyTrainingHelper.Weeks(batch.StartDate, batch.EndDate).FirstOrDefault(x => x.WeekNo == week);
            if (w == null) return NotFound();

            var cands = await GetCandidatesAsync(id);
            var bytes = WeeklyTrainingHelper.GenerateTemplate(batch.BatchId, w, cands);
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Attendance_{batch.BatchId}_Week{week}.xlsx");
        }

        // ---------------- save (overwrites what is supplied) ----------------
        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(70_000_000)]
        [RequestFormLimits(MultipartBodyLengthLimit = 70_000_000)]
        public async Task<IActionResult> Week(int id, int week, IFormFile? attendance,
            List<IFormFile>? photos, string? videoLinks)
        {
            var tpId = await GetTpIdAsync();
            if (!tpId.HasValue) return Forbid();
            var batch = await GetBatchAsync(id, tpId.Value);
            if (batch == null) return NotFound();

            var w = WeeklyTrainingHelper.Weeks(batch.StartDate, batch.EndDate).FirstOrDefault(x => x.WeekNo == week);
            if (w == null) return NotFound();
            if (!w.IsOpen)
            {
                TempData["ErrorMessage"] = $"Week {week} starts on {w.Start:dd/MM/yyyy}.";
                return RedirectToAction(nameof(Index), new { id });
            }
            if (batch.TrainingCompletedOn.HasValue)
            {
                TempData["ErrorMessage"] = "Training is marked as completed. Weekly submissions are locked.";
                return RedirectToAction(nameof(Index), new { id });
            }

            var vm = (await BuildWeekAsync(batch, week))!;
            var photoList = (photos ?? new()).Where(p => p.Length > 0).ToList();
            var hasAttendance = attendance != null && attendance.Length > 0;
            var (links, linkError) = WeeklyTrainingHelper.ParseLinks(videoLinks);
            var hasLinks = !string.IsNullOrWhiteSpace(videoLinks);
            vm.VideoLinksText = videoLinks ?? vm.VideoLinksText;

            void Err(string col, string msg) => vm.Errors.Add(new WeeklyError { Row = 0, Column = col, Message = msg });

            if (!hasAttendance && photoList.Count == 0 && !hasLinks)
            {
                Err("Week", "Choose an attendance file, photos or video links to submit.");
                return View(vm);
            }

            // ---- validate everything first (nothing is saved if anything fails) ----
            WeeklyAttendanceResult? att = null;
            if (hasAttendance)
            {
                var e = await WeeklyTrainingHelper.ValidateExcelFileAsync(attendance!);
                if (e != null) Err("Attendance", e);
                else
                {
                    var cands = await GetCandidatesAsync(id);
                    if (cands.Count == 0) Err("Attendance", "This batch has no candidates yet.");
                    else
                    {
                        await using var s = attendance!.OpenReadStream();
                        att = WeeklyTrainingHelper.ParseAttendance(s, batch.BatchId, w, cands);
                        vm.Errors.AddRange(att.Errors);
                    }
                }
            }
            if (photoList.Count > WeeklyTrainingHelper.MaxPhotos)
                Err("Photos", $"A maximum of {WeeklyTrainingHelper.MaxPhotos} photos is allowed per week.");
            else
                foreach (var p in photoList)
                {
                    var e = await WeeklyTrainingHelper.ValidatePhotoAsync(p);
                    if (e != null) Err("Photos", e);
                }
            if (linkError != null) Err("Video links", linkError);

            if (vm.Errors.Count > 0) return View(vm);

            // ---- save ----
            var savedNew = new List<string>();
            var toDelete = new List<string?>();
            try
            {
                await using var tx = await _db.Database.BeginTransactionAsync();
                var now = DateTime.UtcNow;

                var sub = await _db.BatchWeeklySubmissions.Include(s => s.Media).Include(s => s.CandidateMarks)
                    .FirstOrDefaultAsync(s => s.BatchRecordId == id && s.WeekNo == week);
                if (sub == null)
                {
                    sub = new BatchWeeklySubmission
                    {
                        BatchRecordId = id, WeekNo = week, WeekStart = w.Start, WeekEnd = w.End,
                        SubmittedOn = now, SubmittedByUserId = UserId
                    };
                    _db.BatchWeeklySubmissions.Add(sub);
                }
                else { sub.UpdatedOn = now; sub.UpdatedByUserId = UserId; }

                if (hasAttendance && att != null)
                {
                    toDelete.Add(sub.AttendanceFilePath);
                    var rel = await WeeklyTrainingHelper.SaveAsync(_env.ContentRootPath, id, week, attendance!);
                    savedNew.Add(rel);
                    sub.AttendanceFilePath = rel;
                    sub.AttendanceFileName = Path.GetFileName(attendance!.FileName);
                    sub.AttendanceTotalMarks = att.Total;
                    sub.AttendancePresentMarks = att.Present;
                    sub.AttendanceUploadedOn = now;

                    // per-candidate days (used for the 75% eligibility flag)
                    var idMap = await _db.BatchCandidates.AsNoTracking()
                        .Where(x => x.BatchRecordId == id && x.SourceCandidateId != null)
                        .Select(x => new { x.SourceCandidateId, x.CandidateId }).ToListAsync();
                    var byKey = idMap.ToDictionary(x => x.SourceCandidateId!, x => x.CandidateId, StringComparer.OrdinalIgnoreCase);

                    foreach (var old in sub.CandidateMarks.ToList()) _db.BatchWeeklyCandidateAttendance.Remove(old);
                    foreach (var (key, v) in att.PerCandidate)
                        if (byKey.TryGetValue(key, out var cid))
                            sub.CandidateMarks.Add(new BatchWeeklyCandidateAttendance
                            { CandidateId = cid, MarkedDays = v.Marked, PresentDays = v.Present });
                }

                if (photoList.Count > 0)
                {
                    foreach (var old in sub.Media.Where(m => m.MediaType == "Photo").ToList())
                    { toDelete.Add(old.FilePath); _db.BatchWeeklyMedia.Remove(old); }

                    foreach (var p in photoList)
                    {
                        var rel = await WeeklyTrainingHelper.SaveAsync(_env.ContentRootPath, id, week, p);
                        savedNew.Add(rel);
                        sub.Media.Add(new BatchWeeklyMedia
                        {
                            MediaType = "Photo", FilePath = rel,
                            OriginalName = Path.GetFileName(p.FileName),
                            ContentType = Path.GetExtension(p.FileName).ToLowerInvariant() == ".png" ? "image/png" : "image/jpeg",
                            UploadedOn = now
                        });
                    }
                }

                if (hasLinks)
                {
                    foreach (var old in sub.Media.Where(m => m.MediaType == "Video").ToList())
                        _db.BatchWeeklyMedia.Remove(old);
                    foreach (var u in links)
                        sub.Media.Add(new BatchWeeklyMedia { MediaType = "Video", Url = u, UploadedOn = now });
                }

                await _db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch
            {
                foreach (var f in savedNew) WeeklyTrainingHelper.Delete(_env.ContentRootPath, f);
                Err("Week", "Could not save. Please try again.");
                return View(await BuildWeekAsync(batch, week) is { } fresh ? Merge(fresh, vm) : vm);
            }

            foreach (var f in toDelete) WeeklyTrainingHelper.Delete(_env.ContentRootPath, f);
            TempData["SuccessMessage"] = $"Week {week} saved.";
            return RedirectToAction(nameof(Index), new { id });
        }

        private static WeeklyWeekVM Merge(WeeklyWeekVM fresh, WeeklyWeekVM old)
        { fresh.Errors = old.Errors; fresh.VideoLinksText = old.VideoLinksText; return fresh; }

        // ---------------- mark training completed ----------------
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Complete(int id, string? reason)
        {
            var tpId = await GetTpIdAsync();
            if (!tpId.HasValue) return Forbid();
            var batch = await GetBatchAsync(id, tpId.Value);
            if (batch == null) return NotFound();

            if (batch.TrainingCompletedOn.HasValue)
            {
                TempData["ErrorMessage"] = "Training is already marked as completed.";
                return RedirectToAction(nameof(Index), new { id });
            }
            if (!await _db.BatchCandidates.AnyAsync(x => x.BatchRecordId == id))
            {
                TempData["ErrorMessage"] = "This batch has no candidates.";
                return RedirectToAction(nameof(Index), new { id });
            }

            var weeks = WeeklyTrainingHelper.Weeks(batch.StartDate, batch.EndDate);
            var done = await _db.BatchWeeklySubmissions.AsNoTracking()
                .Where(s => s.BatchRecordId == id && s.AttendanceFilePath != null &&
                            s.Media.Any(m => m.MediaType == "Photo"))
                .Select(s => s.WeekNo).ToListAsync();
            var missing = weeks.Where(w => !done.Contains(w.WeekNo)).Select(w => w.WeekNo).ToList();
            var missingText = string.Join(", ", missing.Select(n => "Week " + n));

            reason = reason?.Trim();
            if (missing.Count > 0)
            {
                // Completion with missing weeks is allowed, but the TP must give a reason.
                if (string.IsNullOrWhiteSpace(reason))
                {
                    TempData["ErrorMessage"] = $"Weeks not complete: {missingText}. Enter a reason to complete the training anyway.";
                    return RedirectToAction(nameof(Index), new { id });
                }
                if (reason.Length > 500) reason = reason[..500];
                batch.TrainingCompletionRemarks = reason;
            }
            else batch.TrainingCompletionRemarks = null;

            batch.TrainingCompletedOn = DateTime.UtcNow;
            batch.TrainingCompletedByUserId = UserId;
            batch.UpdatedOn = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            TempData["SuccessMessage"] = "Training marked as completed.";

            var warnings = new List<string>();
            if (DateTime.Today < batch.EndDate.Date)
                warnings.Add($"Completed before the batch end date ({batch.EndDate:dd/MM/yyyy}).");
            if (missing.Count > 0)
                warnings.Add($"Weeks not complete: {missingText}.");
            if (warnings.Count > 0)
                TempData["WarningMessage"] = string.Join(" ", warnings);

            return RedirectToAction(nameof(Index), new { id });
        }
        //[HttpPost, ValidateAntiForgeryToken]
        //public async Task<IActionResult> Complete(int id, string? reason)
        //{
        //    var tpId = await GetTpIdAsync();
        //    if (!tpId.HasValue) return Forbid();
        //    var batch = await GetBatchAsync(id, tpId.Value);
        //    if (batch == null) return NotFound();

        //    if (batch.TrainingCompletedOn.HasValue)
        //    {
        //        TempData["ErrorMessage"] = "Training is already marked as completed.";
        //        return RedirectToAction(nameof(Index), new { id });
        //    }
        //    if (DateTime.Today < batch.EndDate.Date)
        //    {
        //        TempData["ErrorMessage"] = $"Training can be marked complete on or after {batch.EndDate:dd/MM/yyyy}.";
        //        return RedirectToAction(nameof(Index), new { id });
        //    }
        //    if (!await _db.BatchCandidates.AnyAsync(x => x.BatchRecordId == id))
        //    {
        //        TempData["ErrorMessage"] = "This batch has no candidates.";
        //        return RedirectToAction(nameof(Index), new { id });
        //    }

        //    var weeks = WeeklyTrainingHelper.Weeks(batch.StartDate, batch.EndDate);
        //    var done = await _db.BatchWeeklySubmissions.AsNoTracking()
        //        .Where(s => s.BatchRecordId == id && s.AttendanceFilePath != null &&
        //                    s.Media.Any(m => m.MediaType == "Photo"))
        //        .Select(s => s.WeekNo).ToListAsync();
        //    var missing = weeks.Where(w => !done.Contains(w.WeekNo)).Select(w => w.WeekNo).ToList();

        //    reason = reason?.Trim();
        //    if (missing.Count > 0)
        //    {
        //        // Completion with missing weeks is allowed, but the TP must give a reason.
        //        if (string.IsNullOrWhiteSpace(reason))
        //        {
        //            TempData["ErrorMessage"] = "Weeks not complete: " +
        //                string.Join(", ", missing.Select(n => "Week " + n)) + ". Enter a reason to complete the training anyway.";
        //            return RedirectToAction(nameof(Index), new { id });
        //        }
        //        if (reason.Length > 500) reason = reason[..500];
        //        batch.TrainingCompletionRemarks = reason;
        //    }
        //    else batch.TrainingCompletionRemarks = null;

        //    batch.TrainingCompletedOn = DateTime.UtcNow;
        //    batch.TrainingCompletedByUserId = UserId;
        //    batch.UpdatedOn = DateTime.UtcNow;
        //    await _db.SaveChangesAsync();

        //    TempData["SuccessMessage"] = "Training marked as completed.";
        //    return RedirectToAction(nameof(Index), new { id });
        //}

        // ---------------- files ----------------
        [HttpGet]
        public async Task<IActionResult> Photo(int mediaId)
        {
            var tpId = await GetTpIdAsync();
            if (!tpId.HasValue) return Forbid();
            var m = await _db.BatchWeeklyMedia.AsNoTracking()
                .Include(x => x.Submission).ThenInclude(s => s!.Batch)
                .FirstOrDefaultAsync(x => x.Id == mediaId && x.MediaType == "Photo" && x.Submission!.Batch!.TPId == tpId.Value);
            var full = m == null ? null : WeeklyTrainingHelper.Resolve(_env.ContentRootPath, m.FilePath);
            if (full == null) return NotFound();
            return PhysicalFile(full, m!.ContentType ?? "image/jpeg");
        }

        [HttpGet]
        public async Task<IActionResult> AttendanceFile(int submissionId)
        {
            var tpId = await GetTpIdAsync();
            if (!tpId.HasValue) return Forbid();
            var s = await _db.BatchWeeklySubmissions.AsNoTracking().Include(x => x.Batch)
                .FirstOrDefaultAsync(x => x.Id == submissionId && x.Batch!.TPId == tpId.Value);
            var full = s == null ? null : WeeklyTrainingHelper.Resolve(_env.ContentRootPath, s.AttendanceFilePath);
            if (full == null) return NotFound();
            return PhysicalFile(full, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                s!.AttendanceFileName ?? "attendance.xlsx");
        }
    }
}
