using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System.Security.Claims;
using TSSC.Unified.Models;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // Assessment Team uploads marks / results for CSR batches after training is completed.
    [Area("HRMS")]
    [Authorize(Roles = "AssessmentTeam")]
    public class CsrAssessmentMarksController : Controller
    {
        private readonly AppdbContext _db;
        private readonly IWebHostEnvironment _env;
        public CsrAssessmentMarksController(AppdbContext db, IWebHostEnvironment env) { _db = db; _env = env; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        private static string UploadRoot(string contentRoot) => Path.Combine(contentRoot, "App_Data", "assessment-marks");

        // CSR batch, training completed
        private Task<Batch?> GetBatchAsync(int id, bool track = false)
        {
            var q = track ? _db.Batches.AsQueryable() : _db.Batches.AsNoTracking();
            return q.Where(AssessmentRules.Ready).FirstOrDefaultAsync(b => b.Id == id);
        }

        // Candidates a given attempt must contain:
        //   attempt 1  -> enrolled (eligible) candidates
        //   attempt n  -> candidates who failed or were absent in attempt n-1
        private async Task<List<(int cid, string key, string name)>> ExpectedAsync(int batchId, int attempt)
        {
            if (attempt == 1)
            {
                return (await _db.BatchCandidates.AsNoTracking()
                    .Where(x => x.BatchRecordId == batchId && x.Status == "Enrolled" && x.SourceCandidateId != null)
                    .OrderBy(x => x.SourceCandidateId)
                    .Select(x => new { x.CandidateId, x.SourceCandidateId, x.Candidate!.CandidateName }).ToListAsync())
                    .Select(x => (x.CandidateId, x.SourceCandidateId!, x.CandidateName)).ToList();
            }
            var failedIds = await _db.BatchAssessmentResults.AsNoTracking()
                .Where(r => r.BatchRecordId == batchId && r.AttemptNo == attempt - 1 && (r.Result == "Fail" || r.Result == "Absent"))
                .Select(r => r.CandidateId).ToListAsync();
            return (await _db.BatchCandidates.AsNoTracking()
                .Where(x => x.BatchRecordId == batchId && failedIds.Contains(x.CandidateId) && x.SourceCandidateId != null)
                .OrderBy(x => x.SourceCandidateId)
                .Select(x => new { x.CandidateId, x.SourceCandidateId, x.Candidate!.CandidateName }).ToListAsync())
                .Select(x => (x.CandidateId, x.SourceCandidateId!, x.CandidateName)).ToList();
        }

        private async Task<(int max, List<int> allowed)> AttemptsAsync(int batchId)
        {
            var max = await _db.BatchAssessmentResults.Where(r => r.BatchRecordId == batchId)
                .Select(r => (int?)r.AttemptNo).MaxAsync() ?? 0;
            // Only the latest attempt may be re-uploaded; a new attempt needs failed/absent candidates in the latest.
            var allowed = new List<int>();
            if (max == 0) allowed.Add(1);
            else
            {
                allowed.Add(max);
                var needAgain = await _db.BatchAssessmentResults.AnyAsync(r =>
                    r.BatchRecordId == batchId && r.AttemptNo == max && (r.Result == "Fail" || r.Result == "Absent"));
                if (needAgain) allowed.Add(max + 1);
            }
            return (max, allowed);
        }

        // ---------------- queue ----------------
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var agencies = await _db.AssessmentAgency.AsNoTracking()
                .Select(a => new { a.Id, Name = a.AgencyName }).ToListAsync();      // adjust property names

            var rows = await (from b in _db.Batches.AsNoTracking().Where(AssessmentRules.Ready)
                              join t in _db.TPRegistrations on b.TPId equals t.Id into tj from t in tj.DefaultIfEmpty()
                              join p in _db.AdminProjects on b.ProjectId equals p.ProjectId into pj from p in pj.DefaultIfEmpty()
                              orderby b.TrainingCompletedOn descending
                              select new { b.Id, b.BatchId, b.AssessmentAgencyRefId, b.AssessmentScheduledDate, b.TemplateType, b.AssessmentRoute, b.SidhConfirmedOn,
                                           Tp = t != null ? t.OrganizationName : null,
                                           Project = p != null ? p.ProjectName : null }).ToListAsync();

            var results = await _db.BatchAssessmentResults.AsNoTracking()
                .Select(r => new { r.BatchRecordId, r.CandidateId, r.AttemptNo, r.Result }).ToListAsync();

            var list = new List<MarksQueueItemVM>();
            foreach (var b in rows)
            {
                var mine = results.Where(r => r.BatchRecordId == b.Id).ToList();
                var latest = mine.GroupBy(r => r.CandidateId).Select(g => g.OrderByDescending(x => x.AttemptNo).First()).ToList();
                list.Add(new MarksQueueItemVM
                {
                    BatchRecordId = b.Id, BatchCode = b.BatchId, ProjectName = b.Project, TpName = b.Tp,
                    AgencyName = agencies.FirstOrDefault(a => a.Id == b.AssessmentAgencyRefId)?.Name,
                    ScheduledDate = b.AssessmentScheduledDate,
                    TemplateType = b.TemplateType, Route = b.AssessmentRoute, SidhConfirmed = b.SidhConfirmedOn.HasValue,
                    Eligible = await _db.BatchCandidates.CountAsync(x => x.BatchRecordId == b.Id && x.Status == "Enrolled"),
                    LatestAttempt = mine.Count == 0 ? 0 : mine.Max(x => x.AttemptNo),
                    Passed = latest.Count(x => x.Result == "Pass"),
                    Failed = latest.Count(x => x.Result == "Fail"),
                    Absent = latest.Count(x => x.Result == "Absent")
                });
            }
            return View(list);
        }

        // ---------------- upload page ----------------
        private async Task<AssessmentMarksVM> BuildAsync(Batch b, int attempt, List<WeeklyError>? errors = null, bool showAll = false)
        {
            var (max, allowed) = await AttemptsAsync(b.Id);
            var vm = new AssessmentMarksVM
            {
                BatchRecordId = b.Id, BatchCode = b.BatchId, ScheduledDate = b.AssessmentScheduledDate,
                BatchStart = b.StartDate, TemplateType = b.TemplateType, Route = b.AssessmentRoute,
                SidhConfirmedOn = b.SidhConfirmedOn, SidhReference = b.SidhReference, Attempt = attempt, AllowedAttempts = allowed, MaxAttempt = max,
                Errors = errors ?? new(),
                ProjectName = await _db.AdminProjects.Where(p => p.ProjectId == b.ProjectId).Select(p => p.ProjectName).FirstOrDefaultAsync(),
                TpName = await _db.TPRegistrations.Where(t => t.Id == b.TPId).Select(t => t.OrganizationName).FirstOrDefaultAsync(),
                AgencyName = await _db.AssessmentAgency.Where(a => a.Id == b.AssessmentAgencyRefId).Select(a => a.AgencyName).FirstOrDefaultAsync(), // adjust
                ShowAll = showAll
            };
            var expectedList = await ExpectedAsync(b.Id, attempt);
            vm.ExpectedCount = expectedList.Count;
            vm.ExpectedCandidates = expectedList.Select(e => (e.key, e.name)).ToList();

            var results = await _db.BatchAssessmentResults.AsNoTracking().Where(r => r.BatchRecordId == b.Id).ToListAsync();
            var cands = await _db.BatchCandidates.AsNoTracking().Where(x => x.BatchRecordId == b.Id)
                .OrderBy(x => x.SourceCandidateId)
                .Select(x => new { x.CandidateId, x.SourceCandidateId, x.Candidate!.CandidateName }).ToListAsync();
            vm.Candidates = cands.Where(c => results.Any(r => r.CandidateId == c.CandidateId)).Select(c => new MarksCandidateVM
            {
                SourceCandidateId = c.SourceCandidateId ?? "", CandidateName = c.CandidateName,
                Attempts = results.Where(r => r.CandidateId == c.CandidateId).OrderBy(r => r.AttemptNo)
                    .Select(r => new MarksAttemptCellVM
                    {
                        AttemptNo = r.AttemptNo, Result = r.Result, Theory = r.TheoryMarks, Practical = r.PracticalMarks,
                        Total = r.TotalMarks, AssessmentDate = r.AssessmentDate, Remarks = r.Remarks
                    }).ToList()
            }).ToList();

            vm.Uploads = await _db.BatchAssessmentUploads.AsNoTracking().Where(u => u.BatchRecordId == b.Id)
                .OrderByDescending(u => u.UploadedOn)
                .Select(u => new MarksUploadLogVM { Id = u.Id, AttemptNo = u.AttemptNo, FileName = u.FileName, RowCount = u.RowCount, UploadedOn = u.UploadedOn })
                .ToListAsync();
            return vm;
        }

        [HttpGet]
        public async Task<IActionResult> Upload(int id, int? attempt, bool all = false)
        {
            var b = await GetBatchAsync(id);
            if (b == null) return NotFound();
            var (_, allowed) = await AttemptsAsync(id);
            var a = attempt.HasValue && allowed.Contains(attempt.Value) ? attempt.Value : allowed.Last();
            return View(await BuildAsync(b, a, null, all));
        }

        [HttpGet]
        public async Task<IActionResult> DownloadTemplate(int id, int attempt)
        {
            var b = await GetBatchAsync(id);
            if (b == null) return NotFound();
            var (_, allowed) = await AttemptsAsync(id);
            if (!allowed.Contains(attempt)) return NotFound();

            var cands = (await ExpectedAsync(id, attempt)).Select(c => (c.key, c.name)).ToList();
            return File(AssessmentMarksHelper.GenerateTemplate(b.BatchId, attempt, cands),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Assessment_Marks_{b.BatchId}_Attempt{attempt}.xlsx");
        }

        [HttpPost, ValidateAntiForgeryToken]
        [RequestSizeLimit(8_000_000)]
        public async Task<IActionResult> Upload(int id, int attempt, IFormFile? file)
        {
            var b = await GetBatchAsync(id, track: true);
            if (b == null) return NotFound();
            var (max, allowed) = await AttemptsAsync(id);
            if (!allowed.Contains(attempt))
            {
                TempData["ErrorMessage"] = "That attempt is not available. Only the latest attempt can be uploaded again, and a new attempt needs failed or absent candidates.";
                return RedirectToAction(nameof(Upload), new { id });
            }

            var errors = new List<WeeklyError>();
            var fileError = await AssessmentMarksHelper.ValidateFileAsync(file);
            if (fileError != null)
            {
                errors.Add(new WeeklyError { Column = "File", Message = fileError });
                return View(await BuildAsync(b, attempt, errors));
            }

            var expected = await ExpectedAsync(id, attempt);
            if (expected.Count == 0)
            {
                errors.Add(new WeeklyError { Column = "File", Message = "No candidates are expected for this attempt." });
                return View(await BuildAsync(b, attempt, errors));
            }

            AssessmentMarksParseResult parsed;
            await using (var s = file!.OpenReadStream())
                parsed = AssessmentMarksHelper.Parse(s, b.BatchId, attempt, b.StartDate, expected.Select(e => (e.key, e.name)).ToList());
            if (!parsed.Success)
                return View(await BuildAsync(b, attempt, parsed.Errors));

            var byKey = expected.ToDictionary(e => e.key, e => e.cid, StringComparer.OrdinalIgnoreCase);
            var now = DateTime.UtcNow;
            string? savedPath = null;
            try
            {
                await using var tx = await _db.Database.BeginTransactionAsync();

                // replace this attempt's rows for the candidates in the file
                var cids = byKey.Values.ToList();
                var old = await _db.BatchAssessmentResults
                    .Where(r => r.BatchRecordId == id && r.AttemptNo == attempt && cids.Contains(r.CandidateId)).ToListAsync();
                _db.BatchAssessmentResults.RemoveRange(old);

                foreach (var row in parsed.Rows)
                    _db.BatchAssessmentResults.Add(new BatchAssessmentResult
                    {
                        BatchRecordId = id, CandidateId = byKey[row.CandidateKey], AttemptNo = attempt,
                        AssessmentDate = row.AssessmentDate, TheoryMarks = row.Theory, PracticalMarks = row.Practical,
                        TotalMarks = row.Total, Result = row.Result, Remarks = row.Remarks,
                        UploadedByUserId = UserId, UploadedOn = now
                    });

                // file kept for audit
                var rel = Path.Combine(id.ToString(), $"attempt{attempt}_{Guid.NewGuid():N}.xlsx");
                var full = Path.Combine(UploadRoot(_env.ContentRootPath), rel);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                await using (var fs = new FileStream(full, FileMode.CreateNew)) await file.CopyToAsync(fs);
                savedPath = full;
                _db.BatchAssessmentUploads.Add(new BatchAssessmentUpload
                {
                    BatchRecordId = id, AttemptNo = attempt, FileName = Path.GetFileName(file.FileName),
                    FilePath = rel.Replace('\\', '/'), RowCount = parsed.Rows.Count, UploadedByUserId = UserId, UploadedOn = now
                });

                await _db.SaveChangesAsync();

                // mirror the latest attempt onto the batch candidate rows (existing columns)
                var enrol = await _db.BatchCandidates.Where(x => x.BatchRecordId == id && cids.Contains(x.CandidateId)).ToListAsync();
                var latestRows = await _db.BatchAssessmentResults.AsNoTracking()
                    .Where(r => r.BatchRecordId == id && cids.Contains(r.CandidateId)).ToListAsync();
                foreach (var e in enrol)
                {
                    var l = latestRows.Where(r => r.CandidateId == e.CandidateId).OrderByDescending(r => r.AttemptNo).FirstOrDefault();
                    if (l == null) continue;
                    e.AssessmentStatus = l.Result;
                    e.AssessmentScore = l.TotalMarks;
                }
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch
            {
                if (savedPath != null && System.IO.File.Exists(savedPath)) System.IO.File.Delete(savedPath);
                _db.ChangeTracker.Clear();
                errors.Add(new WeeklyError { Column = "File", Message = "Could not save the marks. Please try again." });
                var b2 = await GetBatchAsync(id);
                return View(await BuildAsync(b2!, attempt, errors));
            }

            TempData["SuccessMessage"] = $"Attempt {attempt} saved for {parsed.Rows.Count} candidate(s).";
            return RedirectToAction(nameof(Upload), new { id, attempt });
        }

        // Paid batches on the SIDH route: the agency has put the results on SIDH; the Assessment Team confirms it here.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmSidh(int id, string? reference)
        {
            var b = await GetBatchAsync(id, track: true);
            if (b == null || b.TemplateType != "Paid" || b.AssessmentRoute != "SIDH") return NotFound();
            reference = reference?.Trim();
            if (string.IsNullOrEmpty(reference) || reference.Length > 100)
            {
                TempData["ErrorMessage"] = "Enter the SIDH reference (batch or job reference), up to 100 characters.";
                return RedirectToAction(nameof(Upload), new { id });
            }
            if (!await _db.BatchAssessmentResults.AnyAsync(r => r.BatchRecordId == id))
            {
                TempData["ErrorMessage"] = "Upload the marks first, then confirm the SIDH upload.";
                return RedirectToAction(nameof(Upload), new { id });
            }
            b.SidhConfirmedOn = DateTime.UtcNow; b.SidhConfirmedByUserId = UserId; b.SidhReference = reference;
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = "SIDH upload confirmed.";
            return RedirectToAction(nameof(Upload), new { id });
        }

        [HttpGet]
        public async Task<IActionResult> DownloadUpload(int uploadId)
        {
            var u = await _db.BatchAssessmentUploads.AsNoTracking().FirstOrDefaultAsync(x => x.Id == uploadId);
            if (u == null) return NotFound();
            var root = Path.GetFullPath(UploadRoot(_env.ContentRootPath));
            var full = Path.GetFullPath(Path.Combine(root, u.FilePath));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(full)) return NotFound();
            return PhysicalFile(full, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", u.FileName);
        }
    }
}
