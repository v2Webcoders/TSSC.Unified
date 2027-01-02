using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QUIZAPP;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    [Area("HRMS")]
    [Authorize(Roles = "GovProjectsTeam")]
    public class GovGrievancesController : Controller
    {
        private readonly AppdbContext _db;
        public GovGrievancesController(AppdbContext db) { _db = db; }

        [HttpGet]
        public async Task<IActionResult> Index() =>
            View(new GovGrievancePageVM { Batches = await PiaCandidateStore.BatchesAsync(_db), Items = await GovTrainingStore.GrievancesAsync(_db, null), CanAct = true });

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Add(int batchId, string? raisedBy, string? name, string? subject, string? details)
        {
            if (!(await PiaCandidateStore.BatchesAsync(_db, null, batchId)).Any()) return NotFound();
            var error = await GovTrainingStore.AddGrievanceAsync(_db, batchId, raisedBy, name, subject, details, User.Identity?.Name);
            TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Complaint recorded.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Update(int id, string status, string? actionTaken)
        {
            actionTaken = actionTaken?.Trim();
            if (!GovTrainingStore.GrievanceStatuses.Contains(status) || actionTaken?.Length > 2000 || (status == "Closed" && string.IsNullOrEmpty(actionTaken)))
                TempData["ErrorMessage"] = "Enter the action taken before closing.";
            else
            {
                await _db.ExecAsync("UPDATE dbo.GovGrievances SET Status = @s, ActionTaken = @a, UpdatedBy = @u, UpdatedOn = SYSUTCDATETIME() WHERE Id = @id",
                    ("@s", status), ("@a", string.IsNullOrEmpty(actionTaken) ? null : actionTaken), ("@u", User.Identity?.Name), ("@id", id));
                TempData["SuccessMessage"] = "Complaint updated.";
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
