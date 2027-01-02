using System.Data;
using System.Data.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Models;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // Government (PIA) stage 8: milestone claims -> Finance validation -> client submission -> fund releases -> reconciliation -> project closure.
    //   PIATeam prepares and submits claims; Finance validates, records releases and reconciles; PIAHead closes the project.
    [Area("HRMS")]
    [Authorize(Roles = "GovProjectsTeam,PIATeam,FinanceGov,PIAHead,Admin")]
    public class GovClaimsController : Controller
    {
        private readonly AppdbContext _db;
        private readonly IWebHostEnvironment _env;
        public GovClaimsController(AppdbContext db, IWebHostEnvironment env) { _db = db; _env = env; }

        private static readonly int[] GovTypes = { 3, 4, 5 };
        private string? Me => User.Identity?.Name;
        private static string TypeLabel(int id) => id switch { 4 => "Government - State", 5 => "Government - Central", _ => "Government" };

        // ================= list =================
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var projects = await (from s in _db.GovProjectSetups.AsNoTracking()
                                  join p in _db.AdminProjects.AsNoTracking() on s.ProjectId equals p.ProjectId
                                  where s.Status == "Ready" && p.IsActive && GovTypes.Contains(p.ProjectTypeId)
                                  orderby p.ProjectName
                                  select new { p.ProjectId, p.ProjectName, p.ProjectTypeId, p.ProjectCost }).ToListAsync();
            var ids = projects.Select(p => p.ProjectId).ToList();
            var ms = await _db.GovProjectMilestones.AsNoTracking().Where(m => ids.Contains(m.ProjectId)).GroupBy(m => m.ProjectId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
            var claims = await _db.GovProjectClaims.AsNoTracking().Where(c => ids.Contains(c.ProjectId)).ToListAsync();
            var rel = await (from r in _db.GovFundReleases.AsNoTracking() join c in _db.GovProjectClaims.AsNoTracking() on r.ClaimId equals c.Id where ids.Contains(c.ProjectId)
                             group r by c.ProjectId into g select new { g.Key, Sum = g.Sum(x => x.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Sum);
            var closed = (await _db.GovProjectClosures.AsNoTracking().Where(c => ids.Contains(c.ProjectId)).Select(c => c.ProjectId).ToListAsync()).ToHashSet();

            var vm = new GovClaimsIndexVM();
            foreach (var p in projects)
            {
                var cl = claims.Where(c => c.ProjectId == p.ProjectId).ToList();
                vm.Rows.Add(new GovClaimsProjectRowVM
                {
                    ProjectId = p.ProjectId, ProjectName = p.ProjectName, TypeName = TypeLabel(p.ProjectTypeId), Cost = p.ProjectCost,
                    Milestones = ms.TryGetValue(p.ProjectId, out var n) ? n : 0, Claims = cl.Count, Reconciled = cl.Count(c => c.Status == "Reconciled"),
                    ClaimedAmount = cl.Sum(c => c.ClaimAmount), ReleasedAmount = rel.TryGetValue(p.ProjectId, out var rs) ? rs : 0, Closed = closed.Contains(p.ProjectId)
                });
            }
            vm.TotalClaimed = vm.Rows.Sum(r => r.ClaimedAmount); vm.TotalReleased = vm.Rows.Sum(r => r.ReleasedAmount);
            vm.ClosedProjects = vm.Rows.Count(r => r.Closed); vm.OpenProjects = vm.Rows.Count - vm.ClosedProjects;
            return View(vm);
        }

        // ================= one project =================
        [HttpGet]
        public async Task<IActionResult> Project(int projectId)
        {
            var vm = await BuildAsync(projectId);
            return vm == null ? NotFound() : View(vm);
        }

        // ================= claim actions =================
        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "PIATeam,Admin")]
        public async Task<IActionResult> CreateClaim(int milestoneId, string? notes)
        {
            var m = await _db.GovProjectMilestones.AsNoTracking().FirstOrDefaultAsync(x => x.Id == milestoneId);
            if (m == null) return NotFound();
            if (await IsClosedAsync(m.ProjectId)) return Done(m.ProjectId, "This project is closed.", false);
            var p = await _db.AdminProjects.AsNoTracking().Where(x => x.ProjectId == m.ProjectId).Select(x => new { x.ProjectCost }).FirstOrDefaultAsync();
            if (p?.ProjectCost == null || p.ProjectCost <= 0) return Done(m.ProjectId, "The project has no approved cost in PMS, so the claim amount cannot be calculated.", false);
            if (await _db.GovProjectClaims.AnyAsync(c => c.MilestoneId == milestoneId)) return Done(m.ProjectId, "A claim already exists for this milestone.", false);
            if (notes?.Length > 1000) return Done(m.ProjectId, "Evidence notes can be up to 1000 characters.", false);

            var snap = await SnapshotAsync(m.ProjectId);
            var claim = new GovProjectClaim
            {
                ProjectId = m.ProjectId, MilestoneId = milestoneId, ClaimAmount = Math.Round(p.ProjectCost.Value * m.Percent / 100m, 2),
                EvidenceNotes = notes?.Trim(), BatchCount = snap.Batches, EnrolledCount = snap.Enrolled, AssessedBatchCount = snap.Assessed, CreatedBy = Me
            };
            _db.GovProjectClaims.Add(claim);
            await _db.SaveChangesAsync();
            await LogAsync(claim.Id, "Claim prepared", null);
            return Done(m.ProjectId, $"Claim prepared for milestone \"{m.Name}\".");
        }

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "PIATeam,Admin")]
        public async Task<IActionResult> SubmitClaim(int claimId, string? notes)
        {
            var c = await _db.GovProjectClaims.FirstOrDefaultAsync(x => x.Id == claimId); if (c == null) return NotFound();
            if (await IsClosedAsync(c.ProjectId)) return Done(c.ProjectId, "This project is closed.", false);
            if (c.Status is not ("Draft" or "Returned")) return Done(c.ProjectId, "Only a draft or returned claim can be submitted.", false);
            if (notes?.Length > 1000) return Done(c.ProjectId, "Evidence notes can be up to 1000 characters.", false);
            if (!string.IsNullOrWhiteSpace(notes)) c.EvidenceNotes = notes.Trim();
            var snap = await SnapshotAsync(c.ProjectId);
            c.BatchCount = snap.Batches; c.EnrolledCount = snap.Enrolled; c.AssessedBatchCount = snap.Assessed;   // refresh the evidence snapshot
            c.Status = "Submitted"; c.SubmittedOn = DateTime.UtcNow; c.ReturnNote = null;
            await _db.SaveChangesAsync(); await LogAsync(c.Id, "Submitted to Finance", null);
            return Done(c.ProjectId, "Claim sent to Finance for validation.");
        }

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "FinanceGov")]
        public async Task<IActionResult> Validate(int claimId)
        {
            var c = await _db.GovProjectClaims.FirstOrDefaultAsync(x => x.Id == claimId); if (c == null) return NotFound();
            if (await IsClosedAsync(c.ProjectId)) return Done(c.ProjectId, "This project is closed.", false);
            if (c.Status != "Submitted") return Done(c.ProjectId, "Only a submitted claim can be validated.", false);
            c.Status = "Validated"; c.ValidatedOn = DateTime.UtcNow; c.ValidatedBy = Me;
            await _db.SaveChangesAsync(); await LogAsync(c.Id, "Validated by Finance", null);
            return Done(c.ProjectId, "Claim validated.");
        }

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "FinanceGov")]
        public async Task<IActionResult> ReturnClaim(int claimId, string? note)
        {
            var c = await _db.GovProjectClaims.FirstOrDefaultAsync(x => x.Id == claimId); if (c == null) return NotFound();
            if (await IsClosedAsync(c.ProjectId)) return Done(c.ProjectId, "This project is closed.", false);
            if (c.Status != "Submitted") return Done(c.ProjectId, "Only a submitted claim can be returned.", false);
            if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > 500) return Done(c.ProjectId, "Enter the reason for returning the claim (up to 500 characters).", false);
            c.Status = "Returned"; c.ReturnNote = note.Trim();
            await _db.SaveChangesAsync(); await LogAsync(c.Id, "Returned by Finance", c.ReturnNote);
            return Done(c.ProjectId, "Claim returned to the PIA team.");
        }

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "PIATeam,Admin")]
        public async Task<IActionResult> SubmitToClient(int claimId, DateTime? submittedOn, string? reference)
        {
            var c = await _db.GovProjectClaims.FirstOrDefaultAsync(x => x.Id == claimId); if (c == null) return NotFound();
            if (await IsClosedAsync(c.ProjectId)) return Done(c.ProjectId, "This project is closed.", false);
            if (c.Status != "Validated") return Done(c.ProjectId, "Only a validated claim can be submitted to the client.", false);
            if (!submittedOn.HasValue || submittedOn.Value.Date > DateTime.Today) return Done(c.ProjectId, "Enter the date the claim was submitted (not a future date).", false);
            if (string.IsNullOrWhiteSpace(reference) || reference.Trim().Length > 100) return Done(c.ProjectId, "Enter the claim / invoice reference (up to 100 characters).", false);
            c.Status = "SubmittedToClient"; c.ClientSubmittedOn = submittedOn.Value.Date; c.ClientReference = reference.Trim();
            await _db.SaveChangesAsync(); await LogAsync(c.Id, "Submitted to client", $"{c.ClientReference} on {c.ClientSubmittedOn:dd/MM/yyyy}");
            return Done(c.ProjectId, "Claim recorded as submitted to the client.");
        }

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "FinanceGov")]
        public async Task<IActionResult> AddRelease(int claimId, decimal? amount, DateTime? receivedOn, string? reference, string? remarks)
        {
            var c = await _db.GovProjectClaims.FirstOrDefaultAsync(x => x.Id == claimId); if (c == null) return NotFound();
            if (await IsClosedAsync(c.ProjectId)) return Done(c.ProjectId, "This project is closed.", false);
            if (c.Status != "SubmittedToClient") return Done(c.ProjectId, "Funds can be recorded only after the claim is submitted to the client (and before it is fully released or reconciled).", false);
            if (!amount.HasValue || amount <= 0) return Done(c.ProjectId, "Enter the amount received.", false);
            if (!receivedOn.HasValue || receivedOn.Value.Date > DateTime.Today) return Done(c.ProjectId, "Enter the date received (not a future date).", false);
            if (string.IsNullOrWhiteSpace(reference) || reference.Trim().Length > 100) return Done(c.ProjectId, "Enter the transaction / UTR reference (up to 100 characters).", false);
            if (remarks?.Length > 300) return Done(c.ProjectId, "Remarks can be up to 300 characters.", false);
            var already = await _db.GovFundReleases.Where(r => r.ClaimId == claimId).SumAsync(r => (decimal?)r.Amount) ?? 0;
            var amt = Math.Round(amount.Value, 2);
            if (already + amt > c.ClaimAmount) return Done(c.ProjectId, $"The total received would be {(already + amt):N2}, above the claim amount of {c.ClaimAmount:N2}.", false);
            _db.GovFundReleases.Add(new GovFundRelease { ClaimId = claimId, Amount = amt, ReceivedOn = receivedOn.Value.Date, Reference = reference.Trim(), Remarks = remarks?.Trim(), RecordedBy = Me });
            if (already + amt == c.ClaimAmount) c.Status = "Released";
            await _db.SaveChangesAsync();
            await LogAsync(c.Id, "Funds received", $"{amt:N2} ({reference.Trim()})");
            return Done(c.ProjectId, c.Status == "Released" ? "Funds recorded. The claim is fully released; reconcile it to finish." : "Funds recorded.");
        }

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "FinanceGov")]
        public async Task<IActionResult> Reconcile(int claimId, string? note)
        {
            var c = await _db.GovProjectClaims.FirstOrDefaultAsync(x => x.Id == claimId); if (c == null) return NotFound();
            if (await IsClosedAsync(c.ProjectId)) return Done(c.ProjectId, "This project is closed.", false);
            if (c.Status is not ("SubmittedToClient" or "Released")) return Done(c.ProjectId, "Only a claim submitted to the client can be reconciled.", false);
            var received = await _db.GovFundReleases.Where(r => r.ClaimId == claimId).SumAsync(r => (decimal?)r.Amount) ?? 0;
            if (received <= 0) return Done(c.ProjectId, "Record the funds received before reconciling.", false);
            if (received < c.ClaimAmount && (string.IsNullOrWhiteSpace(note) || note.Trim().Length > 500))
                return Done(c.ProjectId, $"Only {received:N2} of {c.ClaimAmount:N2} was received. Enter a note explaining the difference (up to 500 characters).", false);
            if (note?.Length > 500) return Done(c.ProjectId, "The note can be up to 500 characters.", false);
            c.Status = "Reconciled"; c.ReconciledOn = DateTime.UtcNow; c.ReconciledBy = Me; c.ReconcileNote = note?.Trim();
            await _db.SaveChangesAsync(); await LogAsync(c.Id, "Reconciled", c.ReconcileNote);
            return Done(c.ProjectId, "Claim reconciled.");
        }

        // ================= closure =================
        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "PIAHead,Admin")]
        [RequestSizeLimit(20 * 1024 * 1024)]
        public async Task<IActionResult> Close(int projectId, string? remarks, bool confirm, IFormFile? ucFile, IFormFile? auditFile, IFormFile? completionFile)
        {
            var vm = await BuildAsync(projectId); if (vm == null) return NotFound();
            if (vm.Closed) return Done(projectId, "This project is already closed.", false);
            if (vm.CloseBlockers.Count > 0) return Done(projectId, "The project cannot be closed yet: " + vm.CloseBlockers[0], false);
            if (string.IsNullOrWhiteSpace(remarks) || remarks.Trim().Length > 1000) return Done(projectId, "Enter the closure remarks (up to 1000 characters).", false);
            if (!confirm) return Done(projectId, "Tick the confirmation box to close the project.", false);
            foreach (var (f, label) in new[] { (ucFile, "Utilisation certificate"), (auditFile, "Audit report"), (completionFile, "Completion report") })
            {
                if (f == null || f.Length == 0) continue;
                if (!Path.GetExtension(f.FileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase)) return Done(projectId, $"{label} must be a PDF.", false);
                if (f.Length > 5 * 1024 * 1024) return Done(projectId, $"{label} must be 5 MB or smaller.", false);
            }

            var web = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
            var folder = Path.Combine(web, "uploads", "gov-closure", projectId.ToString());
            Directory.CreateDirectory(folder);
            var saved = new List<string>();
            async Task<string?> SaveAsync(IFormFile? f, string prefix)
            {
                if (f == null || f.Length == 0) return null;
                var name = $"{prefix}_{Guid.NewGuid():N}.pdf";
                await using var s = new FileStream(Path.Combine(folder, name), FileMode.CreateNew);
                await f.CopyToAsync(s);
                saved.Add(Path.Combine(folder, name));
                return $"/uploads/gov-closure/{projectId}/{name}";
            }
            try
            {
                _db.GovProjectClosures.Add(new GovProjectClosure
                {
                    ProjectId = projectId, Remarks = remarks.Trim(), ClosedBy = Me,
                    UtilisationCertificatePath = await SaveAsync(ucFile, "uc"), AuditReportPath = await SaveAsync(auditFile, "audit"), CompletionReportPath = await SaveAsync(completionFile, "completion")
                });
                await _db.SaveChangesAsync();
            }
            catch
            {
                foreach (var f in saved) if (System.IO.File.Exists(f)) System.IO.File.Delete(f);
                throw;
            }
            return Done(projectId, "Project closed.");
        }

        // ================= helpers =================
        private IActionResult Done(int projectId, string message, bool ok = true)
        {
            TempData[ok ? "SuccessMessage" : "ErrorMessage"] = message;
            return RedirectToAction(nameof(Project), new { projectId });
        }

        private Task<bool> IsClosedAsync(int projectId) => _db.GovProjectClosures.AnyAsync(c => c.ProjectId == projectId);

        private async Task LogAsync(int claimId, string action, string? note)
        {
            _db.GovClaimLogs.Add(new GovClaimLog { ClaimId = claimId, Action = action, Note = note, ActionBy = Me });
            await _db.SaveChangesAsync();
        }

        private async Task<(int Batches, int Enrolled, int Assessed)> SnapshotAsync(int projectId)
        {
            var conn = _db.Database.GetDbConnection();
            bool opened = conn.State != ConnectionState.Open;
            if (opened) await conn.OpenAsync();
            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = @"SELECT COUNT(*), ISNULL(SUM(ISNULL(EnrolledCandidates,0)),0), ISNULL(SUM(CASE WHEN IsAssessmentCompleted = 1 THEN 1 ELSE 0 END),0)
                                    FROM dbo.Batches WHERE ProjectId = @p AND TemplateType = 'Government'";
                var p = cmd.CreateParameter(); p.ParameterName = "@p"; p.Value = projectId; cmd.Parameters.Add(p);
                await using var rd = await cmd.ExecuteReaderAsync();
                await rd.ReadAsync();
                return (Convert.ToInt32(rd.GetValue(0)), Convert.ToInt32(rd.GetValue(1)), Convert.ToInt32(rd.GetValue(2)));
            }
            finally { if (opened) await conn.CloseAsync(); }
        }

        private async Task<GovClaimsProjectVM?> BuildAsync(int projectId)
        {
            var p = await (from s in _db.GovProjectSetups.AsNoTracking()
                           join a in _db.AdminProjects.AsNoTracking() on s.ProjectId equals a.ProjectId
                           where s.ProjectId == projectId && s.Status == "Ready" && GovTypes.Contains(a.ProjectTypeId)
                           select new { a.ProjectName, a.ProjectTypeId, a.ProjectCost, s.Mode }).FirstOrDefaultAsync();
            if (p == null) return null;

            var vm = new GovClaimsProjectVM
            {
                ProjectId = projectId, ProjectName = p.ProjectName, TypeName = TypeLabel(p.ProjectTypeId), Cost = p.ProjectCost, Mode = p.Mode,
                CanPia = User.IsInRole("PIATeam") || User.IsInRole("Admin"),
                CanFinance = User.IsInRole("FinanceGov")
            };
            var snap = await SnapshotAsync(projectId);
            vm.BatchCount = snap.Batches; vm.EnrolledCount = snap.Enrolled; vm.AssessedBatchCount = snap.Assessed;

            var closure = await _db.GovProjectClosures.AsNoTracking().FirstOrDefaultAsync(c => c.ProjectId == projectId);
            if (closure != null)
            {
                vm.Closed = true; vm.ClosedOn = closure.ClosedOn; vm.ClosedBy = closure.ClosedBy; vm.ClosureRemarks = closure.Remarks;
                vm.UcPath = closure.UtilisationCertificatePath; vm.AuditPath = closure.AuditReportPath; vm.CompletionPath = closure.CompletionReportPath;
            }

            var milestones = await _db.GovProjectMilestones.AsNoTracking().Where(m => m.ProjectId == projectId).OrderBy(m => m.SortOrder).ThenBy(m => m.Id).ToListAsync();
            var claims = await _db.GovProjectClaims.AsNoTracking().Where(c => c.ProjectId == projectId).ToListAsync();
            var claimIds = claims.Select(c => c.Id).ToList();
            var releases = await _db.GovFundReleases.AsNoTracking().Where(r => claimIds.Contains(r.ClaimId)).OrderBy(r => r.ReceivedOn).ThenBy(r => r.Id).ToListAsync();
            var logs = await _db.GovClaimLogs.AsNoTracking().Where(l => claimIds.Contains(l.ClaimId)).OrderBy(l => l.ActionOn).ToListAsync();

            foreach (var m in milestones)
            {
                var c = claims.FirstOrDefault(x => x.MilestoneId == m.Id);
                var row = new GovMilestoneClaimVM
                {
                    MilestoneId = m.Id, Name = m.Name, Percent = m.Percent, DueDate = m.DueDate,
                    Amount = c?.ClaimAmount ?? (p.ProjectCost.HasValue ? Math.Round(p.ProjectCost.Value * m.Percent / 100m, 2) : 0)
                };
                if (c != null)
                {
                    row.ClaimId = c.Id; row.Status = c.Status; row.EvidenceNotes = c.EvidenceNotes; row.BatchCount = c.BatchCount; row.EnrolledCount = c.EnrolledCount;
                    row.AssessedBatchCount = c.AssessedBatchCount; row.ReturnNote = c.ReturnNote; row.ClientSubmittedOn = c.ClientSubmittedOn; row.ClientReference = c.ClientReference;
                    row.ReconcileNote = c.ReconcileNote;
                    row.Releases = releases.Where(r => r.ClaimId == c.Id).Select(r => new GovReleaseVM { Id = r.Id, Amount = r.Amount, ReceivedOn = r.ReceivedOn, Reference = r.Reference, Remarks = r.Remarks, RecordedBy = r.RecordedBy }).ToList();
                    row.Released = row.Releases.Sum(r => r.Amount);
                    row.Logs = logs.Where(l => l.ClaimId == c.Id).Select(l => new GovLogVM { Action = l.Action, Note = l.Note, By = l.ActionBy, On = l.ActionOn }).ToList();
                }
                vm.Milestones.Add(row);
            }

            // can the project be closed?
            if (!vm.Closed)
            {
                var noClaim = vm.Milestones.Where(m => m.ClaimId == null).Select(m => m.Name).ToList();
                var open = vm.Milestones.Where(m => m.ClaimId != null && m.Status != "Reconciled").Select(m => m.Name).ToList();
                if (vm.Milestones.Count == 0) vm.CloseBlockers.Add("The project has no milestones.");
                if (noClaim.Count > 0) vm.CloseBlockers.Add("No claim has been prepared for: " + string.Join(", ", noClaim) + ".");
                if (open.Count > 0) vm.CloseBlockers.Add("Not yet reconciled: " + string.Join(", ", open) + ".");
            }
            vm.CanClose = (User.IsInRole("PIAHead") || User.IsInRole("Admin")) && !vm.Closed && vm.CloseBlockers.Count == 0;
            return vm;
        }
    }
}
