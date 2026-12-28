using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System.Security.Claims;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.TP.Controllers
{
    // Training Partner: download certificates of its own batches. Reuses the HRMS views.
    [Area("TP")]
    [Authorize(Roles = "TrainingPartner")]
    public class TPCertificatesController : Controller
    {
        private const string IndexView = "~/Areas/HRMS/Views/CsrCertificates/Index.cshtml";
        private const string BatchView = "~/Areas/HRMS/Views/CsrCertificates/Batch.cshtml";

        private readonly AppdbContext _db;
        private readonly CertificateService _certs;
        public TPCertificatesController(AppdbContext db, CertificateService certs) { _db = db; _certs = certs; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        private async Task<int?> TpIdAsync() =>
            await _db.TPRegistrations.AsNoTracking().Where(t => t.ApplicationUserId == UserId).Select(t => (int?)t.Id).FirstOrDefaultAsync();

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var tpId = await TpIdAsync();
            if (tpId == null) return Forbid();

            var batches = await (from b in _db.Batches.AsNoTracking()
                                 where b.TPId == tpId && b.TemplateType == "CSR" && b.TrainingCompletedOn != null
                                 join p in _db.AdminProjects on b.ProjectId equals p.ProjectId into pj from p in pj.DefaultIfEmpty()
                                 orderby b.TrainingCompletedOn descending
                                 select new { b.Id, b.BatchId, Project = p != null ? p.ProjectName : null }).ToListAsync();
            var list = new List<CertBatchItemVM>();
            foreach (var b in batches)
            {
                var rows = await _certs.GetRowsAsync(b.Id);
                var issued = rows.Count(r => r.CertificateId != null && r.Status == "Issued");
                if (issued == 0) continue;                                   // only batches with certificates
                list.Add(new CertBatchItemVM { BatchRecordId = b.Id, BatchCode = b.BatchId, ProjectName = b.Project, Passed = rows.Count, Issued = issued });
            }
            ViewData["TpView"] = true;
            return View(IndexView, list);
        }

        [HttpGet]
        public async Task<IActionResult> Batch(int id)
        {
            var tpId = await TpIdAsync();
            var b = await _certs.GetBatchAsync(id);
            if (tpId == null || b == null || b.TPId != tpId) return NotFound();

            var vm = new CertBatchVM
            {
                BatchRecordId = b.Id, BatchCode = b.BatchId, CanGenerate = false, CertificateOnly = true,
                ProjectName = await _db.AdminProjects.Where(p => p.ProjectId == b.ProjectId).Select(p => p.ProjectName).FirstOrDefaultAsync(),
                JobRole = await _db.JobRoles.Where(j => j.Id == b.JobRoleId).Select(j => j.JobRoleTitle).FirstOrDefaultAsync(),
                Rows = (await _certs.GetRowsAsync(id)).Where(r => r.CertificateId != null && r.Status == "Issued").ToList()
            };
            return View(BatchView, vm);
        }

        [HttpGet]
        public async Task<IActionResult> Download(int certificateId)
        {
            var tpId = await TpIdAsync();
            var owns = tpId != null && await _db.BatchCertificates.AsNoTracking().AnyAsync(c => c.Id == certificateId &&
                _db.Batches.Any(b => b.Id == c.BatchRecordId && b.TPId == tpId));
            if (!owns) return NotFound();
            var f = await _certs.GetPdfAsync(certificateId);
            return f == null ? NotFound() : PhysicalFile(f.Value.fullPath, "application/pdf", f.Value.fileName);
        }

        [HttpGet]
        public async Task<IActionResult> DownloadZip(int id)
        {
            var tpId = await TpIdAsync();
            var b = await _certs.GetBatchAsync(id);
            if (tpId == null || b == null || b.TPId != tpId) return NotFound();
            var zip = await _certs.BuildZipAsync(id);
            return zip == null ? NotFound() : File(zip, "application/zip", $"Certificates_{b.BatchId}.zip");
        }
    }
}
