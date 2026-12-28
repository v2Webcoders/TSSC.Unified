using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // View-only for CSRTeam and COETeam.
    [Area("HRMS")]
    [Authorize(Roles = "CSRTeam,COETeam")]
    public class CsrTrainingProgressController : Controller
    {
        private readonly AppdbContext _db;
        private readonly IWebHostEnvironment _env;
        public CsrTrainingProgressController(AppdbContext db, IWebHostEnvironment env) { _db = db; _env = env; }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var batches = await (from b in _db.Batches.AsNoTracking()
                                 where b.TemplateType == "CSR" && b.Status == "Approved"
                                 join t in _db.TPRegistrations on b.TPId equals t.Id into tj
                                 from t in tj.DefaultIfEmpty()
                                 join p in _db.AdminProjects on b.ProjectId equals p.ProjectId into pj
                                 from p in pj.DefaultIfEmpty()
                                 orderby b.StartDate descending
                                 select new
                                 {
                                     b.Id, b.BatchId, b.StartDate, b.EndDate, b.Status, b.TrainingCompletedOn,
                                     Tp = t != null ? t.OrganizationName : null,
                                     Project = p != null ? p.ProjectName : null
                                 }).ToListAsync();

            var subs = await _db.BatchWeeklySubmissions.AsNoTracking()
                .Select(s => new
                {
                    s.BatchRecordId, s.AttendanceFilePath, s.AttendanceTotalMarks, s.AttendancePresentMarks,
                    Photos = s.Media.Count(m => m.MediaType == "Photo")
                }).ToListAsync();

            var list = batches.Select(b =>
            {
                var mine = subs.Where(s => s.BatchRecordId == b.Id).ToList();
                var total = mine.Sum(s => s.AttendanceTotalMarks ?? 0);
                var present = mine.Sum(s => s.AttendancePresentMarks ?? 0);
                return new WeeklyBatchListItemVM
                {
                    BatchRecordId = b.Id, BatchCode = b.BatchId, ProjectName = b.Project, TpName = b.Tp,
                    StartDate = b.StartDate, EndDate = b.EndDate, Status = b.Status,
                    CompletedOn = b.TrainingCompletedOn,
                    TotalWeeks = WeeklyTrainingHelper.Weeks(b.StartDate, b.EndDate).Count,
                    CompleteWeeks = mine.Count(s => s.AttendanceFilePath != null && s.Photos > 0),
                    AttendancePct = total > 0 ? Math.Round(present * 100.0 / total, 1) : null
                };
            }).ToList();
            return View(list);
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var batch = await _db.Batches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id && b.TemplateType == "CSR");
            if (batch == null) return NotFound();

            var subs = await _db.BatchWeeklySubmissions.AsNoTracking().Include(s => s.Media)
                .Where(s => s.BatchRecordId == id).ToListAsync();

            ViewBag.Subs = subs;
            ViewBag.Batch = batch;
            ViewBag.Eligibility = await WeeklyTrainingHelper.LoadEligibilityAsync(_db, id);
            ViewBag.TpName = await _db.TPRegistrations.Where(t => t.Id == batch.TPId)
                .Select(t => t.OrganizationName).FirstOrDefaultAsync();
            ViewBag.ProjectName = await _db.AdminProjects.Where(p => p.ProjectId == batch.ProjectId)
                .Select(p => p.ProjectName).FirstOrDefaultAsync();
            return View(WeeklyTrainingHelper.Weeks(batch.StartDate, batch.EndDate));
        }

        [HttpGet]
        public async Task<IActionResult> Photo(int mediaId)
        {
            var m = await _db.BatchWeeklyMedia.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == mediaId && x.MediaType == "Photo");
            var full = m == null ? null : WeeklyTrainingHelper.Resolve(_env.ContentRootPath, m.FilePath);
            if (full == null) return NotFound();
            return PhysicalFile(full, m!.ContentType ?? "image/jpeg");
        }

        [HttpGet]
        public async Task<IActionResult> AttendanceFile(int submissionId)
        {
            var s = await _db.BatchWeeklySubmissions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == submissionId);
            var full = s == null ? null : WeeklyTrainingHelper.Resolve(_env.ContentRootPath, s.AttendanceFilePath);
            if (full == null) return NotFound();
            return PhysicalFile(full, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                s!.AttendanceFileName ?? "attendance.xlsx");
        }
    }
}
