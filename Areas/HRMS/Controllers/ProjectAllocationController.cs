using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using QUIZAPP;
using TSSC.Unified.Models;
using System.Data;
using Microsoft.EntityFrameworkCore;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    [Area("HRMS")]
    [Authorize(Roles = "CSRTeam,PaidProgramsTeam")]
    public class ProjectAllocationController : Controller
    {
        private int[] AllowedTypeIds()
        {
            var ids = new List<int>();
            if (User.IsInRole("CSRTeam")) ids.Add(1);               // CSR projects
            if (User.IsInRole("PaidProgramsTeam")) ids.Add(2);      // Paid projects
            return ids.ToArray();
        }

        private readonly AppdbContext _db;
        public ProjectAllocationController(AppdbContext db) => _db = db;

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadLists();
            return View(new AllocationInput());
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(AllocationInput m)
        {
            if (m.EndDate < m.StartDate)
                ModelState.AddModelError("", "End date is before start date.");

            await using var tx = await _db.Database
                .BeginTransactionAsync(IsolationLevel.Serializable);

            if (ModelState.IsValid)
            {
                var allowed = AllowedTypeIds();
                var project = await _db.AdminProjects.FirstOrDefaultAsync(p =>
                p.ProjectId == m.ProjectId && p.IsActive &&
                p.ProjectApprovalStatus == "Approved" && allowed.Contains(p.ProjectTypeId));
                var tpOk = await _db.TPRegistrations.AnyAsync(t =>
                    t.Id == m.TpId && t.OverallApprovalStatus == "Approved");
                var exists = await _db.ProjectAllocation.AnyAsync(a =>
                    a.ProjectId == m.ProjectId && a.TpId == m.TpId);
                var used = await _db.ProjectAllocation
                    .Where(a => a.ProjectId == m.ProjectId && a.IsActive)
                    .SumAsync(a => a.Target);

                if (project is null || !tpOk)
                    ModelState.AddModelError("", "Invalid project or TP.");
                else if (exists)
                    ModelState.AddModelError("", "Project already allocated to this TP.");
                else if ((long)used + m.Target > project.TotalTarget)
                    ModelState.AddModelError("", $"Only {project.TotalTarget - used} target left.");
            }

            if (!ModelState.IsValid)
            {
                await LoadLists();
                return View(m);
            }

            _db.ProjectAllocation.Add(new ProjectAllocation
            {
                ProjectId = m.ProjectId,
                TpId = m.TpId,
                Target = m.Target,
                StartDate = m.StartDate!.Value,
                EndDate = m.EndDate!.Value,
                CreatedBy = User.FindFirstValue(ClaimTypes.NameIdentifier)!,
                CreatedOn = DateTime.UtcNow
            });
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            TempData["Msg"] = "Project allocated.";
            return RedirectToAction(nameof(Create));
        }

        private async Task LoadLists()
        {
            var allowed = AllowedTypeIds();
            ViewBag.Projects = new SelectList(await _db.AdminProjects
                .Where(p => p.IsActive && p.ProjectApprovalStatus == "Approved" && allowed.Contains(p.ProjectTypeId))
                .OrderBy(p => p.ProjectName)
                .Select(p => new { p.ProjectId, p.ProjectName })
                .ToListAsync(),
                "ProjectId", "ProjectName");

            ViewBag.Tps = new SelectList(await _db.TPRegistrations
                .Where(t => t.OverallApprovalStatus == "Approved")
                .OrderBy(t => t.OrganizationName)
                .Select(t => new { t.Id, t.OrganizationName })
                .ToListAsync(),
                "Id", "OrganizationName");
        }
        public record AllocationRow(int Id, string ProjectName, int ProjectTypeId, string TpName,
    int Target, DateTime StartDate, DateTime EndDate, bool IsActive);
        //[HttpGet]
        //public async Task<IActionResult> AllocationList() =>
        //    View(await _db.ProjectAllocation.AsNoTracking()
        //        .OrderByDescending(a => a.CreatedOn)
        //        .Select(a => new AllocationRow(a.Id, a.Project.ProjectName,
        //            a.Tp.OrganizationName, a.Target, a.StartDate, a.EndDate, a.IsActive))
        //        .ToListAsync());
        [HttpGet]
        public async Task<IActionResult> AllocationList()
        {
            var allowed = AllowedTypeIds();

            var allocations = await _db.ProjectAllocation
                .AsNoTracking()
                .Where(a => allowed.Contains(a.Project.ProjectTypeId))
                .OrderByDescending(a => a.CreatedOn)
                .Select(a => new AllocationRow(
                    a.Id,
                    a.Project.ProjectName,
                    a.Project.ProjectTypeId,   // new
                    a.Tp.OrganizationName,
                    a.Target,
                    a.StartDate,
                    a.EndDate,
                    a.IsActive))
                .ToListAsync();

            return View(allocations);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SetStatus(int id, bool active)
        {
            await using var tx = await _db.Database
                .BeginTransactionAsync(IsolationLevel.Serializable);

            var item = await _db.ProjectAllocation.Include(a => a.Project)
                .FirstOrDefaultAsync(a => a.Id == id);
            if (item is null) return NotFound();
            if (!AllowedTypeIds().Contains(item.Project.ProjectTypeId)) return Forbid();
            if (active)
            {
                var used = await _db.ProjectAllocation
                    .Where(a => a.ProjectId == item.ProjectId && a.IsActive && a.Id != id)
                    .SumAsync(a => a.Target);

                if ((long)used + item.Target > (item.Project.TotalTarget ?? 0))
                {
                    TempData["ErrorMessage"] = "Not enough target left to activate.";
                    return RedirectToAction(nameof(AllocationList));
                }
            }

            item.IsActive = active;
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            TempData["SuccessMessage"] = active ? "Allocation activated." : "Allocation deactivated.";
            return RedirectToAction(nameof(AllocationList));
        }
    }


}
