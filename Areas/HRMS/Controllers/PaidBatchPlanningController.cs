using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Models;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;
using static TSSC.Unified.ViewModel.PaidBatchCreateVM;

namespace TSSC.Unified.Areas.HRMS.Controllers;

[Area("HRMS")]
[Authorize(Roles = "PaidTrainingOps")]
public class PaidBatchPlanningController : Controller
{
    private const int PaidTypeId = 2;
    private readonly AppdbContext _context;
    private readonly IWebHostEnvironment _env;
    public PaidBatchPlanningController(AppdbContext context, IWebHostEnvironment env)
    {
        _context = context;
        _env = env;
    }
    // ---------------------------------------------------------------- list
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var rows = await _context.Batches.AsNoTracking()
            .Where(b => b.TemplateType == "Paid")
            .OrderByDescending(b => b.CreatedOn)
            .Select(b => new PaidBatchRowVM
            {
                Id = b.Id,
                BatchId = b.BatchId,
                StartDate = b.StartDate,
                EndDate = b.EndDate,
                BatchSize = b.BatchSize,
                Status = b.Status,
                CandidateCount = _context.BatchCandidates.Count(c => c.BatchRecordId == b.Id),
                ProjectName = _context.AdminProjects.Where(p => p.ProjectId == b.ProjectId).Select(p => p.ProjectName).FirstOrDefault(),
                TpName = _context.TPRegistrations.Where(t => t.Id == b.TPId).Select(t => t.OrganizationName).FirstOrDefault(),
                CenterName = _context.TrainingCenter.Where(c => c.Id == b.TrainingCenterId).Select(c => c.TrainingCenterName).FirstOrDefault(),
                JobRoleName = _context.JobRoles.Where(j => j.Id == b.JobRoleId).Select(j => j.JobRoleTitle).FirstOrDefault(),
                TrainerName = _context.TrainerRegistration.Where(t => t.Id == b.TrainerRegistrationId).Select(t => t.CandidateName).FirstOrDefault(),
                TrainingCompletedOn = b.TrainingCompletedOn
            }).ToListAsync();
        ViewBag.PaymentStates = await PaymentStatesAsync(rows.Select(b => b.Id));   // use your list variable name
        return View(rows);
    }

    // ---------------------------------------------------------------- create
    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var vm = new PaidBatchCreateVM { StartDate = DateTime.Today, EndDate = DateTime.Today };
        await LoadListsAsync(vm);
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PaidBatchCreateVM vm)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Forbid();

        // the allocation decides the project, the TP and the allowed period
        var alloc = ModelState.IsValid ? await GetAllocationAsync(vm.ProjectId!.Value, vm.TpId!.Value) : null;
        var tp = vm.TpId.HasValue
            ? await _context.TPRegistrations.AsNoTracking().Where(t => t.Id == vm.TpId.Value)
                  .Select(t => new { t.Id, t.ApplicationUserId }).FirstOrDefaultAsync()
            : null;

        if (ModelState.IsValid)
        {
            if (alloc == null || tp == null)
                ModelState.AddModelError(nameof(vm.TpId), "This project is not allocated to the selected training partner, or is not an approved Paid project.");
            else
            {
                var start = vm.StartDate!.Value.Date; var end = vm.EndDate!.Value.Date;
                if (start < alloc.StartDate.Date || end > alloc.EndDate.Date)
                    ModelState.AddModelError(nameof(vm.StartDate),
                        $"Batch dates must fall within the allocation period ({alloc.StartDate:dd/MM/yyyy} to {alloc.EndDate:dd/MM/yyyy}).");

                var batchId = vm.BatchId.Trim();
                if (await _context.Batches.AnyAsync(x => x.BatchId == batchId))
                    ModelState.AddModelError(nameof(vm.BatchId), "This Batch ID already exists.");

                if (!await _context.Scheme.AnyAsync(x => x.SchemeId == vm.SchemeId && x.IsActive))
                    ModelState.AddModelError(nameof(vm.SchemeId), "Select a valid active scheme.");

                if (!await _context.JobRoles.AnyAsync(x => x.Id == vm.JobRoleId && x.IsActive && x.Status == "Approved"))
                    ModelState.AddModelError(nameof(vm.JobRoleId), "Select a valid approved job role.");

                if (!await _context.TrainingCenter.AnyAsync(x =>
                        x.Id == vm.TrainingCenterId && x.Status == "Approved" && x.CreatedBy == tp.Id.ToString() &&
                        x.SchemeId == vm.SchemeId && x.ProjectId == vm.ProjectId && x.JobRoleId == vm.JobRoleId))
                    ModelState.AddModelError(nameof(vm.TrainingCenterId),
                        "Select an approved centre of this training partner for the chosen scheme, project and job role.");

                if (!await _context.TrainerRegistration.AnyAsync(x =>
                        x.Id == vm.TrainerRegistrationId && x.TPId == tp.Id && x.IsActive && x.Status == "Active" &&
                        x.JobRoleId == vm.JobRoleId))
                    ModelState.AddModelError(nameof(vm.TrainerRegistrationId),
                        "Select an active trainer of this training partner for the chosen job role.");
            }
        }

        if (!ModelState.IsValid)
        {
            await LoadListsAsync(vm);
            return View(vm);
        }

        var now = DateTime.UtcNow;
        _context.Batches.Add(new Batch
        {
            BatchId = vm.BatchId.Trim(),
            TemplateType = "Paid",
            SchemeId = vm.SchemeId,
            ProjectId = vm.ProjectId,
            TrainingCenterId = vm.TrainingCenterId,
            JobRoleId = vm.JobRoleId,
            TrainerRegistrationId = vm.TrainerRegistrationId,
            TPId = tp!.Id,
            BatchSize = vm.BatchSize,
            StartDate = vm.StartDate!.Value.Date,
            EndDate = vm.EndDate!.Value.Date,
            Status = "Approved",
            ApprovedOn = now,
            ApprovedByUserId = null,
            ApprovalRemarks = "Auto-approved",
            CreatedByUserId = userId,
            CreatedOn = now
        });

        try { await _context.SaveChangesAsync(); }
        catch (Exception)
        {
            _context.ChangeTracker.Clear();
            ModelState.AddModelError(string.Empty, await _context.Batches.AnyAsync(x => x.BatchId == vm.BatchId.Trim())
                ? "This Batch ID already exists." : "The batch could not be created. Please try again.");
            await LoadListsAsync(vm);
            return View(vm);
        }

        TempData["SuccessMessage"] = $"Paid batch {vm.BatchId.Trim()} created.";
        return RedirectToAction(nameof(Index));
    }

    // ---------------------------------------------------------------- cascading lists
    [HttpGet]
    public async Task<IActionResult> GetTps(int projectId)
    {
        var list = await (from a in _context.ProjectAllocation.AsNoTracking()
                          join t in _context.TPRegistrations.AsNoTracking() on a.TpId equals t.Id
                          where a.IsActive && a.ProjectId == projectId && a.Project.IsActive
                                && a.Project.ProjectApprovalStatus == "Approved" && a.Project.ProjectTypeId == PaidTypeId
                          orderby t.OrganizationName
                          select new { value = t.Id, text = t.OrganizationName }).ToListAsync();
        return Json(list);
    }

    [HttpGet]
    public async Task<IActionResult> GetCenters(int projectId, int tpId, int schemeId, int jobRoleId)
    {
        if (await GetAllocationAsync(projectId, tpId) == null) return Json(new List<object>());
        var tpUser = await _context.TPRegistrations.Where(t => t.Id == tpId).Select(t => t.ApplicationUserId).FirstOrDefaultAsync();
        if (string.IsNullOrEmpty(tpUser)) return Json(new List<object>());

        var list = await _context.TrainingCenter.AsNoTracking()
            .Where(c => c.Status == "Approved" && c.CreatedBy == tpId.ToString() && c.ProjectId == projectId &&
                        c.SchemeId == schemeId && c.JobRoleId == jobRoleId)
            .OrderBy(c => c.TrainingCenterName)
            .Select(c => new { value = c.Id, text = c.TrainingCenterCode != null ? c.TrainingCenterName + " (" + c.TrainingCenterCode + ")" : c.TrainingCenterName })
            .ToListAsync();
        return Json(list);
    }

    [HttpGet]
    public async Task<IActionResult> GetTrainers(int tpId, int jobRoleId)
    {
        var list = await _context.TrainerRegistration.AsNoTracking()
            .Where(t => t.TPId == tpId && t.JobRoleId == jobRoleId && t.IsActive && t.Status == "Active")
            .OrderBy(t => t.CandidateName)
            .Select(t => new { value = t.Id, text = t.CandidateName }).ToListAsync();
        return Json(list);
    }

    // ---------------------------------------------------------------- helpers
    private Task<ProjectAllocation?> GetAllocationAsync(int projectId, int tpId) =>
        _context.ProjectAllocation.AsNoTracking()
            .Where(a => a.IsActive && a.ProjectId == projectId && a.TpId == tpId && a.Project.IsActive &&
                        a.Project.ProjectApprovalStatus == "Approved" && a.Project.ProjectTypeId == PaidTypeId)
            .FirstOrDefaultAsync();

    private async Task LoadListsAsync(PaidBatchCreateVM vm)
    {
        vm.Projects = await (from p in _context.AdminProjects.AsNoTracking()
                             where p.IsActive && p.ProjectApprovalStatus == "Approved" && p.ProjectTypeId == PaidTypeId
                                   && _context.ProjectAllocation.Any(a => a.ProjectId == p.ProjectId && a.IsActive)
                             orderby p.ProjectName
                             select new SelectListItem { Value = p.ProjectId.ToString(), Text = p.ProjectName }).ToListAsync();

        vm.Schemes = await _context.Scheme.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.SchemeName)
            .Select(s => new SelectListItem { Value = s.SchemeId.ToString(), Text = s.SchemeName }).ToListAsync();

        var today = DateTime.Today;
        vm.JobRoles = await _context.JobRoles.AsNoTracking()
            .Where(j => j.IsActive && j.Status == "Approved" && (j.ValidTo == null || j.ValidTo >= today))
            .OrderBy(j => j.JobRoleTitle)
            .Select(j => new SelectListItem { Value = j.Id.ToString(), Text = j.JobRoleTitle + " (" + j.QPCode + ")" }).ToListAsync();

        // dependent lists are refilled so that a failed post keeps the selections
        //if (vm.ProjectId.HasValue)
        //    vm.Tps = ToItems(( ((JsonResult)await GetTps(vm.ProjectId.Value)).Value is null ? new List<object>() : new List<object>()));
        await RefillDependentAsync(vm);
    }

    private static List<SelectListItem> ToItems(IEnumerable<object> _) => new();

    private async Task RefillDependentAsync(PaidBatchCreateVM vm)
    {
        if (vm.ProjectId.HasValue)
            vm.Tps = await (from a in _context.ProjectAllocation.AsNoTracking()
                            join t in _context.TPRegistrations.AsNoTracking() on a.TpId equals t.Id
                            where a.IsActive && a.ProjectId == vm.ProjectId && a.Project.ProjectTypeId == PaidTypeId
                            orderby t.OrganizationName
                            select new SelectListItem { Value = t.Id.ToString(), Text = t.OrganizationName }).ToListAsync();

        if (vm.ProjectId.HasValue && vm.TpId.HasValue && vm.SchemeId.HasValue && vm.JobRoleId.HasValue)
        {
            var tpUser = await _context.TPRegistrations.Where(t => t.Id == vm.TpId).Select(t => t.ApplicationUserId).FirstOrDefaultAsync();
            vm.Centers = await _context.TrainingCenter.AsNoTracking()
                .Where(c => c.Status == "Approved" && c.CreatedBy == tpUser && c.ProjectId == vm.ProjectId &&
                            c.SchemeId == vm.SchemeId && c.JobRoleId == vm.JobRoleId)
                .OrderBy(c => c.TrainingCenterName)
                .Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.TrainingCenterName }).ToListAsync();
        }
        if (vm.TpId.HasValue && vm.JobRoleId.HasValue)
            vm.Trainers = await _context.TrainerRegistration.AsNoTracking()
                .Where(t => t.TPId == vm.TpId && t.JobRoleId == vm.JobRoleId && t.IsActive && t.Status == "Active")
                .OrderBy(t => t.CandidateName)
                .Select(t => new SelectListItem { Value = t.Id.ToString(), Text = t.CandidateName }).ToListAsync();
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var b = await _context.Batches.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.TemplateType == "Paid");
        if (b == null) return NotFound();

        var vm = new PaidBatchDetailsVM
        {
            Id = b.Id,
            BatchId = b.BatchId,
            Status = b.Status,
            StartDate = b.StartDate,
            EndDate = b.EndDate,
            BatchSize = b.BatchSize,
            ProjectName = await _context.AdminProjects.Where(p => p.ProjectId == b.ProjectId)
                .Select(p => p.ProjectName).FirstOrDefaultAsync(),
            TpName = await _context.TPRegistrations.Where(t => t.Id == b.TPId)
                .Select(t => t.OrganizationName).FirstOrDefaultAsync(),
            SchemeName = await _context.Scheme.Where(s => s.SchemeId == b.SchemeId)
                .Select(s => s.SchemeName).FirstOrDefaultAsync(),
            CenterName = await _context.TrainingCenter.Where(c => c.Id == b.TrainingCenterId)
                .Select(c => c.TrainingCenterName).FirstOrDefaultAsync(),
            JobRoleName = await _context.JobRoles.Where(j => j.Id == b.JobRoleId)
                .Select(j => j.JobRoleTitle).FirstOrDefaultAsync(),
            TrainerName = await _context.TrainerRegistration.Where(t => t.Id == b.TrainerRegistrationId)
                .Select(t => t.CandidateName).FirstOrDefaultAsync(),
            TrainingCompletedOn = b.TrainingCompletedOn
        };
        var states = await PaymentStatesAsync(new[] { b.Id });
        vm.PaymentState = states.TryGetValue(b.Id, out var s) ? s : null;

        vm.Candidates = await _context.BatchCandidates.AsNoTracking()
            .Where(x => x.BatchRecordId == id)
            .OrderBy(x => x.SourceCandidateId)
            .Select(x => new PaidBatchCandidateRowVM
            {
                SourceCandidateId = x.SourceCandidateId ?? "",
                CandidateName = x.Candidate!.CandidateName,
                Mobile = x.Candidate.MobileNumber,
                Email = x.Candidate.Email,
                Gender = x.Candidate.Gender,
                DOB = x.Candidate.DOB,
                Qualification = x.Candidate.Qualification,
                State = x.Candidate.State,
                District = x.Candidate.District,
                ProgramId = x.ProgramId,
                Status = x.Status,
                RegistrationId = _context.ProjectCandidateRegistrations
                    .Where(r => r.BatchRecordId == id && r.CandidateId == x.CandidateId)
                    .Select(r => (int?)r.Id).FirstOrDefault(),
                HasDocument = _context.ProjectCandidateRegistrations
                    .Any(r => r.BatchRecordId == id && r.CandidateId == x.CandidateId && r.DocumentPath != null),
                DocumentName = _context.ProjectCandidateRegistrations
                    .Where(r => r.BatchRecordId == id && r.CandidateId == x.CandidateId)
                    .Select(r => r.DocumentOriginalName).FirstOrDefault()
            }).ToListAsync();
        vm.AttendanceUploads = await _context.BatchAttendanceUploads.AsNoTracking()
    .Where(a => a.BatchRecordId == id)
    .OrderByDescending(a => a.UploadedOn)
    .ToListAsync();
        return View(vm);
    }
    [HttpGet]
    public async Task<IActionResult> DownloadAttendanceFile(int id)
    {
        var upload = await _context.BatchAttendanceUploads.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == id);
        if (upload == null) return NotFound();

        // Paid batches only
        var isPaid = await _context.Batches.AnyAsync(b =>
            b.Id == upload.BatchRecordId && b.TemplateType == "Paid");
        if (!isPaid) return NotFound();

        var full = AttendanceFiles.Resolve(_env, upload.FilePath);
        if (full == null) return NotFound();

        return PhysicalFile(full,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", upload.FileName);
    }
    // batch record Id -> payment state (only batches that have a Paid or Verified payment)
    private async Task<Dictionary<int, string>> PaymentStatesAsync(IEnumerable<int> batchIds)
    {
        var ids = batchIds.ToList();
        var rows = await _context.BatchPayments.AsNoTracking()
            .Where(p => ids.Contains(p.BatchRecordId) && (p.Status == "Paid" || p.Status == "Verified"))
            .Select(p => new { p.BatchRecordId, p.Status })
            .ToListAsync();
        return rows.ToDictionary(r => r.BatchRecordId, r => r.Status);   // one per batch: the unique index guarantees it
    }
}