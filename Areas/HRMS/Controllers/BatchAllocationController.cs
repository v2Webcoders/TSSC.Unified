using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using QUIZAPP;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    [Authorize(Roles = "AssessmentTeam")]
    public class BatchAllocationController : Controller
    {
        private readonly AppdbContext _db;
        public BatchAllocationController(AppdbContext db) => _db = db;

        //public async Task<IActionResult> Index()
        //{
        //    ViewBag.Agencies = new SelectList(
        //        await _db.Agencies.Where(a => a.IsActive).ToListAsync(), "Id", "Name");

        //    var batches = await _db.Batches
        //        .Where(b => b.IsApproved)
        //        .Select(b => new BatchRow(
        //            b.Id, b.BatchCode, b.BatchType,
        //            b.Allocations.OrderByDescending(a => a.Id)
        //                .Select(a => a.Status).FirstOrDefault()))
        //        .ToListAsync();

        //    return View(batches);
        //}

        //[HttpPost, ValidateAntiForgeryToken]
        //public async Task<IActionResult> Allocate(int batchId, int agencyId)
        //{
        //    var allowed =
        //        await _db.Batches.AnyAsync(b => b.Id == batchId && b.IsApproved) &&
        //        await _db.Agencies.AnyAsync(a => a.Id == agencyId && a.IsActive) &&
        //        !await _db.AgencyAllocations.AnyAsync(a => a.BatchId == batchId &&
        //            a.Status != "Rejected" && a.Status != "Declined");

        //    if (!allowed) return BadRequest("This batch cannot be allocated.");

        //    _db.AgencyAllocations.Add(new AgencyAllocation
        //    {
        //        BatchId = batchId,
        //        AgencyId = agencyId,
        //        Status = "PendingVHApproval",
        //        AllocatedBy = User.FindFirstValue(ClaimTypes.NameIdentifier),
        //        AllocatedOn = DateTime.UtcNow
        //    });
        //    await _db.SaveChangesAsync();
        //    return RedirectToAction(nameof(Index));
        //}
    }

    public record BatchRow(int Id, string BatchCode, string BatchType, string? Status);
}
