using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // Paid Programs team records the assessment fee per candidate for each Paid project.
    [Area("HRMS")]
    [Authorize(Roles = "PaidProgramsTeam")]
    public class PaidProjectFeesController : Controller
    {
        private readonly AppdbContext _db;
        public PaidProjectFeesController(AppdbContext db) { _db = db; }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var rows = await _db.AdminProjects.AsNoTracking()
                .Where(p => p.ProjectTypeId == 2 && p.IsActive)
                .OrderBy(p => p.ProjectName)
                .Select(p => new ProjectFeeRowVM
                {
                    ProjectId = p.ProjectId,
                    ProjectName = p.ProjectName,
                    ProjectCost = (decimal?)p.ProjectCost,
                    FeePerCandidate = p.AssessmentFeePerCandidate,
                    Target = p.TotalTarget ?? 0
                }).ToListAsync();
            return View(rows);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(int projectId, decimal? fee)
        {
            if (fee == null || fee <= 0 || fee > 1_000_000)
            {
                TempData["ErrorMessage"] = "Enter a fee between 1 and 10,00,000.";
                return RedirectToAction(nameof(Index));
            }
            var p = await _db.AdminProjects.FirstOrDefaultAsync(x => x.ProjectId == projectId && x.ProjectTypeId == 2);
            if (p == null) return NotFound();
            p.AssessmentFeePerCandidate = Math.Round(fee.Value, 2);
            await _db.SaveChangesAsync();
            TempData["SuccessMessage"] = $"Assessment fee saved for {p.ProjectName}. It applies to payments started from now on.";
            return RedirectToAction(nameof(Index));
        }
    }
}
