using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // PIA flow: Gov Projects Team assigns a registered TP, batch by batch, and approves or returns the TP's candidates.
    [Area("HRMS")]
    [Authorize(Roles = "GovProjectsTeam")]
    public class GovCandidateApprovalController : Controller
    {
        private readonly AppdbContext _db;
        public GovCandidateApprovalController(AppdbContext db) { _db = db; }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var vm = new PiaApprovalIndexVM { Batches = await PiaCandidateStore.BatchesAsync(_db) };
            vm.Tps = await _db.QueryAsync("SELECT Id, OrganizationName, OverallApprovalStatus, ApplicationUserId FROM dbo.TPRegistrations ORDER BY OrganizationName",
                r => new PiaTpOptionVM { Id = r.GetInt32(0), Name = r.GetString(1), Status = r.Str(2), HasLogin = !string.IsNullOrEmpty(r.Str(3)) });
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Assign(int batchId, int tpId)
        {
            var batch = (await PiaCandidateStore.BatchesAsync(_db, null, batchId)).FirstOrDefault();
            if (batch == null) return NotFound();
            var tp = (await _db.QueryAsync("SELECT OrganizationName FROM dbo.TPRegistrations WHERE Id = @id AND ApplicationUserId IS NOT NULL", r => r.GetString(0), ("@id", tpId))).FirstOrDefault();
            if (tp == null) { TempData["ErrorMessage"] = "Select a registered Training Partner that has a login."; return RedirectToAction(nameof(Index)); }
            if (batch.Pending + batch.Approved + batch.Returned > 0 && batch.TpId != tpId)
            { TempData["ErrorMessage"] = $"Batch {batch.BatchId} already has candidates, so its Training Partner cannot be changed."; return RedirectToAction(nameof(Index)); }

            await _db.ExecAsync("UPDATE dbo.Batches SET TPId = @t, UpdatedOn = SYSUTCDATETIME() WHERE Id = @b", ("@t", tpId), ("@b", batchId));
            await PiaCandidateStore.LogAsync(_db, batchId, "TP assigned", tp, User.Identity?.Name);
            TempData["SuccessMessage"] = $"Batch {batch.BatchId} assigned to {tp}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Batch(int id)
        {
            var b = (await PiaCandidateStore.BatchesAsync(_db, null, id)).FirstOrDefault();
            if (b == null) return NotFound();
            return View(new PiaBatchPageVM { Batch = b, Candidates = await PiaCandidateStore.CandidatesAsync(_db, id) });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Decide(int id, int[] linkIds, string decision, string? reason)
        {
            if ((await PiaCandidateStore.BatchesAsync(_db, null, id)).FirstOrDefault() == null) return NotFound();
            if (linkIds.Length == 0) { TempData["ErrorMessage"] = "Select at least one candidate."; return RedirectToAction(nameof(Batch), new { id }); }
            bool approve = decision == "approve";
            if (!approve && (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500))
            { TempData["ErrorMessage"] = "Enter the reason for returning (up to 500 characters)."; return RedirectToAction(nameof(Batch), new { id }); }

            int n = 0;
            await using (var tx = await _db.Database.BeginTransactionAsync())
            {
                foreach (var linkId in linkIds.Distinct())
                    n += await _db.ExecAsync(approve
                        ? "UPDATE dbo.BatchCandidates SET Status = 'Enrolled', Remarks = NULL, EnrollmentDate = SYSUTCDATETIME() WHERE Id = @l AND BatchRecordId = @b AND Status = 'Pending'"
                        : "UPDATE dbo.BatchCandidates SET Status = 'Returned', Remarks = @r WHERE Id = @l AND BatchRecordId = @b AND Status = 'Pending'",
                        ("@l", linkId), ("@b", id), ("@r", approve ? null : reason!.Trim()));
                await PiaCandidateStore.LogAsync(_db, id, approve ? "Approved" : "Returned", approve ? $"{n} candidate(s)" : $"{n} candidate(s): {reason!.Trim()}", User.Identity?.Name);
                await tx.CommitAsync();
            }
            TempData["SuccessMessage"] = $"{n} candidate(s) {(approve ? "approved" : "returned to the Training Partner")}.";
            return RedirectToAction(nameof(Batch), new { id });
        }
    }
}
