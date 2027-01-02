using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System.Data;
using System.Security.Claims;
using TSSC.Unified.Models;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // CSR project closure (flow stage 07):
    //   target vs achievement (automatic) -> Finance reconciliation -> CSR Head: impact notes, donor report, close
    [Area("HRMS")]
    [Authorize(Roles = "CSRTeam,CSRHead,FinanceCSR")]
    public class CsrProjectClosureController : Controller
    {
        private readonly AppdbContext _db;
        private readonly IWebHostEnvironment _env;
        public CsrProjectClosureController(AppdbContext db, IWebHostEnvironment env) { _db = db; _env = env; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        // ---------------- list ----------------
        [HttpGet]
        public async Task<IActionResult> Index(string? scope)
        {
            if (string.IsNullOrEmpty(scope)) return RedirectToAction(nameof(Index), new { scope = "open" });
            scope = scope is "closed" or "all" ? scope : "open";

            var projects = await _db.AdminProjects.AsNoTracking().Where(p => p.ProjectTypeId == 1 && p.IsActive)
                .Select(p => new { p.ProjectId, p.ProjectName, Budget = (decimal?)p.ProjectCost, Target = (int?)p.TotalTarget })
                .OrderByDescending(p => p.ProjectId).ToListAsync();
            var ids = projects.Select(p => p.ProjectId).ToList();

            var batches = await _db.Batches.AsNoTracking()
                .Where(b => b.TemplateType == "CSR")
                .Select(b => new { b.Id, ProjectId = (int?)b.ProjectId }).ToListAsync();
            batches = batches.Where(b => b.ProjectId.HasValue && ids.Contains(b.ProjectId.Value)).ToList();
            var batchIds = batches.Select(b => b.Id).ToList();
            var enrolled = await _db.BatchCandidates.AsNoTracking().Where(c => batchIds.Contains(c.BatchRecordId) && c.Status == "Enrolled")
                .GroupBy(c => c.BatchRecordId).Select(g => new { Id = g.Key, N = g.Count() }).ToListAsync();
            var certs = await _db.BatchCertificates.AsNoTracking().Where(c => batchIds.Contains(c.BatchRecordId) && c.Status == "Issued")
                .GroupBy(c => c.BatchRecordId).Select(g => new { Id = g.Key, N = g.Count() }).ToListAsync();
            var closures = await _db.ProjectClosures.AsNoTracking().Where(c => ids.Contains(c.ProjectId)).ToListAsync();

            var items = projects.Select(p =>
            {
                var bs = batches.Where(b => b.ProjectId == p.ProjectId).Select(b => b.Id).ToList();
                var c = closures.FirstOrDefault(x => x.ProjectId == p.ProjectId);
                return new CsrProjectItemVM
                {
                    ProjectId = p.ProjectId, ProjectName = p.ProjectName ?? "", Target = p.Target ?? 0, Batches = bs.Count,
                    Enrolled = enrolled.Where(e => bs.Contains(e.Id)).Sum(e => e.N),
                    Certified = certs.Where(e => bs.Contains(e.Id)).Sum(e => e.N),
                    Budget = c?.BudgetAmount ?? p.Budget ?? 0m,
                    Utilised = c == null ? 0m : c.UtilTraining + c.UtilAssessment + c.UtilCertification + c.UtilOther,
                    Stage = c?.Status ?? "Open", ClosedOn = c?.ClosedOn
                };
            });

            items = scope switch
            {
                "closed" => items.Where(i => i.Stage == "Closed"),
                "all" => items,
                _ => items.Where(i => i.Stage != "Closed")
            };
            return View(new CsrProjectQueueVM { Scope = scope, Items = items.ToList() });
        }

        // ---------------- build the workspace model ----------------
        private async Task<int> AllocatedTargetAsync(int projectId)
        {
            var conn = _db.Database.GetDbConnection();
            var wasClosed = conn.State != ConnectionState.Open;
            if (wasClosed) await _db.Database.OpenConnectionAsync();
            try
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT ISNULL(SUM(Target), 0) FROM dbo.ProjectAllocation WHERE ProjectId = @p AND IsActive = 1";
                var prm = cmd.CreateParameter(); prm.ParameterName = "@p"; prm.Value = projectId; cmd.Parameters.Add(prm);
                return Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }
            finally { if (wasClosed) await _db.Database.CloseConnectionAsync(); }
        }

        private async Task<CsrProjectClosureVM?> BuildAsync(int projectId)
        {
            var p = await _db.AdminProjects.AsNoTracking().Where(x => x.ProjectId == projectId && x.ProjectTypeId == 1)
                .Select(x => new { x.ProjectId, x.ProjectName, Budget = (decimal?)x.ProjectCost, Target = (int?)x.TotalTarget })
                .FirstOrDefaultAsync();
            if (p == null) return null;

            var vm = new CsrProjectClosureVM
            {
                ProjectId = p.ProjectId, ProjectName = p.ProjectName ?? "", Target = p.Target ?? 0, Budget = p.Budget ?? 0m
            };
            vm.AllocatedTarget = await AllocatedTargetAsync(projectId);

            var rows = await (from b in _db.Batches.AsNoTracking().Where(x => x.TemplateType == "CSR" && (int?)x.ProjectId == projectId)
                              join t in _db.TPRegistrations on b.TPId equals t.Id into tj from t in tj.DefaultIfEmpty()
                              join j in _db.JobRoles on b.JobRoleId equals j.Id into jj from j in jj.DefaultIfEmpty()
                              orderby b.Id
                              select new { b.Id, b.BatchId, b.TrainingCompletedOn,
                                           Tp = t != null ? t.OrganizationName : null, Job = j != null ? j.JobRoleTitle : null }).ToListAsync();
            var ids = rows.Select(r => r.Id).ToList();

            var enrolled = await _db.BatchCandidates.AsNoTracking().Where(c => ids.Contains(c.BatchRecordId) && c.Status == "Enrolled")
                .GroupBy(c => c.BatchRecordId).Select(g => new { Id = g.Key, N = g.Count() }).ToListAsync();
            var certs = await _db.BatchCertificates.AsNoTracking().Where(c => ids.Contains(c.BatchRecordId) && c.Status == "Issued")
                .GroupBy(c => c.BatchRecordId).Select(g => new { Id = g.Key, N = g.Count() }).ToListAsync();
            var res = await _db.BatchAssessmentResults.AsNoTracking().Where(r => ids.Contains(r.BatchRecordId))
                .Select(r => new { r.BatchRecordId, r.CandidateId, r.AttemptNo, r.Result }).ToListAsync();
            var latest = res.GroupBy(r => new { r.BatchRecordId, r.CandidateId }).Select(g => g.OrderByDescending(x => x.AttemptNo).First()).ToList();

            foreach (var r in rows)
            {
                var l = latest.Where(x => x.BatchRecordId == r.Id).ToList();
                vm.Batches.Add(new CsrBatchRowVM
                {
                    BatchRecordId = r.Id, BatchCode = r.BatchId, TpName = r.Tp, JobRoleName = r.Job, TrainingCompletedOn = r.TrainingCompletedOn,
                    Enrolled = enrolled.FirstOrDefault(e => e.Id == r.Id)?.N ?? 0,
                    Assessed = l.Count(x => x.Result == "Pass" || x.Result == "Fail"),
                    Passed = l.Count(x => x.Result == "Pass"),
                    Certified = certs.FirstOrDefault(e => e.Id == r.Id)?.N ?? 0
                });
                vm.Failed += l.Count(x => x.Result == "Fail"); vm.Absent += l.Count(x => x.Result == "Absent");
            }
            vm.BatchCount = vm.Batches.Count;
            vm.Enrolled = vm.Batches.Sum(b => b.Enrolled); vm.Assessed = vm.Batches.Sum(b => b.Assessed);
            vm.Passed = vm.Batches.Sum(b => b.Passed); vm.Certified = vm.Batches.Sum(b => b.Certified);

            var c = await _db.ProjectClosures.AsNoTracking().FirstOrDefaultAsync(x => x.ProjectId == projectId);
            if (c != null)
            {
                vm.Stage = c.Status; vm.Budget = c.BudgetAmount;
                vm.UtilTraining = c.UtilTraining; vm.UtilAssessment = c.UtilAssessment; vm.UtilCertification = c.UtilCertification; vm.UtilOther = c.UtilOther;
                vm.FinanceRemarks = c.FinanceRemarks; vm.ReconciledOn = c.ReconciledOn;
                vm.ImpactNotes = c.ImpactNotes; vm.ClosingRemarks = c.ClosingRemarks; vm.ClosedOn = c.ClosedOn;
                if (c.Status == "Closed")
                {   // closed: show the snapshot, not today's numbers
                    vm.Target = c.TargetTotal ?? vm.Target; vm.BatchCount = c.BatchCount ?? vm.BatchCount;
                    vm.Enrolled = c.EnrolledCount ?? 0; vm.Assessed = c.AssessedCount ?? 0; vm.Passed = c.PassedCount ?? 0;
                    vm.Failed = c.FailedCount ?? 0; vm.Absent = c.AbsentCount ?? 0; vm.Certified = c.CertifiedCount ?? 0;
                    vm.Confirm = true;
                }
            }
            return vm;
        }

        // ---------------- workspace ----------------
        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var vm = await BuildAsync(id);
            return vm == null ? NotFound() : View(vm);
        }

        // ---------------- Finance reconciliation ----------------
        [HttpGet, Authorize(Roles = "FinanceCSR")]
        public async Task<IActionResult> Reconcile(int id)
        {
            var vm = await BuildAsync(id);
            if (vm == null) return NotFound();
            if (vm.IsClosed) { TempData["ErrorMessage"] = "The project is closed."; return RedirectToAction(nameof(Details), new { id }); }
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "FinanceCSR")]
        public async Task<IActionResult> Reconcile(int id, CsrProjectClosureVM form)
        {
            var vm = await BuildAsync(id);
            if (vm == null) return NotFound();
            if (vm.IsClosed) { TempData["ErrorMessage"] = "The project is closed."; return RedirectToAction(nameof(Details), new { id }); }

            vm.UtilTraining = form.UtilTraining; vm.UtilAssessment = form.UtilAssessment;
            vm.UtilCertification = form.UtilCertification; vm.UtilOther = form.UtilOther;
            vm.FinanceRemarks = form.FinanceRemarks?.Trim();
            // only the finance fields are validated here
            foreach (var k in new[] { nameof(form.ImpactNotes), nameof(form.ClosingRemarks), nameof(form.Confirm) }) ModelState.Remove(k);
            if (vm.Utilised > vm.Budget && string.IsNullOrWhiteSpace(vm.FinanceRemarks))
                ModelState.AddModelError(nameof(vm.FinanceRemarks), "Utilised amount is more than the budget. Explain it in the remarks.");
            if (!ModelState.IsValid) return View(vm);

            var c = await _db.ProjectClosures.FirstOrDefaultAsync(x => x.ProjectId == id);
            if (c == null) { c = new ProjectClosure { ProjectId = id }; _db.ProjectClosures.Add(c); }
            c.Status = "Reconciled"; c.BudgetAmount = vm.Budget;
            c.UtilTraining = vm.UtilTraining; c.UtilAssessment = vm.UtilAssessment;
            c.UtilCertification = vm.UtilCertification; c.UtilOther = vm.UtilOther;
            c.FinanceRemarks = vm.FinanceRemarks; c.ReconciledOn = DateTime.UtcNow; c.ReconciledByUserId = UserId;
            await _db.SaveChangesAsync();

            TempData["SuccessMessage"] = "Financial reconciliation saved.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // ---------------- CSR Head: impact, report, close ----------------
        [HttpGet, Authorize(Roles = "CSRHead")]
        public async Task<IActionResult> Close(int id)
        {
            var vm = await BuildAsync(id);
            if (vm == null) return NotFound();
            if (vm.IsClosed) return RedirectToAction(nameof(Report), new { id });
            if (!vm.IsReconciled) { TempData["ErrorMessage"] = "Finance has not reconciled this project yet."; return RedirectToAction(nameof(Details), new { id }); }
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "CSRHead")]
        public async Task<IActionResult> Close(int id, CsrProjectClosureVM form)
        {
            var c = await _db.ProjectClosures.FirstOrDefaultAsync(x => x.ProjectId == id);
            if (c == null || c.Status != "Reconciled")
            {
                TempData["ErrorMessage"] = c?.Status == "Closed" ? "This project is already closed." : "Finance has not reconciled this project yet.";
                return RedirectToAction(nameof(Details), new { id });
            }
            var vm = await BuildAsync(id);
            if (vm == null) return NotFound();
            vm.ImpactNotes = form.ImpactNotes?.Trim(); vm.ClosingRemarks = form.ClosingRemarks?.Trim(); vm.Confirm = form.Confirm;
            if (!ModelState.IsValid) return View(vm);

            c.Status = "Closed"; c.ImpactNotes = vm.ImpactNotes; c.ClosingRemarks = vm.ClosingRemarks;
            c.TargetTotal = vm.Target; c.BatchCount = vm.BatchCount; c.EnrolledCount = vm.Enrolled; c.AssessedCount = vm.Assessed;
            c.PassedCount = vm.Passed; c.FailedCount = vm.Failed; c.AbsentCount = vm.Absent; c.CertifiedCount = vm.Certified;
            c.ClosedOn = DateTime.UtcNow; c.ClosedByUserId = UserId;
            await _db.SaveChangesAsync();

            TempData["SuccessMessage"] = "Project closed.";
            return RedirectToAction(nameof(Report), new { id });
        }

        // ---------------- report ----------------
        [HttpGet]
        public async Task<IActionResult> Report(int id)
        {
            var vm = await BuildAsync(id);
            if (vm == null) return NotFound();
            if (!vm.IsClosed) return RedirectToAction(nameof(Details), new { id });
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Pdf(int id)
        {
            var vm = await BuildAsync(id);
            if (vm == null) return NotFound();
            if (!vm.IsClosed) return RedirectToAction(nameof(Details), new { id });
            // optional logo: put the TSSC logo at wwwroot/images/tssc-logo.png (or .jpg)
            byte[]? logo = null;
            var web = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
            foreach (var f in new[] { "images/tssc-logo.png", "images/tssc-logo.jpg" })
            {
                var full = Path.Combine(web, f.Replace('/', Path.DirectorySeparatorChar));
                if (System.IO.File.Exists(full)) { logo = await System.IO.File.ReadAllBytesAsync(full); break; }
            }
            var bytes = ProjectClosurePdf.Build(vm, logo);
            var safe = new string(vm.ProjectName.Where(ch => char.IsLetterOrDigit(ch) || ch == ' ' || ch == '-').ToArray()).Trim().Replace(' ', '_');
            return File(bytes, "application/pdf", $"CSR_Closure_Report_{(safe.Length == 0 ? vm.ProjectId.ToString() : safe)}.pdf");
        }
    }
}
