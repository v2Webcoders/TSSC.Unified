using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System.Security.Claims;
using TSSC.Unified.Models;
using TSSC.Unified.ViewModel;
using TSSC.Unified.Services;


namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // Vikram: approve / reject registered candidates and assign them to batches.
    [Area("HRMS")]
    [Authorize(Roles = "PaidTrainingOps")]
    public class PaidCandidateApprovalController : Controller
    {
        private static readonly string[] Statuses = { "Registered", "Approved", "Rejected", "Assigned" };
        private readonly AppdbContext _db;
        private readonly IWebHostEnvironment _env;
        public PaidCandidateApprovalController(AppdbContext db,IWebHostEnvironment env)
        {
            _db = db;
            _env = env;
        }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        // ---------------- List ----------------
        [HttpGet]
        public async Task<IActionResult> Index(int? projectId, int? tpId, string? status)
        {
            status = Statuses.Contains(status) ? status! : "Registered";
            var vm = new PaidCandidateApprovalVM { ProjectId = projectId, TpId = tpId, Status = status };

            vm.Projects = await (from p in _db.AdminProjects
                                 where p.ProjectTypeId == 2 &&
                                       _db.ProjectCandidateRegistrations.Any(r => r.AdminProjectId == p.ProjectId)
                                 orderby p.ProjectName
                                 select new ApprovalProjectOptionVM { ProjectId = p.ProjectId, ProjectName = p.ProjectName })
                                .ToListAsync();

            if (!projectId.HasValue || !vm.Projects.Any(p => p.ProjectId == projectId)) return View(vm);

            vm.Tps = await (from r in _db.ProjectCandidateRegistrations
                            where r.AdminProjectId == projectId
                            join t in _db.TPRegistrations on r.TpId equals t.Id
                            select new ApprovalTpOptionVM { TpId = t.Id, TpName = t.OrganizationName })
                           .Distinct().OrderBy(t => t.TpName).ToListAsync();

            if (!tpId.HasValue || !vm.Tps.Any(t => t.TpId == tpId)) return View(vm);

            var q = _db.ProjectCandidateRegistrations
                .Where(r => r.AdminProjectId == projectId && r.TpId == tpId);

            var counts = await q.GroupBy(r => r.Status).Select(g => new { g.Key, N = g.Count() }).ToListAsync();
            int C(string s) => counts.FirstOrDefault(c => c.Key == s)?.N ?? 0;
            vm.Registered = C("Registered"); vm.Approved = C("Approved");
            vm.Rejected = C("Rejected"); vm.Assigned = C("Assigned");

            vm.Rows = await q.Where(r => r.Status == status)
                .OrderBy(r => r.RegisteredOn).ThenBy(r => r.Id)
                .Select(r => new ApprovalRowVM
                {
                    RegistrationId = r.Id,
                    SourceCandidateId = r.SourceCandidateId ?? "",
                    CandidateName = r.Candidate!.CandidateName,
                    Mobile = r.Candidate.MobileNumber,
                    Email = r.Candidate.Email,
                    Gender = r.Candidate.Gender,
                    DOB = r.Candidate.DOB,
                    Qualification = r.Candidate.Qualification,
                    State = r.Candidate.State,
                    District = r.Candidate.District,
                    ProgramId = r.ProgramId,
                    TpRemarks = r.TpRemarks,
                    Status = r.Status,
                    ReviewRemarks = r.ReviewRemarks,
                    BatchId = r.Batch != null ? r.Batch.BatchId : null,
                    RegisteredOn = r.RegisteredOn,
                    HasDocument = r.DocumentPath != null,
                    DocumentName = r.DocumentOriginalName,

                }).ToListAsync();

            // Batches this TP can be assigned into: Paid, same project and TP, approved
            vm.Batches = await _db.Batches
                .Where(b => b.TemplateType == "Paid" && b.ProjectId == projectId &&
                            b.TPId == tpId && b.Status == "Approved")
                .OrderBy(b => b.StartDate)
                .Select(b => new ApprovalBatchOptionVM
                {
                    Id = b.Id,
                    BatchId = b.BatchId,
                    StartDate = b.StartDate,
                    EndDate = b.EndDate,
                    BatchSize = b.BatchSize,
                    Filled = _db.BatchCandidates.Count(x => x.BatchRecordId == b.Id)
                }).ToListAsync();

            return View(vm);
        }

        // ---------------- Approve ----------------
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Approve(int projectId, int tpId, List<int>? ids, string? remarks)
        {
            if (ids == null || ids.Count == 0) return Back(projectId, tpId, "Registered", error: "Select at least one candidate.");

            var regs = await GetRegsAsync(projectId, tpId, ids);
            var now = DateTime.UtcNow;
            var n = 0;
            foreach (var r in regs.Where(r => r.Status == "Registered"))
            {
                r.Status = "Approved";
                r.ReviewedOn = now;
                r.ReviewedByUserId = UserId;
                r.ReviewRemarks = Trim(remarks, 500);
                n++;
            }
            await _db.SaveChangesAsync();
            return Back(projectId, tpId, "Registered", ok: $"{n} candidate(s) approved.");
        }

        // ---------------- Reject ----------------
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Reject(int projectId, int tpId, List<int>? ids, string? remarks)
        {
            if (ids == null || ids.Count == 0) return Back(projectId, tpId, "Registered", error: "Select at least one candidate.");
            if (string.IsNullOrWhiteSpace(remarks)) return Back(projectId, tpId, "Registered", error: "Remarks are required to reject.");

            var regs = await GetRegsAsync(projectId, tpId, ids);
            var now = DateTime.UtcNow;
            var n = 0;
            foreach (var r in regs.Where(r => r.Status == "Registered" || r.Status == "Approved"))
            {
                r.Status = "Rejected";
                r.ReviewedOn = now;
                r.ReviewedByUserId = UserId;
                r.ReviewRemarks = Trim(remarks, 500);
                n++;
            }
            await _db.SaveChangesAsync();
            return Back(projectId, tpId, "Registered", ok: $"{n} candidate(s) rejected. The TP can correct and upload them again.");
        }

        // ---------------- Assign to batch (approves if still Registered) ----------------
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Assign(int projectId, int tpId, int batchRecordId, List<int>? ids, string? status)
        {
            var back = Statuses.Contains(status) ? status! : "Registered";
            if (ids == null || ids.Count == 0) return Back(projectId, tpId, back, error: "Select at least one candidate.");
            if (batchRecordId <= 0) return Back(projectId, tpId, back, error: "Select a batch.");

            await using var tx = await _db.Database.BeginTransactionAsync();

            var batch = await _db.Batches.FirstOrDefaultAsync(b => b.Id == batchRecordId);
            if (batch == null || batch.TemplateType != "Paid" || batch.ProjectId != projectId ||
                batch.TPId != tpId || batch.Status != "Approved")
                return Back(projectId, tpId, back, error: "Select an approved Paid batch of this training partner and project.");

            var regs = (await GetRegsAsync(projectId, tpId, ids))
                .Where(r => r.Status == "Registered" || r.Status == "Approved").ToList();
            if (regs.Count == 0) return Back(projectId, tpId, back, error: "No eligible candidates selected.");

            // Seats (counted inside the transaction)
            if (batch.BatchSize.HasValue)
            {
                var filled = await _db.BatchCandidates.CountAsync(x => x.BatchRecordId == batch.Id);
                var left = batch.BatchSize.Value - filled;
                if (regs.Count > left)
                    return Back(projectId, tpId, back,
                        error: $"Batch {batch.BatchId} has {Math.Max(left, 0)} seat(s) left, but {regs.Count} candidate(s) were selected.");
            }

            var candIds = regs.Select(r => r.CandidateId).ToList();
            var already = await _db.BatchCandidates
                .Where(x => x.BatchRecordId == batch.Id && candIds.Contains(x.CandidateId))
                .Select(x => x.CandidateId).ToListAsync();
            if (already.Any())
                return Back(projectId, tpId, back, error: "Some selected candidates are already in this batch.");

            var now = DateTime.UtcNow;
            foreach (var r in regs)
            {
                if (r.Status == "Registered")
                {
                    r.ReviewedOn = now;
                    r.ReviewedByUserId = UserId;
                }

                _db.BatchCandidates.Add(new BatchCandidate
                {
                    BatchRecordId = batch.Id,
                    CandidateId = r.CandidateId,
                    SourceCandidateId = r.SourceCandidateId,
                    ProgramId = r.ProgramId,
                    EnrollmentDate = now,
                    Status = "Enrolled",
                    CreatedOn = now
                });

                r.Status = "Assigned";
                r.BatchRecordId = batch.Id;
                r.AssignedOn = now;
                r.AssignedByUserId = UserId;
            }

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return Back(projectId, tpId, back, ok: $"{regs.Count} candidate(s) assigned to batch {batch.BatchId}.");
        }

        // ---------------- helpers ----------------
        private Task<List<ProjectCandidateRegistration>> GetRegsAsync(int projectId, int tpId, List<int> ids) =>
            _db.ProjectCandidateRegistrations
               .Where(r => r.AdminProjectId == projectId && r.TpId == tpId && ids.Contains(r.Id))
               .ToListAsync();

        private static string? Trim(string? s, int max)
        {
            s = s?.Trim();
            if (string.IsNullOrEmpty(s)) return null;
            return s.Length > max ? s[..max] : s;
        }

        private IActionResult Back(int projectId, int tpId, string status, string? ok = null, string? error = null)
        {
            if (ok != null) TempData["SuccessMessage"] = ok;
            if (error != null) TempData["ErrorMessage"] = error;
            return RedirectToAction(nameof(Index), new { projectId, tpId, status });
        }

        [HttpGet]
        public async Task<IActionResult> ViewDocument(int registrationId)
        {
            var reg = await _db.ProjectCandidateRegistrations.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == registrationId);
            var full = reg == null ? null : PaidDocumentStorage.Resolve(_env.ContentRootPath, reg.DocumentPath);
            if (full == null) return NotFound();

            Response.Headers["Content-Disposition"] = $"inline; filename=\"{Path.GetFileName(full)}\"";
            return PhysicalFile(full, reg!.DocumentContentType ?? "application/octet-stream");
        }

    }

}
