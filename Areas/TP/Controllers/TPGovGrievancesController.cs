using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.TP.Controllers
{
    [Area("TP")]
    [Authorize(Roles = "TrainingPartner")]
    public class TPGovGrievancesController : Controller
    {
        private readonly AppdbContext _db;
        public TPGovGrievancesController(AppdbContext db) { _db = db; }

        private Task<int?> TpIdAsync()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            return _db.TPRegistrations.AsNoTracking().Where(t => t.ApplicationUserId == uid).Select(t => (int?)t.Id).FirstOrDefaultAsync();
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var tp = await TpIdAsync();
            if (tp == null) return Forbid();
            return View(new GovGrievancePageVM { Batches = await PiaCandidateStore.BatchesAsync(_db, tp), Items = await GovTrainingStore.GrievancesAsync(_db, tp) });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Add(int batchId, string? raisedBy, string? name, string? subject, string? details)
        {
            var tp = await TpIdAsync();
            if (tp == null || !(await PiaCandidateStore.BatchesAsync(_db, tp, batchId)).Any()) return NotFound();
            var error = await GovTrainingStore.AddGrievanceAsync(_db, batchId, raisedBy, name, subject, details, User.Identity?.Name);
            TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Complaint recorded.";
            return RedirectToAction(nameof(Index));
        }
    }
}
