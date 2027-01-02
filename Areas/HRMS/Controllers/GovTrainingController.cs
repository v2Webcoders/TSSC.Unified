using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // PIA flow: Gov Projects Team monitors attendance and evidence, and verifies training completion.
    [Area("HRMS")]
    [Authorize(Roles = "GovProjectsTeam")]
    public class GovTrainingController : Controller
    {
        private readonly AppdbContext _db;
        private readonly IWebHostEnvironment _env;
        public GovTrainingController(AppdbContext db, IWebHostEnvironment env) { _db = db; _env = env; }

        private async Task<PiaBatchVM?> BatchRowAsync(int id) => (await PiaCandidateStore.BatchesAsync(_db, null, id)).FirstOrDefault();

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var list = new List<GovTrainingListRowVM>();
            foreach (var b in (await PiaCandidateStore.BatchesAsync(_db)).Where(x => x.TpId.HasValue))
            {
                var p = await GovTrainingStore.PageAsync(_db, b);
                var marked = p.Candidates.Sum(c => c.Marked);
                list.Add(new GovTrainingListRowVM { Batch = b, Status = p.Status, AvgPct = marked == 0 ? null : Math.Round(p.Candidates.Sum(c => c.Present) * 100m / marked, 1) });
            }
            return View(list);
        }

        [HttpGet]
        public async Task<IActionResult> Batch(int id)
        {
            var b = await BatchRowAsync(id);
            return b == null ? NotFound() : View(await GovTrainingStore.PageAsync(_db, b));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Decide(int id, string decision, string? reason)
        {
            if (await BatchRowAsync(id) == null) return NotFound();
            bool approve = decision == "approve";
            reason = reason?.Trim();
            if (!approve && (string.IsNullOrEmpty(reason) || reason.Length > 500))
            { TempData["ErrorMessage"] = "Enter the reason for returning (up to 500 characters)."; return RedirectToAction(nameof(Batch), new { id }); }

            var n = approve
                ? await _db.ExecAsync("UPDATE dbo.Batches SET TrainingCompletedOn = SYSUTCDATETIME(), TrainingCompletedByUserId = @u, UpdatedOn = SYSUTCDATETIME() WHERE Id = @b AND TrainingSubmittedOn IS NOT NULL AND TrainingCompletedOn IS NULL",
                    ("@b", id), ("@u", User.FindFirstValue(ClaimTypes.NameIdentifier)))
                : await _db.ExecAsync("UPDATE dbo.Batches SET TrainingSubmittedOn = NULL, TrainingReturnRemarks = @r, UpdatedOn = SYSUTCDATETIME() WHERE Id = @b AND TrainingSubmittedOn IS NOT NULL AND TrainingCompletedOn IS NULL",
                    ("@b", id), ("@r", reason));
            if (n > 0) await PiaCandidateStore.LogAsync(_db, id, approve ? "Training approved" : "Training returned", approve ? null : reason, User.Identity?.Name);
            TempData[n > 0 ? "SuccessMessage" : "ErrorMessage"] = n == 0 ? "This batch is not waiting for verification."
                : approve ? "Training completion approved. The batch is ready for assessment." : "Returned to the Training Partner.";
            return RedirectToAction(nameof(Batch), new { id });
        }

        [HttpGet]
        public async Task<IActionResult> AttendanceFile(int id, int uploadId)
        {
            if (await BatchRowAsync(id) == null) return NotFound();
            var f = (await _db.QueryAsync("SELECT FilePath, FileName FROM dbo.BatchAttendanceUploads WHERE Id = @u AND BatchRecordId = @b",
                r => (Path: r.GetString(0), Name: r.GetString(1)), ("@u", uploadId), ("@b", id))).FirstOrDefault();
            var full = f.Path == null ? null : AttendanceFiles.Resolve(_env, f.Path);
            return full == null ? NotFound() : PhysicalFile(full, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", f.Name);
        }

        [HttpGet]
        public async Task<IActionResult> Photo(int id, int mediaId)
        {
            if (await BatchRowAsync(id) == null) return NotFound();
            var m = await _db.BatchWeeklyMedia.AsNoTracking().FirstOrDefaultAsync(x => x.Id == mediaId && x.MediaType == "Photo" && x.Submission!.BatchRecordId == id);
            var full = m == null ? null : WeeklyTrainingHelper.Resolve(_env.ContentRootPath, m.FilePath);
            return full == null ? NotFound() : PhysicalFile(full, m!.ContentType ?? "image/jpeg");
        }
    }
}
