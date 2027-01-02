using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Models;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

// ASSUMPTION: same namespace as GovAssessmentController (Step 24). Change it if yours differs.
namespace TSSC.Unified.Areas.Agency.Controllers
{
    // Agency login: upload results of Paid batches scheduled with this agency, with attendance sheet and marks sheet.
    [Area("Agency")]
    [Authorize(Roles = "Agency")]
    public class AssessmentResultsController : Controller
    {
        private const long MaxDoc = 5 * 1024 * 1024;
        private readonly AppdbContext _db;
        private readonly IWebHostEnvironment _env;
        public AssessmentResultsController(AppdbContext db, IWebHostEnvironment env) { _db = db; _env = env; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        private Task<int?> AgencyIdAsync() =>
            _db.AssessmentAgency.AsNoTracking().Where(a => a.UserId == UserId && a.IsActive).Select(a => (int?)a.Id).FirstOrDefaultAsync();

        private async Task<AgencyResultRowVM> RowAsync(Batch b)
        {
            var last = await _db.AgencyResultSubmissions.AsNoTracking().Where(s => s.BatchRecordId == b.Id)
                .OrderByDescending(s => s.Id).FirstOrDefaultAsync();
            var next = await AgencyResultStore.NextAttemptAsync(_db, b.Id);
            var hasResults = await _db.BatchAssessmentResults.AnyAsync(r => r.BatchRecordId == b.Id);
            return new AgencyResultRowVM
            {
                BatchRecordId = b.Id, BatchCode = b.BatchId, ScheduledDate = b.AssessmentScheduledDate, NextAttempt = next,
                ProjectName = await _db.AdminProjects.Where(p => p.ProjectId == b.ProjectId).Select(p => p.ProjectName).FirstOrDefaultAsync(),
                State = last?.Status == "Submitted" ? "Submitted"
                      : last?.Status == "Returned" && next == last.AttemptNo ? "Returned"
                      : hasResults ? "Completed" : "To upload",
                ReturnRemarks = last?.Status == "Returned" ? last.ReturnRemarks : null
            };
        }

        private async Task<Batch?> OwnedAsync(int id)
        {
            var agency = await AgencyIdAsync();
            return agency == null ? null
                : await AgencyResultStore.Batches(_db).AsNoTracking().FirstOrDefaultAsync(b => b.Id == id && b.AssessmentAgencyRefId == agency.Value);
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var list = new List<AgencyResultRowVM>();
            var agency = await AgencyIdAsync();
            if (agency != null)
                foreach (var b in await AgencyResultStore.Batches(_db).AsNoTracking()
                             .Where(b => b.AssessmentAgencyRefId == agency.Value)
                             .OrderByDescending(b => b.AssessmentScheduledDate).ToListAsync())
                    list.Add(await RowAsync(b));
            return View(list);
        }

        [HttpGet]
        public async Task<IActionResult> Template(int id)
        {
            var b = await OwnedAsync(id);
            var next = b == null ? null : await AgencyResultStore.NextAttemptAsync(_db, id);
            if (b == null || next == null) return NotFound();
            var cands = (await AgencyResultStore.ExpectedAsync(_db, id, next.Value)).Select(c => (c.key, c.name)).ToList();
            return File(AssessmentMarksHelper.GenerateTemplate(b.BatchId, next.Value, cands),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Results_{b.BatchId}_Attempt{next}.xlsx");
        }

        [HttpGet]
        public async Task<IActionResult> Upload(int id)
        {
            var b = await OwnedAsync(id);
            if (b == null) return NotFound();
            return View(new AgencyResultUploadVM { Batch = await RowAsync(b) });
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
            var b = await OwnedAsync(id);
            if (b == null) return NotFound();
            var vm = new AgencyResultUploadVM { Batch = await RowAsync(b) };
            void Err(string col, string msg) => vm.Errors.Add(new WeeklyError { Column = col, Message = msg });

            if (vm.Batch.State == "Submitted") { Err("Batch", "Results are already waiting for the Assessment Team's review."); return View(vm); }
            var attempt = vm.Batch.NextAttempt;
            if (attempt == null) { Err("Batch", "All candidates of this batch already have a final result."); return View(vm); }

            var e1 = await AssessmentMarksHelper.ValidateFileAsync(resultFile); if (e1 != null) Err("Results file", e1);
            var e2 = await ValidateDocAsync(attendanceFile, "Attendance sheet"); if (e2 != null) Err("Attendance sheet", e2);
            var e3 = await ValidateDocAsync(marksSheetFile, "Marks sheet"); if (e3 != null) Err("Marks sheet", e3);
            if (vm.Errors.Count > 0) return View(vm);

            var expected = await AgencyResultStore.ExpectedAsync(_db, id, attempt.Value);
            if (expected.Count == 0) { Err("Batch", "No candidates are expected. Contact the Assessment Team."); return View(vm); }

            AssessmentMarksParseResult parsed;
            await using (var s = resultFile!.OpenReadStream())
                parsed = AssessmentMarksHelper.Parse(s, b.BatchId, attempt.Value, b.StartDate, expected.Select(e => (e.key, e.name)).ToList());
            if (!parsed.Success) { vm.Errors.AddRange(parsed.Errors); return View(vm); }

            var folder = Path.Combine(AgencyResultStore.Root(_env.ContentRootPath), id.ToString());
            Directory.CreateDirectory(folder);
            var saved = new List<string>();
            async Task<string> Save(IFormFile f, string prefix)
            {
                var name = $"{prefix}_{Guid.NewGuid():N}{Path.GetExtension(f.FileName).ToLowerInvariant()}";
                var full = Path.Combine(folder, name);
                await using var fs = new FileStream(full, FileMode.CreateNew);
                saved.Add(full);
                await f.CopyToAsync(fs);
                return $"{id}/{name}";
            }

            try
            {
                var res = await Save(resultFile, "result");
                var att = await Save(attendanceFile!, "attendance");
                var mks = await Save(marksSheetFile!, "marks");
                _db.AgencyResultSubmissions.Add(new AgencyResultSubmission
                {
                    BatchRecordId = id, AttemptNo = attempt.Value, AgencyRefId = b.AssessmentAgencyRefId!.Value, Status = "Submitted",
                    ResultFileName = Path.GetFileName(resultFile.FileName), ResultFilePath = res,
                    AttendanceFileName = Path.GetFileName(attendanceFile!.FileName), AttendanceFilePath = att,
                    MarksFileName = Path.GetFileName(marksSheetFile!.FileName), MarksFilePath = mks,
                    RowCount = parsed.Rows.Count,
                    PassCount = parsed.Rows.Count(r => r.Result == "Pass"),
                    FailCount = parsed.Rows.Count(r => r.Result == "Fail"),
                    AbsentCount = parsed.Rows.Count(r => r.Result == "Absent"),
                    SubmittedByUserId = UserId, SubmittedOn = DateTime.UtcNow
                });
                await _db.SaveChangesAsync();
            }
            catch
            {
                foreach (var f in saved) if (System.IO.File.Exists(f)) System.IO.File.Delete(f);
                Err("Save", "Could not submit the results. Please try again.");
                return View(vm);
            }

            TempData["SuccessMessage"] = $"Results submitted for batch {b.BatchId}. The Assessment Team will review them.";
            return RedirectToAction(nameof(Index));
        }
    }
}
