using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using System.Security.Claims;
using TSSC.Unified.Models;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.TP.Controllers
{
    [Area("TP")]
    [Authorize(Roles = "TrainingPartner")]
    public class TPPaidRegistrationController : Controller
    {
        private const int PaidProjectTypeId = 2;

        private readonly AppdbContext _db;
        private readonly IPaidRegistrationService _service;
        private readonly IWebHostEnvironment _env;
        public TPPaidRegistrationController(AppdbContext db, IPaidRegistrationService service, IWebHostEnvironment env)
        {
            _db = db;
            _service = service;
            _env = env;
        }


        private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

        private async Task<int?> GetTpIdAsync()
        {
            var uid = UserId;
            if (uid == null) return null;
            return await _db.TPRegistrations
                .Where(t => t.ApplicationUserId == uid)
                .Select(t => (int?)t.Id)
                .FirstOrDefaultAsync();
        }

        // Paid projects actively allocated to this TP
        private async Task<List<PaidProjectOptionVM>> GetProjectsAsync(int tpId) =>
            await (from a in _db.ProjectAllocation
                   join p in _db.AdminProjects on a.ProjectId equals p.ProjectId
                   where a.TpId == tpId && a.IsActive &&
                         p.IsActive && p.ProjectApprovalStatus == "Approved" &&
                         p.ProjectTypeId == PaidProjectTypeId
                   orderby p.ProjectName
                   select new PaidProjectOptionVM { ProjectId = p.ProjectId, ProjectName = p.ProjectName })
                  .ToListAsync();

        private async Task<PaidRegistrationVM> BuildAsync(int tpId, int? projectId)
        {
            var vm = new PaidRegistrationVM { Projects = await GetProjectsAsync(tpId) };

            var selected = vm.Projects.FirstOrDefault(p => p.ProjectId == projectId)
                           ?? (vm.Projects.Count == 1 ? vm.Projects[0] : null);
            if (selected == null) return vm;

            vm.ProjectId = selected.ProjectId;
            vm.ProjectName = selected.ProjectName;

            var q = _db.ProjectCandidateRegistrations
                .Where(x => x.AdminProjectId == selected.ProjectId && x.TpId == tpId);

            var counts = await q.GroupBy(x => x.Status)
                .Select(g => new { g.Key, N = g.Count() }).ToListAsync();
            int C(string s) => counts.FirstOrDefault(c => c.Key == s)?.N ?? 0;
            vm.Registered = C("Registered");
            vm.Approved = C("Approved");
            vm.Rejected = C("Rejected");
            vm.Assigned = C("Assigned");

            vm.Items = await q
                .OrderByDescending(x => x.RegisteredOn)
                .Select(x => new PaidRegistrationListItemVM
                {
                    SourceCandidateId = x.SourceCandidateId ?? "",
                    CandidateName = x.Candidate!.CandidateName,
                    Mobile = x.Candidate.MobileNumber,
                    Email = x.Candidate.Email,
                    ProgramId = x.ProgramId,
                    Gender = x.Candidate.Gender,
                    DOB = x.Candidate.DOB,
                    Qualification = x.Candidate.Qualification,
                    State = x.Candidate.State,
                    District = x.Candidate.District,
                    TpRemarks = x.TpRemarks,
                    Status = x.Status,
                    ReviewRemarks = x.ReviewRemarks,
                    BatchId = x.Batch != null ? x.Batch.BatchId : null,
                    RegisteredOn = x.RegisteredOn,
                    RegistrationId = x.Id,
                    HasDocument = x.DocumentPath != null,
                    DocumentName = x.DocumentOriginalName,
                    CanUploadDocument =true,
                })
                .ToListAsync();
            return vm;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? projectId)
        {
            var tpId = await GetTpIdAsync();
            if (!tpId.HasValue) return Forbid();
            return View(await BuildAsync(tpId.Value, projectId));
        }

        [HttpGet]
        public IActionResult DownloadTemplate() =>
            File(_service.GenerateTemplate(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "Paid_Candidate_Registration_Template.xlsx");

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Upload(int projectId, IFormFile? file)
        {
            var tpId = await GetTpIdAsync();
            if (!tpId.HasValue) return Forbid();

            // Project must be an active Paid allocation of this TP
            var allowed = (await GetProjectsAsync(tpId.Value)).Any(p => p.ProjectId == projectId);
            if (!allowed) return Forbid();

            var vm = await BuildAsync(tpId.Value, projectId);

            if (file == null || file.Length == 0 ||
                !Path.GetExtension(file.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                vm.Errors.Add(new PaidRegistrationError
                { Row = 0, Column = "File", Message = "Choose an Excel (.xlsx) file." });
                return View("Index", vm);
            }

            PaidRegistrationParseResult parsed;
            await using (var s = file.OpenReadStream())
                parsed = _service.Parse(s);

            if (parsed.Errors.Count > 0)
            {
                vm.Errors = parsed.Errors;
                return View("Index", vm);
            }

            PaidRegistrationSaveResult saved;
            try
            {
                saved = await _service.SaveAsync(projectId, tpId.Value, UserId!, parsed.Rows);
            }
            catch (DbUpdateException)
            {
                vm.Errors.Add(new PaidRegistrationError
                {
                    Row = 0,
                    Column = "File",
                    Message = "Could not save. A candidate may have been registered at the same time. Try again."
                });
                return View("Index", vm);
            }

            if (!saved.Success)
            {
                vm.Errors = saved.Errors;
                return View("Index", vm);
            }

            TempData["SuccessMessage"] =
                $"{saved.Registered} candidate(s) registered, {saved.Resubmitted} resubmitted, " +
                $"{saved.Unchanged} already registered (no change). {saved.NewCandidates} new candidate record(s) created.";
            return RedirectToAction(nameof(Index), new { projectId });
        }

        //[HttpPost, ValidateAntiForgeryToken]
        //public async Task<IActionResult> UploadDocument(int registrationId, IFormFile? file)
        //{
        //    var tpId = await GetTpIdAsync();
        //    if (!tpId.HasValue) return Forbid();

        //    var reg = await _db.ProjectCandidateRegistrations
        //        .FirstOrDefaultAsync(x => x.Id == registrationId && x.TpId == tpId.Value);
        //    if (reg == null) return NotFound();

        //    // Document can change only while the candidate is waiting or was rejected
        //    if (reg.Status != "Registered" && reg.Status != "Rejected")
        //    {
        //        TempData["ErrorMessage"] = "The document cannot be changed after the candidate is approved.";
        //        return RedirectToAction(nameof(Index), new { projectId = reg.AdminProjectId });
        //    }

        //    var error = await PaidDocumentStorage.ValidateAsync(file);
        //    if (error != null)
        //    {
        //        TempData["ErrorMessage"] = error;
        //        return RedirectToAction(nameof(Index), new { projectId = reg.AdminProjectId });
        //    }

        //    var oldPath = reg.DocumentPath;
        //    reg.DocumentPath = await PaidDocumentStorage.SaveAsync(_env.ContentRootPath, reg.AdminProjectId, reg.Id, file!);
        //    reg.DocumentOriginalName = Path.GetFileName(file!.FileName);
        //    if (reg.DocumentOriginalName.Length > 260) reg.DocumentOriginalName = reg.DocumentOriginalName[..260];
        //    reg.DocumentContentType = PaidDocumentStorage.ContentTypeFor(Path.GetExtension(file.FileName));
        //    reg.DocumentUploadedOn = DateTime.UtcNow;
        //    reg.DocumentUploadedByUserId = UserId;
        //    await _db.SaveChangesAsync();

        //    PaidDocumentStorage.Delete(_env.ContentRootPath, oldPath);
        //    TempData["SuccessMessage"] = "Document uploaded.";
        //    return RedirectToAction(nameof(Index), new { projectId = reg.AdminProjectId });
        //}
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadDocument(int registrationId, IFormFile? file)
        {
            var tpId = await GetTpIdAsync();
            if (!tpId.HasValue) return Forbid();

            var reg = await _db.ProjectCandidateRegistrations
                .FirstOrDefaultAsync(x => x.Id == registrationId && x.TpId == tpId.Value);
            if (reg == null) return NotFound();

            var error = await PaidDocumentStorage.ValidateAsync(file);
            if (error != null)
            {
                TempData["ErrorMessage"] = error;
                return RedirectToAction(nameof(Index), new { projectId = reg.AdminProjectId });
            }

            var oldPath = reg.DocumentPath;
            reg.DocumentPath = await PaidDocumentStorage.SaveAsync(_env.ContentRootPath, reg.AdminProjectId, reg.Id, file!);
            reg.DocumentOriginalName = Path.GetFileName(file!.FileName);
            if (reg.DocumentOriginalName.Length > 260) reg.DocumentOriginalName = reg.DocumentOriginalName[..260];
            reg.DocumentContentType = PaidDocumentStorage.ContentTypeFor(Path.GetExtension(file.FileName));
            reg.DocumentUploadedOn = DateTime.UtcNow;
            reg.DocumentUploadedByUserId = UserId;
            await _db.SaveChangesAsync();

            PaidDocumentStorage.Delete(_env.ContentRootPath, oldPath);
            TempData["SuccessMessage"] = "Document uploaded.";
            return RedirectToAction(nameof(Index), new { projectId = reg.AdminProjectId });
        }
        [HttpGet]
        public async Task<IActionResult> ViewDocument(int registrationId)
        {
            var tpId = await GetTpIdAsync();
            if (!tpId.HasValue) return Forbid();

            var reg = await _db.ProjectCandidateRegistrations.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == registrationId && x.TpId == tpId.Value);
            var full = reg == null ? null : PaidDocumentStorage.Resolve(_env.ContentRootPath, reg.DocumentPath);
            if (full == null) return NotFound();

            Response.Headers["Content-Disposition"] = $"inline; filename=\"{Path.GetFileName(full)}\"";
            return PhysicalFile(full, reg!.DocumentContentType ?? "application/octet-stream");
        }

        // 4) in BuildAsync projection add:
        //        RegistrationId = x.Id,
        //        HasDocument = x.DocumentPath != null,
        //        DocumentName = x.DocumentOriginalName,
        //        CanUploadDocument = x.Status == "Registered" || x.Status == "Rejected",

    }
}
