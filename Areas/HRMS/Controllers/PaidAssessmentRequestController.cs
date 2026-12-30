using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System.Security.Claims;
using TSSC.Unified.Models;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // Philomena requests the assessment for a Paid batch once Finance has verified the payment,
    // and chooses the result route: SIDH (TSSC job roles) or Portal (Others - TSSC issues certificates).
    [Area("HRMS")]
    [Authorize(Roles = "PaidProgramsTeam")]
    public class PaidAssessmentRequestController : Controller
    {
        private readonly AppdbContext _db;
        public PaidAssessmentRequestController(AppdbContext db) { _db = db; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        // Paid, approved, training completed, payment verified
        private IQueryable<Batch> Eligible() =>
            _db.Batches.Where(b => b.TemplateType == "Paid" && b.Status == "Approved" && b.TrainingCompletedOn != null &&
                                   _db.BatchPayments.Any(p => p.BatchRecordId == b.Id && p.Status == "Verified"));

        [HttpGet]
        public async Task<IActionResult> Index(string? scope)
        {
            scope = scope is "requested" or "all" ? scope : "ready";

            var rows = await (from b in Eligible().AsNoTracking()
                              join t in _db.TPRegistrations on b.TPId equals t.Id into tj from t in tj.DefaultIfEmpty()
                              join p in _db.AdminProjects on b.ProjectId equals p.ProjectId into pj from p in pj.DefaultIfEmpty()
                              join j in _db.JobRoles on b.JobRoleId equals j.Id into jj from j in jj.DefaultIfEmpty()
                              orderby b.TrainingCompletedOn descending
                              select new
                              {
                                  b.Id, b.BatchId, b.TrainingCompletedOn, b.AssessmentRoute, b.AssessmentRequestedOn,
                                  b.AssessmentScheduledDate, b.SidhConfirmedOn,
                                  Tp = t != null ? t.OrganizationName : null,
                                  Project = p != null ? p.ProjectName : null,
                                  Job = j != null ? j.JobRoleTitle : null,
                                  Candidates = _db.BatchCandidates.Count(x => x.BatchRecordId == b.Id && x.Status == "Enrolled"),
                                  PaidVerified = _db.BatchPayments.Where(x => x.BatchRecordId == b.Id && x.Status == "Verified")
                                                      .Select(x => x.VerifiedOn).FirstOrDefault()
                              }).ToListAsync();

            var ids = rows.Select(r => r.Id).ToList();
            var results = await _db.BatchAssessmentResults.AsNoTracking().Where(r => ids.Contains(r.BatchRecordId))
                .Select(r => new { r.BatchRecordId, r.CandidateId, r.AttemptNo, r.Result }).ToListAsync();

            var items = rows.Select(r =>
            {
                var mine = results.Where(x => x.BatchRecordId == r.Id).ToList();
                var latest = mine.GroupBy(x => x.CandidateId).Select(g => g.OrderByDescending(x => x.AttemptNo).First()).ToList();
                return new PaidAssessmentItemVM
                {
                    BatchRecordId = r.Id, BatchCode = r.BatchId, ProjectName = r.Project, TpName = r.Tp, JobRoleName = r.Job,
                    Candidates = r.Candidates, TrainingCompletedOn = r.TrainingCompletedOn, PaymentVerifiedOn = r.PaidVerified,
                    Route = r.AssessmentRoute, RequestedOn = r.AssessmentRequestedOn, ScheduledDate = r.AssessmentScheduledDate,
                    LatestAttempt = mine.Count == 0 ? 0 : mine.Max(x => x.AttemptNo),
                    Passed = latest.Count(x => x.Result == "Pass"), Failed = latest.Count(x => x.Result != "Pass"),
                    SidhConfirmed = r.SidhConfirmedOn.HasValue
                };
            });

            items = scope switch
            {
                "requested" => items.Where(i => i.IsRequested),
                "all" => items,
                _ => items.Where(i => !i.IsRequested)
            };
            return View(new PaidAssessmentQueueVM { Scope = scope, Items = items.ToList() });
        }

        private async Task<PaidAssessmentRequestVM?> BuildAsync(int id, PaidAssessmentRequestVM? posted = null)
        {
            var b = await Eligible().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (b == null) return null;
            var vm = posted ?? new PaidAssessmentRequestVM { Route = b.AssessmentRoute, Remarks = b.AssessmentRequestRemarks };
            vm.BatchRecordId = b.Id; vm.BatchCode = b.BatchId; vm.TrainingCompletedOn = b.TrainingCompletedOn;
            vm.IsUpdate = b.AssessmentRequestedOn.HasValue;
            vm.Locked = b.AssessmentScheduledDate.HasValue;
            vm.ProjectName = await _db.AdminProjects.Where(p => p.ProjectId == b.ProjectId).Select(p => p.ProjectName).FirstOrDefaultAsync();
            vm.TpName = await _db.TPRegistrations.Where(t => t.Id == b.TPId).Select(t => t.OrganizationName).FirstOrDefaultAsync();
            vm.JobRoleName = await _db.JobRoles.Where(j => j.Id == b.JobRoleId).Select(j => j.JobRoleTitle).FirstOrDefaultAsync();
            vm.Candidates = await _db.BatchCandidates.CountAsync(x => x.BatchRecordId == id && x.Status == "Enrolled");
            vm.PaymentVerifiedOn = await _db.BatchPayments.Where(x => x.BatchRecordId == id && x.Status == "Verified").Select(x => x.VerifiedOn).FirstOrDefaultAsync();
            return vm;
        }

        [HttpGet]
        public async Task<IActionResult> RequestAssessment(int id)
        {
            var vm = await BuildAsync(id);
            return vm == null ? NotFound() : View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestAssessment(int id, PaidAssessmentRequestVM input)
        {
            var b = await Eligible().FirstOrDefaultAsync(x => x.Id == id);
            if (b == null) return NotFound();
            if (b.AssessmentScheduledDate.HasValue)
            {
                TempData["ErrorMessage"] = "The assessment is already scheduled, so the request can no longer be changed.";
                return RedirectToAction(nameof(Index), new { scope = "requested" });
            }
            if (input.Route != "SIDH" && input.Route != "Portal") ModelState.AddModelError(nameof(input.Route), "Choose SIDH or Portal.");
            if (await _db.BatchCandidates.CountAsync(x => x.BatchRecordId == id && x.Status == "Enrolled") == 0)
                ModelState.AddModelError("", "This batch has no enrolled candidates.");
            if (!ModelState.IsValid) return View(await BuildAsync(id, input));

            var first = !b.AssessmentRequestedOn.HasValue;
            b.AssessmentRoute = input.Route;
            b.AssessmentRequestRemarks = string.IsNullOrWhiteSpace(input.Remarks) ? null : input.Remarks.Trim();
            if (first) { b.AssessmentRequestedOn = DateTime.UtcNow; b.AssessmentRequestedByUserId = UserId; }
            await _db.SaveChangesAsync();

            TempData["SuccessMessage"] = first
                ? $"Assessment requested for {b.BatchId}. The Assessment Team can now schedule it."
                : $"Request updated for {b.BatchId}.";
            return RedirectToAction(nameof(Index), new { scope = "requested" });
        }
    }
}
