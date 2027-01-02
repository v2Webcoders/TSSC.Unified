using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System.Security.Claims;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    // Certification Team generates; CSR / COE teams view and download only.
    [Area("HRMS")]
    [Authorize(Roles = "CertificationTeam,CSRTeam,COETeam")]
    public class CsrCertificatesController : Controller
    {
        private readonly AppdbContext _db;
        private readonly CertificateService _certs;
        public CsrCertificatesController(AppdbContext db, CertificateService certs) { _db = db; _certs = certs; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        [HttpGet]
        public Task<IActionResult> Index() => ListAsync(false);        // CSR & Paid

        [HttpGet]
        public Task<IActionResult> Government() => ListAsync(true);    // Government Projects (own address, so its menu item highlights)

        private async Task<IActionResult> ListAsync(bool gov)
        {
            ViewData["Programme"] = gov ? "Government" : "CSR & Paid";
            var source = _db.Batches.AsNoTracking().Where(AssessmentRules.Certifiable)
                .Where(b => gov ? b.TemplateType == "Government" : b.TemplateType != "Government");
            var batches = await (from b in source
                                 where _db.BatchAssessmentResults.Any(r => r.BatchRecordId == b.Id)
                                 join t in _db.TPRegistrations on b.TPId equals t.Id into tj from t in tj.DefaultIfEmpty()
                                 join p in _db.AdminProjects on b.ProjectId equals p.ProjectId into pj from p in pj.DefaultIfEmpty()
                                 orderby b.TrainingCompletedOn descending
                                 select new { b.Id, b.BatchId, Tp = t != null ? t.OrganizationName : null, Project = p != null ? p.ProjectName : null }).ToListAsync();

            var list = new List<CertBatchItemVM>();
            foreach (var b in batches)
            {
                var rows = await _certs.GetRowsAsync(b.Id);
                if (rows.Count == 0) continue;
                list.Add(new CertBatchItemVM
                {
                    BatchRecordId = b.Id, BatchCode = b.BatchId, ProjectName = b.Project, TpName = b.Tp,
                    Passed = rows.Count, Issued = rows.Count(r => r.CertificateId != null && r.Status == "Issued")
                });
            }
            return View("Index", list);
        }

        private async Task<CertBatchVM?> BuildAsync(int id)
        {
            var b = await _certs.GetBatchAsync(id);
            if (b == null) return null;
            return new CertBatchVM
            {
                BatchRecordId = b.Id, BatchCode = b.BatchId,
                ProjectName = await _db.AdminProjects.Where(p => p.ProjectId == b.ProjectId).Select(p => p.ProjectName).FirstOrDefaultAsync(),
                TpName = await _db.TPRegistrations.Where(t => t.Id == b.TPId).Select(t => t.OrganizationName).FirstOrDefaultAsync(),
                JobRole = await _db.JobRoles.Where(j => j.Id == b.JobRoleId).Select(j => j.JobRoleTitle).FirstOrDefaultAsync(),
                CanGenerate = User.IsInRole("CertificationTeam"),
                Rows = await _certs.GetRowsAsync(id)
            };
        }

        [HttpGet]
        public async Task<IActionResult> Batch(int id)
        {
            var vm = await BuildAsync(id);
            if (vm == null) return NotFound();
            // so that "Back" returns to the right list
            var gov = await _db.Batches.AnyAsync(b => b.Id == id && b.TemplateType == "Government");
            ViewData["Programme"] = gov ? "Government" : "CSR & Paid";
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "CertificationTeam")]
        public async Task<IActionResult> GenerateAll(int id)
        {
            var (done, failed) = await _certs.GenerateAsync(id, UserId, null, false);
            Report(done, failed);
            return RedirectToAction(nameof(Batch), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "CertificationTeam")]
        public async Task<IActionResult> Generate(int id, int candidateId, bool regenerate)
        {
            var (done, failed) = await _certs.GenerateAsync(id, UserId, new[] { candidateId }, regenerate);
            Report(done, failed);
            return RedirectToAction(nameof(Batch), new { id });
        }

        private void Report(int done, List<string> failed)
        {
            if (done > 0) TempData["SuccessMessage"] = $"{done} certificate(s) generated.";
            if (failed.Count > 0) TempData["ErrorMessage"] = "Could not generate: " + string.Join(", ", failed);
            if (done == 0 && failed.Count == 0) TempData["ErrorMessage"] = "Nothing to generate.";
        }

        [HttpGet]
        public async Task<IActionResult> Download(int certificateId)
        {
            var f = await _certs.GetPdfAsync(certificateId);
            return f == null ? NotFound() : PhysicalFile(f.Value.fullPath, "application/pdf", f.Value.fileName);
        }

        [HttpGet]
        public async Task<IActionResult> DownloadZip(int id)
        {
            var b = await _certs.GetBatchAsync(id);
            if (b == null) return NotFound();
            var zip = await _certs.BuildZipAsync(id);
            return zip == null ? NotFound() : File(zip, "application/zip", $"Certificates_{b.BatchId}.zip");
        }
    }
}
