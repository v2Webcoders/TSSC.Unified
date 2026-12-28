using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using QUIZAPP;
using Microsoft.EntityFrameworkCore;

namespace TSSC.Unified.Areas.TP.Controllers
{
    [Area("TP")]
    [Authorize(Roles = "TrainingPartner")]
    public class TPProjectController : Controller
    {
        private readonly AppdbContext _db;
        public TPProjectController(AppdbContext db) => _db = db;

        public async Task<IActionResult> Index()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            var rows = await _db.ProjectAllocation.AsNoTracking()
            .Where(a => a.IsActive && a.Tp.ApplicationUserId == userId)
            .OrderByDescending(a => a.CreatedOn)
            .Select(a => new TPProjectRow(a.Id, a.ProjectId, a.Project.ProjectName,
                 a.Project.ProjectTypeId == 1 ? "CSR" : a.Project.ProjectTypeId == 2 ? "Paid" : null,
                a.Target, a.StartDate, a.EndDate))
            .ToListAsync();

            return View(rows);
        }

        public record TPProjectRow(int AllocationId, int ProjectId, string ProjectName,
        string? TemplateType, int Target, DateTime StartDate, DateTime EndDate);
    }
}
