using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using TSSC.Unified.Models;
using TSSC.Unified.ViewModel;
using iText.Commons.Internal.Runtime;
using Microsoft.AspNetCore.Identity;
using QUIZAPP.Models;
using QUIZAPP.Services;
using TSSC.Unified.Services;
using TSSC.Unified.Helpers;

namespace TSSC.Unified.Areas.TP.Controllers
{
    [Area("TP")]
    [Authorize(Roles = "TrainingPartner")]
    public class BatchController : Controller
    {
        private readonly AppdbContext _context;
        private readonly EmailService _emailService;
        private readonly UserManager<AppUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;
        private readonly IExcelTemplateService _templateService;
        private readonly ICandidateImportService _importService;
        private const decimal AttendanceThreshold = 75m;
        private readonly IAttendanceImportService _attendance;
        private readonly ProjectHelper _projectHelper;
        private string AttendanceRoot => Path.Combine(_environment.ContentRootPath, "App_Data", "batch-attendance");

        public BatchController(
            AppdbContext context,
            EmailService emailService,
            UserManager<AppUser> userManager,
            RoleManager<IdentityRole> roleManager,
            IConfiguration configuration,
            IWebHostEnvironment environment,
            IExcelTemplateService templateService, ICandidateImportService importService, IAttendanceImportService attendance, ProjectHelper projectHelper)
        {
            _context = context;
            _emailService = emailService;
            _userManager = userManager;
            _roleManager = roleManager;
            _configuration = configuration;
            _environment = environment;
            _templateService = templateService;
            _importService = importService;
            _attendance = attendance;
            _projectHelper = projectHelper;
        }

        // This assumes a numeric TPId claim is present after TP login.
        private int? GetCurrentTPId()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(userId))
                return null;

            return _context.TPRegistrations
                .Where(x => x.ApplicationUserId == userId)
                .Select(x => (int?)x.Id)
                .FirstOrDefault();
        }



        private async Task LoadDropdownsAsync(
    BatchVM vm,
    bool loadCenters = true,
    bool loadTrainers = true)
        {
            // Scheme dropdown
            vm.Schemes = await _context.Scheme
                .AsNoTracking()
                .Where(x => x.IsActive)
                .OrderBy(x => x.SchemeName)
                .Select(x => new SelectListItem
                {
                    Value = x.SchemeId.ToString(),
                    Text = x.SchemeName,
                    Selected = x.SchemeId == vm.SchemeId
                })
                .ToListAsync();

            // Project dropdown
            vm.Projects = await _context.AdminProjects
                .AsNoTracking()
                .Where(x => x.IsActive && x.ProjectApprovalStatus == "Approved")
                .OrderBy(x => x.ProjectName)
                .Select(x => new SelectListItem
                {
                    Value = x.ProjectId.ToString(),
                    Text = x.ProjectName,
                    Selected = x.ProjectId == vm.ProjectId
                })
                .ToListAsync();

            // Job Role dropdown
            vm.JobRoles = await _context.JobRoles
                .AsNoTracking()
                .Where(x => x.IsActive)
                .OrderBy(x => x.JobRoleTitle)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.JobRoleTitle,
                    Selected = x.Id == vm.JobRoleId
                })
                .ToListAsync();

            // Initialize dependent dropdowns
            vm.Centers = new List<SelectListItem>();
            vm.Trainers = new List<SelectListItem>();

            // Training Center dropdown
            if (loadCenters &&
                vm.SchemeId > 0 &&
                vm.ProjectId > 0 &&
                vm.JobRoleId > 0)
            {
                vm.Centers = await _context.TrainingCenter
                    .AsNoTracking()
                    .OrderBy(x => x.TrainingCenterName)
                    .Select(x => new SelectListItem
                    {
                        Value = x.Id.ToString(),
                        Text = x.TrainingCenterName +
                               " (" + Convert.ToString(x.TrainingCenterCode) + ")",
                        Selected = x.Id == vm.TrainingCenterId
                    })
                    .ToListAsync();
            }

            // Trainer dropdown
            var tpId = GetCurrentTPId();

            if (loadTrainers && tpId.HasValue)
            {
                vm.Trainers = await _context.TrainerRegistration
                    .AsNoTracking()
                    .Where(x =>
                        x.TPId == tpId.Value &&
                        x.IsActive)
                    .OrderBy(x => x.CandidateName)
                    .Select(x => new SelectListItem
                    {
                        Value = x.Id.ToString(),
                        Text = x.CandidateName,
                        Selected = x.Id == vm.TrainerRegistrationId
                    })
                    .ToListAsync();
            }
        }

        private async Task<string?> GetTemplateTypeAsync(int projectId)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            var typeId = await _context.ProjectAllocation
                .Where(a => a.IsActive && a.ProjectId == projectId
                         && a.Tp.ApplicationUserId == userId)
                .Select(a => (int?)a.Project.ProjectTypeId)
                .FirstOrDefaultAsync();

            return typeId switch
            {
                1 => "CSR",
                2 => "Paid",
                3 or 4 or 5 => "Government",
                _ => null
            };
        }
        //[HttpGet]
        //public async Task<IActionResult> Create(string templateType = "Paid")
        //{
        //    if (templateType != "Paid" && templateType != "CSR")
        //        return RedirectToAction(nameof(SelectTemplate));

        //    var model = new BatchVM
        //    {
        //        TemplateType = templateType,
        //        StartDate = DateTime.Today,
        //        EndDate = DateTime.Today
        //    };

        //    await LoadDropdownsAsync(model);
        //    return View(model);
        //}

        [HttpGet]
        public async Task<IActionResult> Create(int projectId)
        {
            var templateType = await GetTemplateTypeAsync(projectId);
            if (templateType is null) return NotFound();

            if (templateType == "Government")
                return RedirectToAction(nameof(CreateGovernment), new { projectId });

            // keeps the URL in the form Create?projectId=5&templateType=CSR
            if (Request.Query["templateType"] != templateType)
                return RedirectToAction(nameof(Create), new { projectId, templateType });

            var model = new BatchVM
            {
                ProjectId = projectId,
                TemplateType = templateType,
                StartDate = DateTime.Today,
                EndDate = DateTime.Today
            };

            await LoadDropdownsAsync(model);
            return View(model);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(BatchVM vm)
        {
            var tpId = GetCurrentTPId();
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!tpId.HasValue || string.IsNullOrEmpty(userId)) return Forbid();

            // 1.The allocation decides the project and the template type, never the form
            var access = await _projectHelper.GetProjectAccessAsync(vm.ProjectId ?? 0);
            if (access == null) return Forbid();
            var templateType = access.TemplateType;
            vm.TemplateType = templateType;
            vm.ProjectId = access.ProjectId;

            // 2. Batch ID (unique globally)
            var batchId = vm.BatchId?.Trim();
            if (string.IsNullOrWhiteSpace(batchId))
                ModelState.AddModelError(nameof(vm.BatchId), "Batch ID is required.");
            else if (await _context.Batches.AnyAsync(x => x.BatchId == batchId))
                ModelState.AddModelError(nameof(vm.BatchId), "This Batch ID already exists.");

            // 3. Dates
            if (vm.EndDate.Date < vm.StartDate.Date)
                ModelState.AddModelError(nameof(vm.EndDate), "End Date cannot be earlier than Start Date.");

            // 4. Masters (rules agreed: scheme active; job role approved + active; center approved + own + matching;
            //    trainer active, own TP, matching job role)
            if (!await _context.Scheme.AnyAsync(x => x.SchemeId == vm.SchemeId && x.IsActive))
                ModelState.AddModelError(nameof(vm.SchemeId), "Select a valid active scheme.");

            if (!await _context.JobRoles.AnyAsync(x =>
                    x.Id == vm.JobRoleId && x.IsActive && x.Status == "Approved"))
                ModelState.AddModelError(nameof(vm.JobRoleId), "Select a valid approved job role.");

            if (!await _context.TrainingCenter.AnyAsync(x =>
        x.Id == vm.TrainingCenterId && x.Status == "Approved" && x.CreatedBy == tpId.ToString() &&
        x.SchemeId == vm.SchemeId && x.ProjectId == access.ProjectId && x.JobRoleId == vm.JobRoleId))
                ModelState.AddModelError(nameof(vm.TrainingCenterId),
                    "Select one of your approved training centers for this scheme, project and job role.");

            if (!await _context.TrainerRegistration.AnyAsync(x =>
                    x.Id == vm.TrainerRegistrationId && x.TPId == tpId.Value &&
                    x.IsActive && x.Status == "Active" && x.JobRoleId == vm.JobRoleId))
                ModelState.AddModelError(nameof(vm.TrainerRegistrationId),
                    "Select an active trainer registered under your account for this job role.");

            // 5. File checks, then parse (no database writes yet)
            CandidateParseResult? parse = null;
            if (vm.CandidateFile == null || vm.CandidateFile.Length == 0)
                ModelState.AddModelError(nameof(vm.CandidateFile), "Please upload an Excel file containing candidates.");
            else if (!string.Equals(Path.GetExtension(vm.CandidateFile.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
                ModelState.AddModelError(nameof(vm.CandidateFile), "Only .xlsx Excel files are supported.");
            else if (vm.CandidateFile.Length > 5 * 1024 * 1024)
                ModelState.AddModelError(nameof(vm.CandidateFile), "The Excel file cannot exceed 5 MB.");
            else if (ModelState.IsValid)
            {
                parse = _importService.Parse(vm.CandidateFile, templateType!, batchId!);
                if (!parse.Success)
                {
                    ViewBag.ImportErrors = parse.Errors;
                    ModelState.AddModelError(nameof(vm.CandidateFile),
                        $"The Excel file has {parse.Errors.Count} error(s). Nothing was saved. See the list below.");
                    await LogUploadAsync(null, templateType!, vm.CandidateFile.FileName, userId,
                        0, 0, parse.Errors.Count, "Failed", parse.Errors);
                }
            }
            if (parse is { Success: true } && access.Target > 0)
            {
                var used = await _context.BatchCandidates
                    .CountAsync(bc => bc.Batch!.ProjectId == access.ProjectId && bc.Batch.TPId == tpId.Value);
                if (used + parse.Rows.Count > access.Target)
                    ModelState.AddModelError(nameof(vm.CandidateFile),
                        $"This upload would bring the project to {used + parse.Rows.Count} candidates, above its target of {access.Target} ({used} already enrolled).");
            }
            if (!ModelState.IsValid)
            {
                await LoadDropdownsAsync(vm);
                return View(vm);
            }

            // 6. One transaction: batch + candidates
            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var now = DateTime.UtcNow;
                var batch = new Batch
                {
                    BatchId = batchId!,
                    TemplateType = templateType!,                       // was missing before
                    SchemeId = vm.SchemeId,
                    ProjectId = access.ProjectId,
                    TrainingCenterId = vm.TrainingCenterId,
                    JobRoleId = vm.JobRoleId,
                    TrainerRegistrationId = vm.TrainerRegistrationId,
                    TPId = tpId.Value,
                    StartDate = vm.StartDate.Date,
                    EndDate = vm.EndDate.Date,
                    Status = "Approved",                                // auto-approved for now
                    ApprovedOn = now,
                    ApprovedByUserId = null,
                    ApprovalRemarks = "Auto-approved",
                    CreatedByUserId = userId,
                    CreatedOn = now
                };
                _context.Batches.Add(batch);
                await _context.SaveChangesAsync();

                var save = await _importService.SaveAsync(batch, templateType!, parse!.Rows, removeMissing: false);
                if (save.Errors.Count > 0)
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    ViewBag.ImportErrors = save.Errors;
                    ModelState.AddModelError(nameof(vm.CandidateFile),
                        $"The Excel file has {save.Errors.Count} error(s). Nothing was saved. See the list below.");
                    await LogUploadAsync(null, templateType!, vm.CandidateFile!.FileName, userId,
                        parse.Rows.Count, 0, save.Errors.Count, "Failed", save.Errors);
                    await LoadDropdownsAsync(vm);
                    return View(vm);
                }

                await LogUploadAsync(batch.Id, templateType!, vm.CandidateFile!.FileName, userId,
                    parse.Rows.Count, parse.Rows.Count, 0, "Success", null);
                await tx.CommitAsync();

                TempData["SuccessMessage"] =
                    $"{templateType} batch {batch.BatchId} created. Candidates: {parse.Rows.Count} " +
                    $"(new {save.NewCandidates}, existing {save.ReusedCandidates}).";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                ModelState.AddModelError(string.Empty, await _context.Batches.AnyAsync(x => x.BatchId == batchId)
                    ? "This Batch ID already exists."
                    : "The batch could not be created due to a processing error. Please try again.");
                await LoadDropdownsAsync(vm);
                return View(vm);
            }
        }

        private async Task LogUploadAsync(int? batchRecordId, string templateType, string fileName, string userId,
            int total, int success, int failed, string status, IEnumerable<ImportError>? errors)
        {
            _context.BatchUploadLogs.Add(new BatchUploadLog
            {
                BatchRecordId = batchRecordId,
                TemplateType = templateType,
                FileName = Path.GetFileName(fileName),
                UploadedByUserId = userId,
                TotalRows = total,
                SuccessRows = success,
                FailedRows = failed,
                Status = status,
                ErrorReport = errors == null ? null :
                    string.Join(Environment.NewLine, errors.Select(e => $"Row {e.Row} | {e.Column} | {e.Message}"))
            });
            await _context.SaveChangesAsync();
        }



        private static string GenerateTemporaryPassword()
        {
            const string lowercase = "abcdefghijkmnopqrstuvwxyz";
            const string uppercase = "ABCDEFGHJKLMNPQRSTUVWXYZ";
            const string digits = "0123456789";

            var random = System.Security.Cryptography.RandomNumberGenerator.GetBytes(8);

            var password = new char[8];

            password[0] = uppercase[random[0] % uppercase.Length];
            password[1] = lowercase[random[1] % lowercase.Length];
            password[2] = digits[random[2] % digits.Length];

            const string allChars = lowercase + uppercase + digits;

            for (int i = 3; i < 8; i++)
            {
                password[i] = allChars[random[i] % allChars.Length];
            }

            // Shuffle the characters
            for (int i = password.Length - 1; i > 0; i--)
            {
                int j = random[i] % (i + 1);
                (password[i], password[j]) = (password[j], password[i]);
            }

            return new string(password);
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var tpId = GetCurrentTPId();

            var batches = await _context.Batches
                .AsNoTracking()
                .Where(x => x.TPId == tpId)
                .OrderByDescending(x => x.CreatedOn)
                .Select(x => new BatchIndexVM
                {
                    Id = x.Id,
                    BatchId = x.BatchId,
                    TemplateType = x.TemplateType,     // add this
                    StartDate = x.StartDate,
                    EndDate = x.EndDate,
                    Status = x.Status,
                    CreatedOn = x.CreatedOn,

                    // Approval information
                    ApprovalRemarks = x.ApprovalRemarks,
                    ApprovedOn = x.ApprovedOn,

                    CandidateCount = x.Candidates.Count(),

                    ProjectName = _context.AdminProjects
                        .Where(p => p.ProjectId == x.ProjectId)
                        .Select(p => p.ProjectName)
                        .FirstOrDefault(),

                    SchemeName = _context.Scheme
                        .Where(s => s.SchemeId == x.SchemeId)
                        .Select(s => s.SchemeName)
                        .FirstOrDefault(),

                    CenterName = _context.TrainingCenter
                        .Where(c => c.Id == x.TrainingCenterId)
                        .Select(c => c.TrainingCenterName)
                        .FirstOrDefault(),

                    JobRoleName = _context.JobRoles
                        .Where(j => j.Id == x.JobRoleId)
                        .Select(j => j.JobRoleTitle)
                        .FirstOrDefault(),

                    TrainerName = _context.TrainerRegistration
                        .Where(t => t.Id == x.TrainerRegistrationId)
                        .Select(t => t.CandidateName)
                        .FirstOrDefault(),

                    // Latest monitoring details for this batch
                    MonitoringDateTime = _context.BatchMonitorings
                        .Where(m => m.BatchId == x.Id)
                        .OrderByDescending(m => m.CreatedOn)
                        .Select(m => (DateTime?)m.MonitoringDateTime)
                        .FirstOrDefault(),

                    MonitoringStatus = _context.BatchMonitorings
                        .Where(m => m.BatchId == x.Id)
                        .OrderByDescending(m => m.CreatedOn)
                        .Select(m => m.Status)
                        .FirstOrDefault(),
                    CurrentAttendanceUploadId = _context.BatchAttendanceUploads
                    .Where(u => u.BatchRecordId == x.Id && u.IsCurrent)
                    .Select(u => (int?)u.Id).FirstOrDefault(),
                })
                .ToListAsync();
            var ids = batches.Select(m => m.Id).ToList();

            var stats = await _context.BatchAttendances.AsNoTracking()
                .Where(a => ids.Contains(a.BatchRecordId))
                .GroupBy(a => a.BatchRecordId)
                .Select(g => new
                {
                    Id = g.Key,
                    Marked = g.Count(),
                    Present = g.Count(a => a.Status == "Present")
                })
                .ToDictionaryAsync(x => x.Id);

            foreach (var m in batches)
                if (stats.TryGetValue(m.Id, out var s))
                {
                    m.AttendanceMarked = s.Marked;
                    m.AttendancePresent = s.Present;
                }

            return View(batches);
        }




        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var tpId = GetCurrentTPId();
            var isAdmin = User.IsInRole("Admin");

            var batch = await _context.Batches
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id &&
                                          (isAdmin || (tpId.HasValue && x.TPId == tpId.Value)));
            if (batch == null)
                return NotFound();


            var model = new BatchDetailsVM
            {
                Id = batch.Id,
                BatchId = batch.BatchId,
                TemplateType = batch.TemplateType,            // new
                ApprovedOn = batch.ApprovedOn,                // new
                ApprovalRemarks = batch.ApprovalRemarks,      // new
                SchemeId = batch.SchemeId ?? 0,
                ProjectId = batch.ProjectId ?? 0,
                TrainingCenterId = batch.TrainingCenterId ?? 0,
                JobRoleId = batch.JobRoleId ?? 0,
                TrainerRegistrationId = batch.TrainerRegistrationId ?? 0,
                StartDate = batch.StartDate,
                EndDate = batch.EndDate,
                Status = batch.Status,
                CreatedOn = batch.CreatedOn,
                TrainingCompletedOn = batch.TrainingCompletedOn,
                AssessmentScheduledDate = batch.AssessmentScheduledDate,
                AssessmentStartTime = batch.AssessmentStartTime,
                AssessmentMode = batch.AssessmentMode,
                AssessmentAgencyName = await _context.AssessmentAgency
    .Where(a => a.Id == batch.AssessmentAgencyRefId)
    .Select(a => a.AgencyName)
    .FirstOrDefaultAsync(),
                SchemeName = await _context.Scheme
                    .Where(x => x.SchemeId == batch.SchemeId)
                    .Select(x => x.SchemeName)
                    .FirstOrDefaultAsync(),

                ProjectName = await _context.AdminProjects
                    .Where(x => x.ProjectId == batch.ProjectId)
                    .Select(x => x.ProjectName)
                    .FirstOrDefaultAsync(),

                CenterName = await _context.TrainingCenter
                    .Where(x => x.Id == batch.TrainingCenterId)
                    .Select(x => x.TrainingCenterName)
                    .FirstOrDefaultAsync(),

                JobRoleName = await _context.JobRoles
                    .Where(x => x.Id == batch.JobRoleId)
                    .Select(x => x.JobRoleTitle)
                    .FirstOrDefaultAsync(),

                TrainerName = await _context.TrainerRegistration
                    .Where(x => x.Id == batch.TrainerRegistrationId)
                    .Select(x => x.CandidateName)
                    .FirstOrDefaultAsync(),

                TotalCandidates = await _context.BatchCandidates
                    .CountAsync(x => x.BatchRecordId == batch.Id)

            };

            model.Candidates = await _context.BatchCandidates
                .AsNoTracking()
                .Where(x => x.BatchRecordId == batch.Id)
                .OrderBy(x => x.SourceCandidateId)            // new
                .Select(x => new BatchCandidateDetailsVM
                {
                    CandidateId = x.Candidate.Id,
                    CandidateName = x.Candidate.CandidateName,
                    DOB = x.Candidate.DOB,
                    MobileNumber = x.Candidate.MobileNumber,
                    Email = x.Candidate.Email,
                    Gender = x.Candidate.Gender,
                    Qualification = x.Candidate.Qualification,
                    State = x.Candidate.State,
                    District = x.Candidate.District,

                    SourceCandidateId = x.SourceCandidateId,
                    ProgramId = x.ProgramId,
                    EnrollmentDate = x.EnrollmentDate,
                    Status = x.Status,

                    CourseOrJobRole = x.CourseOrJobRole,
                    TrainingStartDate = x.TrainingStartDate,
                    TrainingEndDate = x.TrainingEndDate,

                    AssessmentStatus = x.AssessmentStatus,
                    AssessmentScore = x.AssessmentScore,

                    CertificationStatus = x.CertificationStatus,
                    CertificateNumber = x.CertificateNumber,

                    PlacementStatus = x.PlacementStatus,
                    EmployerName = x.EmployerName,
                    PlacementDate = x.PlacementDate,
                    ConsentOrRecordReference = x.ConsentOrRecordReference,
                    Remarks = x.Remarks,
                    RegistrationId = _context.ProjectCandidateRegistrations
    .Where(r => r.BatchRecordId == batch.Id && r.CandidateId == x.CandidateId)
    .Select(r => (int?)r.Id).FirstOrDefault(),
                    HasDocument = _context.ProjectCandidateRegistrations
    .Any(r => r.BatchRecordId == batch.Id && r.CandidateId == x.CandidateId && r.DocumentPath != null),
                    DocumentName = _context.ProjectCandidateRegistrations
    .Where(r => r.BatchRecordId == batch.Id && r.CandidateId == x.CandidateId)
    .Select(r => r.DocumentOriginalName).FirstOrDefault(),
                })
                .ToListAsync();

            model.UploadHistory = await _context.BatchUploadLogs
            .AsNoTracking()
            .Where(l => l.BatchRecordId == batch.Id && l.TemplateType != "Attendance")
            .OrderByDescending(l => l.UploadedOn)
            .Take(10)
            .ToListAsync();

            if (batch.TemplateType is "CSR" or "Paid")
                model.AttendanceUploads = await _context.BatchAttendanceUploads.AsNoTracking()
                    .Where(u => u.BatchRecordId == batch.Id)
                    .OrderByDescending(u => u.UploadedOn).Take(10).ToListAsync();
            if (batch.TemplateType == "Paid")
            {
                // the unique index allows only one Paid/Verified payment per batch
                model.PaymentState = await _context.BatchPayments.AsNoTracking()
                    .Where(p => p.BatchRecordId == batch.Id && (p.Status == "Paid" || p.Status == "Verified"))
                    .Select(p => p.Status)
                    .FirstOrDefaultAsync();
            }
            else if (batch.TemplateType == "CSR")
            {
                model.CertificatesIssued = await _context.BatchCertificates.AsNoTracking()
                    .CountAsync(c => c.BatchRecordId == batch.Id && c.Status == "Issued");
            }
            return View(model);
        }




        private static Task<List<CandidateExcelRow>> ReadCandidatesAsync(IFormFile file)
        {
            var candidates = new List<CandidateExcelRow>();

            using var stream = file.OpenReadStream();
            using var workbook = new XLWorkbook(stream);

            var worksheet = workbook.Worksheets.FirstOrDefault();

            if (worksheet == null || worksheet.FirstRowUsed() == null)
                throw new InvalidDataException("The Excel worksheet is empty.");

            var headerRow = worksheet.FirstRowUsed().RowNumber();
            var lastColumn = worksheet.Row(headerRow).LastCellUsed()?.Address.ColumnNumber ?? 0;
            var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? headerRow;

            // Normalize headers so "Candidate Name*" and "Candidate Name"
            // are treated as the same header.
            static string NormalizeHeader(string? header)
            {
                return (header ?? string.Empty)
                    .Trim()
                    .TrimEnd('*')
                    .Trim()
                    .ToLowerInvariant()
                    .Replace(" ", "")
                    .Replace("-", "")
                    .Replace("/", "")
                    .Replace(".", "");
            }

            var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int column = 1; column <= lastColumn; column++)
            {
                var header = NormalizeHeader(worksheet.Cell(headerRow, column).GetString());

                if (string.IsNullOrWhiteSpace(header))
                    continue;

                if (columns.ContainsKey(header))
                    throw new InvalidDataException(
                        $"Duplicate Excel column header '{worksheet.Cell(headerRow, column).GetString()}'.");

                columns[header] = column;
            }

            // Resolve supported header aliases.
            int FindColumn(params string[] aliases)
            {
                foreach (var alias in aliases)
                {
                    if (columns.TryGetValue(NormalizeHeader(alias), out var column))
                        return column;
                }

                return 0;
            }

            // Required fields shared by both templates.
            int nameColumn = FindColumn("Candidate Name", "CandidateName");
            int dobColumn = FindColumn("Date of Birth", "DOB");
            int mobileColumn = FindColumn("Mobile Number", "MobileNumber", "Mobile");
            int emailColumn = FindColumn("Email", "Email Address", "EmailAddress");

            if (nameColumn == 0)
                throw new InvalidDataException("Excel must contain a Candidate Name column.");

            if (dobColumn == 0)
                throw new InvalidDataException("Excel must contain a Date of Birth column.");

            if (mobileColumn == 0)
                throw new InvalidDataException("Excel must contain a Mobile Number column.");

            if (emailColumn == 0)
                throw new InvalidDataException("Excel must contain an Email column.");

            // Optional columns.
            int candidateIdColumn = FindColumn("Candidate ID", "CandidateId");
            int programIdColumn = FindColumn("Program ID", "ProgramId");
            int batchIdColumn = FindColumn("Batch ID", "BatchId");
            int genderColumn = FindColumn("Gender");
            int qualificationColumn = FindColumn("Qualification");
            int stateColumn = FindColumn("State");
            int districtColumn = FindColumn("District");
            int courseColumn = FindColumn("Course or Job Role", "CourseOrJobRole", "Job Role");
            int enrollmentDateColumn = FindColumn("Enrollment Date");
            int trainingStartDateColumn = FindColumn("Training Start Date");
            int trainingEndDateColumn = FindColumn("Training End Date");
            int assessmentStatusColumn = FindColumn("Assessment Status");
            int assessmentScoreColumn = FindColumn("Assessment Score");
            int certificationStatusColumn = FindColumn("Certification Status");
            int certificateNumberColumn = FindColumn("Certificate Number");
            int placementStatusColumn = FindColumn("Placement Status");
            int employerNameColumn = FindColumn("Employer Name");
            int placementDateColumn = FindColumn("Placement Date");
            int consentColumn = FindColumn("Consent or Record Reference");
            int remarksColumn = FindColumn("Remarks");

            string ReadCell(int row, int column)
            {
                if (column == 0)
                    return string.Empty;

                var cell = worksheet.Cell(row, column);

                if (cell.IsEmpty())
                    return string.Empty;

                // Preserve Excel date values and numeric values.
                if (cell.DataType == XLDataType.DateTime)
                    return cell.GetDateTime().ToString("yyyy-MM-dd");

                return cell.GetFormattedString().Trim();
            }

            string? ReadOptional(int row, int column)
            {
                var value = ReadCell(row, column);
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }

            DateTime? ReadDate(int row, int column, string fieldName)
            {
                var value = ReadOptional(row, column);

                if (string.IsNullOrWhiteSpace(value))
                    return null;

                var cell = worksheet.Cell(row, column);

                if (cell.DataType == XLDataType.DateTime)
                    return cell.GetDateTime().Date;

                if (DateTime.TryParse(value, out var date))
                    return date.Date;

                throw new InvalidDataException(
                    $"Invalid {fieldName} at Excel row {row}. Use a valid Excel date.");
            }

            decimal? ReadScore(int row, int column)
            {
                var value = ReadOptional(row, column);

                if (value == null)
                    return null;

                if (decimal.TryParse(
                    value,
                    System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var score))
                {
                    return score;
                }

                if (decimal.TryParse(value, out score))
                    return score;

                throw new InvalidDataException(
                    $"Invalid Assessment Score at Excel row {row}.");
            }

            var emailValidator =
                new System.ComponentModel.DataAnnotations.EmailAddressAttribute();

            var seenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenMobiles = new HashSet<string>(StringComparer.Ordinal);

            for (int row = headerRow + 1; row <= lastRow; row++)
            {
                var name = ReadCell(row, nameColumn);
                var dob = ReadCell(row, dobColumn);
                var mobile = ReadCell(row, mobileColumn);
                var email = ReadCell(row, emailColumn);

                // Skip completely empty rows.
                if (string.IsNullOrWhiteSpace(name) &&
                    string.IsNullOrWhiteSpace(dob) &&
                    string.IsNullOrWhiteSpace(mobile) &&
                    string.IsNullOrWhiteSpace(email))
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(name))
                    throw new InvalidDataException(
                        $"Candidate Name is missing at Excel row {row}.");

                if (string.IsNullOrWhiteSpace(dob))
                    throw new InvalidDataException(
                        $"Date of Birth is missing at Excel row {row}.");

                if (!DateTime.TryParse(dob, out var parsedDob))
                    throw new InvalidDataException(
                        $"Invalid Date of Birth at Excel row {row}.");

                if (parsedDob.Date > DateTime.Today)
                    throw new InvalidDataException(
                        $"Date of Birth cannot be in the future at Excel row {row}.");

                if (string.IsNullOrWhiteSpace(mobile))
                    throw new InvalidDataException(
                        $"Mobile Number is missing at Excel row {row}.");

                if (mobile.Length > 20)
                    throw new InvalidDataException(
                        $"Mobile Number is too long at Excel row {row}.");

                if (string.IsNullOrWhiteSpace(email) || !emailValidator.IsValid(email))
                    throw new InvalidDataException(
                        $"A valid Email is required at Excel row {row}.");

                if (!seenEmails.Add(email.Trim()))
                    throw new InvalidDataException(
                        $"Duplicate Email '{email}' at Excel row {row}.");

                if (!seenMobiles.Add(mobile.Trim()))
                    throw new InvalidDataException(
                        $"Duplicate Mobile Number '{mobile}' at Excel row {row}.");

                candidates.Add(new CandidateExcelRow
                {
                    CandidateId = ReadOptional(row, candidateIdColumn),
                    ProgramId = ReadOptional(row, programIdColumn),
                    BatchId = ReadOptional(row, batchIdColumn),

                    CandidateName = name,
                    DOB = parsedDob,
                    MobileNumber = mobile.Trim(),
                    Email = email.Trim(),

                    Gender = ReadOptional(row, genderColumn),
                    Qualification = ReadOptional(row, qualificationColumn),
                    State = ReadOptional(row, stateColumn),
                    District = ReadOptional(row, districtColumn),

                    CourseOrJobRole = ReadOptional(row, courseColumn),

                    EnrollmentDate = ReadDate(row, enrollmentDateColumn, "Enrollment Date"),
                    TrainingStartDate = ReadDate(row, trainingStartDateColumn, "Training Start Date"),
                    TrainingEndDate = ReadDate(row, trainingEndDateColumn, "Training End Date"),

                    AssessmentStatus = ReadOptional(row, assessmentStatusColumn),
                    AssessmentScore = ReadScore(row, assessmentScoreColumn),

                    CertificationStatus = ReadOptional(row, certificationStatusColumn),
                    CertificateNumber = ReadOptional(row, certificateNumberColumn),

                    PlacementStatus = ReadOptional(row, placementStatusColumn),
                    EmployerName = ReadOptional(row, employerNameColumn),
                    PlacementDate = ReadDate(row, placementDateColumn, "Placement Date"),

                    ConsentOrRecordReference = ReadOptional(row, consentColumn),
                    Remarks = ReadOptional(row, remarksColumn)
                });
            }

            if (candidates.Count == 0)
                throw new InvalidDataException("The Excel file contains no candidate records.");

            return Task.FromResult(candidates);
        }


        [HttpGet]
        public async Task<IActionResult> GetCenters(int schemeId, int projectId, int jobRoleId)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (schemeId <= 0 || projectId <= 0 || jobRoleId <= 0 || string.IsNullOrEmpty(userId))
                return Json(new List<object>());

            var centers = await _context.TrainingCenter.AsNoTracking()
                .Where(x => x.SchemeId == schemeId && x.ProjectId == projectId &&
                            x.JobRoleId == jobRoleId && x.Status == "Approved")
                .OrderBy(x => x.TrainingCenterName)
                .Select(x => new
                {
                    value = x.Id,
                    text = x.TrainingCenterCode != null
                        ? x.TrainingCenterName + " (" + x.TrainingCenterCode + ")"
                        : x.TrainingCenterName
                }).ToListAsync();

            return Json(centers);
        }

        [HttpGet]
        public async Task<IActionResult> GetTrainers(int jobRoleId)
        {
            var tpId = GetCurrentTPId();
            if (!tpId.HasValue || jobRoleId <= 0) return Json(new List<object>());

            var trainers = await _context.TrainerRegistration.AsNoTracking()
                .Where(x => x.TPId == tpId.Value && x.JobRoleId == jobRoleId &&
                            x.IsActive && x.Status == "Active")
                .OrderBy(x => x.CandidateName)
                .Select(x => new { value = x.Id, text = x.CandidateName }).ToListAsync();

            return Json(trainers);
        }

        [HttpGet]
        public async Task<IActionResult> Reupload(int id)
        {
            var vm = await BuildReuploadVMAsync(id);
            return vm == null ? NotFound() : View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reupload(BatchReuploadVM input)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var vm = await BuildReuploadVMAsync(input.Id);       // batch must belong to this TP
            if (vm == null || string.IsNullOrEmpty(userId)) return NotFound();

            vm.CandidateFile = input.CandidateFile;
            vm.ConfirmReplace = input.ConfirmReplace;

            // Replace guard (single place; extended later for certificates)
            var guard = await _importService.CanReplaceCandidatesAsync(vm.Id);
            if (!guard.Allowed)
                ModelState.AddModelError(string.Empty, guard.Reason ?? "Candidates cannot be replaced for this batch.");

            if (!input.ConfirmReplace)
                ModelState.AddModelError(nameof(input.ConfirmReplace), "Please confirm that the candidate list will be replaced.");

            var file = input.CandidateFile;
            CandidateParseResult? parse = null;

            if (file == null || file.Length == 0)
                ModelState.AddModelError(nameof(input.CandidateFile), "Please select the Excel file.");
            else if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
                ModelState.AddModelError(nameof(input.CandidateFile), "Only .xlsx files are supported.");
            else if (file.Length > 5 * 1024 * 1024)
                ModelState.AddModelError(nameof(input.CandidateFile), "The Excel file cannot exceed 5 MB.");
            else if (ModelState.IsValid)
            {
                parse = _importService.Parse(file, vm.TemplateType, vm.BatchId);
                if (!parse.Success)
                {
                    ViewBag.ImportErrors = parse.Errors;
                    ModelState.AddModelError(nameof(input.CandidateFile),
                        $"The Excel file has {parse.Errors.Count} error(s). Nothing was changed.");
                    await LogUploadAsync(vm.Id, vm.TemplateType, file.FileName, userId,
                        0, 0, parse.Errors.Count, "Failed", parse.Errors);
                }
            }

            if (!ModelState.IsValid) return View(vm);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var batch = await _context.Batches.FirstAsync(b => b.Id == vm.Id);
                var save = await _importService.SaveAsync(batch, vm.TemplateType, parse!.Rows, removeMissing: true);

                if (save.Errors.Count > 0)
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    ViewBag.ImportErrors = save.Errors;
                    ModelState.AddModelError(nameof(input.CandidateFile),
                        $"The Excel file has {save.Errors.Count} error(s). Nothing was changed.");
                    await LogUploadAsync(vm.Id, vm.TemplateType, file!.FileName, userId,
                        parse.Rows.Count, 0, save.Errors.Count, "Failed", save.Errors);
                    return View(vm);
                }

                batch.UpdatedOn = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                await LogUploadAsync(vm.Id, vm.TemplateType, file!.FileName, userId,
                    parse.Rows.Count, parse.Rows.Count, 0, "Success", null);
                await tx.CommitAsync();

                TempData["SuccessMessage"] =
                    $"Batch {vm.BatchId} updated. Added {save.EnrollmentsAdded}, updated {save.EnrollmentsUpdated}, " +
                    $"removed {save.EnrollmentsRemoved}.";
                return RedirectToAction(nameof(Details), new { id = vm.Id });
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                ModelState.AddModelError(string.Empty, "The candidate list could not be updated. Please try again.");
                return View(vm);
            }
        }

        private async Task<BatchReuploadVM?> BuildReuploadVMAsync(int id)
        {
            var tpId = GetCurrentTPId();
            if (!tpId.HasValue) return null;

            var batch = await _context.Batches.AsNoTracking()
                .FirstOrDefaultAsync(b => b.Id == id && b.TPId == tpId.Value &&
                                          (b.TemplateType == "CSR" || b.TemplateType == "Paid"));
            if (batch == null) return null;

            return new BatchReuploadVM
            {
                Id = batch.Id,
                BatchId = batch.BatchId,
                TemplateType = batch.TemplateType,
                CurrentCandidateCount = await _context.BatchCandidates.CountAsync(x => x.BatchRecordId == batch.Id)
            };
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var tpId = GetCurrentTPId();

            var batch = await _context.Batches
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && x.TPId == tpId);

            if (batch == null)
                return NotFound();

            var vm = new EditBatchVM
            {
                Id = batch.Id,
                BatchId = batch.BatchId,
                SchemeId = batch.SchemeId.Value,
                ProjectId = batch.ProjectId.Value,
                TrainingCenterId = batch.TrainingCenterId.Value,
                JobRoleId = batch.JobRoleId.Value,
                TrainerRegistrationId = batch.TrainerRegistrationId.Value,
                StartDate = batch.StartDate,
                EndDate = batch.EndDate,

                // CandidateFile is optional; the user uploads it on the Edit page.
                CandidateFile = null
            };

            await LoadEditDropdownsAsync(vm);

            return View(vm);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(EditBatchVM vm)
        {
            var tpId = GetCurrentTPId();

            if (!tpId.HasValue)
                return Forbid();

            var batch = await _context.Batches
                .FirstOrDefaultAsync(x => x.Id == vm.Id && x.TPId == tpId.Value);

            if (batch == null)
                return NotFound();

            // 1. Validate Template Type
            var templateType = vm.TemplateType?.Trim();

            if (string.IsNullOrWhiteSpace(templateType) ||
                !(templateType.Equals("Paid", StringComparison.OrdinalIgnoreCase) ||
                  templateType.Equals("CSR", StringComparison.OrdinalIgnoreCase)))
            {
                ModelState.AddModelError(
                    nameof(vm.TemplateType),
                    "Select either the Paid or CSR template.");
            }
            else
            {
                templateType = templateType.Equals(
                    "CSR", StringComparison.OrdinalIgnoreCase) ? "CSR" : "Paid";

                vm.TemplateType = templateType;
            }

            // 2. Validate Batch ID
            var normalizedBatchId = vm.BatchId?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(normalizedBatchId))
            {
                ModelState.AddModelError(
                    nameof(vm.BatchId),
                    "Batch ID is required.");
            }
            else
            {
                var duplicateBatchId = await _context.Batches.AnyAsync(x =>
                    x.Id != vm.Id &&
                    x.TPId == tpId.Value &&
                    x.BatchId == normalizedBatchId);

                if (duplicateBatchId)
                {
                    ModelState.AddModelError(
                        nameof(vm.BatchId),
                        "This Batch ID already exists.");
                }
            }

            // 3. Validate Dates
            if (vm.EndDate.Date < vm.StartDate.Date)
            {
                ModelState.AddModelError(
                    nameof(vm.EndDate),
                    "End Date cannot be earlier than Start Date.");
            }

            // 4. Validate Scheme
            var schemeExists = await _context.Scheme.AnyAsync(s =>
                s.SchemeId == vm.SchemeId && s.IsActive);

            if (!schemeExists)
            {
                ModelState.AddModelError(
                    nameof(vm.SchemeId),
                    "Select a valid active scheme.");
            }

            // 5. Validate Project
            var projectExists = await _context.AdminProjects.AnyAsync(p =>
                p.ProjectId == vm.ProjectId && p.IsActive && p.ProjectApprovalStatus == "Approved");

            if (!projectExists)
            {
                ModelState.AddModelError(
                    nameof(vm.ProjectId),
                    "Select a valid active project.");
            }

            // 6. Validate Training Center
            var centerExists = await _context.TrainingCenter.AnyAsync(c =>
                c.Id == vm.TrainingCenterId);

            if (!centerExists)
            {
                ModelState.AddModelError(
                    nameof(vm.TrainingCenterId),
                    "Select a valid training center.");
            }

            // 7. Validate Job Role
            var jobRoleExists = await _context.JobRoles.AnyAsync(j =>
                j.Id == vm.JobRoleId && j.IsActive);

            if (!jobRoleExists)
            {
                ModelState.AddModelError(
                    nameof(vm.JobRoleId),
                    "Select a valid active job role.");
            }

            // 8. Validate Trainer belongs to current TP
            var trainerExists = await _context.TrainerRegistration.AnyAsync(t =>
                t.Id == vm.TrainerRegistrationId &&
                t.TPId == tpId.Value &&
                t.IsActive);

            if (!trainerExists)
            {
                ModelState.AddModelError(
                    nameof(vm.TrainerRegistrationId),
                    "Select an active trainer registered under your TP account.");
            }

            // 9. Validate Excel Upload
            if (vm.CandidateFile != null && vm.CandidateFile.Length > 0)
            {
                var extension = Path.GetExtension(vm.CandidateFile.FileName);

                if (!string.Equals(
                    extension, ".xlsx",
                    StringComparison.OrdinalIgnoreCase))
                {
                    ModelState.AddModelError(
                        nameof(vm.CandidateFile),
                        "Upload an Excel file with the .xlsx extension.");
                }

                if (vm.CandidateFile.Length > 5 * 1024 * 1024)
                {
                    ModelState.AddModelError(
                        nameof(vm.CandidateFile),
                        "The Excel file must not exceed 5 MB.");
                }
            }

            // 10. Reload dropdowns if validation fails
            if (!ModelState.IsValid)
            {
                await LoadEditDropdownsAsync(vm);
                return View(vm);
            }

            // 11. Update batch and candidates transactionally
            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                batch.BatchId = normalizedBatchId;
                batch.SchemeId = vm.SchemeId;
                batch.ProjectId = vm.ProjectId;
                batch.TrainingCenterId = vm.TrainingCenterId;
                batch.JobRoleId = vm.JobRoleId;
                batch.TrainerRegistrationId = vm.TrainerRegistrationId;
                batch.StartDate = vm.StartDate.Date;
                batch.EndDate = vm.EndDate.Date;
                batch.UpdatedOn = DateTime.UtcNow;

                var candidatesUploaded =
                    vm.CandidateFile != null &&
                    vm.CandidateFile.Length > 0;

                // Replace candidates according to selected template.
                if (candidatesUploaded)
                {
                    var replaced = await ReplaceBatchCandidatesAsync(
                        batch,
                        vm.CandidateFile!,
                        vm.TemplateType);

                    if (!replaced)
                    {
                        await transaction.RollbackAsync();

                        _context.ChangeTracker.Clear();

                        await LoadEditDropdownsAsync(vm);
                        return View(vm);
                    }
                }

                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                TempData["SuccessMessage"] = candidatesUploaded
                    ? $"{templateType} batch details and candidate list updated successfully."
                    : "Batch updated successfully.";

                return RedirectToAction(nameof(Index));
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();

                _context.ChangeTracker.Clear();

                ModelState.AddModelError(
                    string.Empty,
                    "Unable to update the batch. Please check the data and try again.");

                await LoadEditDropdownsAsync(vm);
                return View(vm);
            }
        }



        private async Task<bool> ReplaceBatchCandidatesAsync(
            Batch batch,
            IFormFile file,
            string templateType)
        {
            List<CandidateExcelRow> rows;

            templateType = templateType?.Trim() ?? "Paid";

            if (!templateType.Equals("Paid", StringComparison.OrdinalIgnoreCase) &&
                !templateType.Equals("CSR", StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(
                    nameof(EditBatchVM.CandidateFile),
                    "Invalid template type. Select Paid or CSR.");

                return false;
            }

            templateType = templateType.Equals(
                "CSR", StringComparison.OrdinalIgnoreCase) ? "CSR" : "Paid";

            try
            {
                rows = await ReadCandidatesAsync(file);
            }
            catch (InvalidDataException ex)
            {
                ModelState.AddModelError(
                    nameof(EditBatchVM.CandidateFile), ex.Message);

                return false;
            }
            catch (Exception)
            {
                ModelState.AddModelError(
                    nameof(EditBatchVM.CandidateFile),
                    "Unable to read the Excel file. Please check its format.");

                return false;
            }

            if (rows.Count == 0)
            {
                ModelState.AddModelError(
                    nameof(EditBatchVM.CandidateFile),
                    "The Excel file does not contain any candidates.");

                return false;
            }

            // Validate mandatory fields according to template.
            for (int i = 0; i < rows.Count; i++)
            {
                var candidate = rows[i];

                // Mandatory string fields
                var requiredFields = new List<(string Field, string? Value)>
    {
        ("Candidate Name", candidate.CandidateName),
        ("Mobile Number", candidate.MobileNumber),
        ("Email", candidate.Email)
    };

                // CSR: All fields marked with * are mandatory.
                if (templateType == "CSR")
                {
                    requiredFields.AddRange(new List<(string Field, string? Value)>
        {
            ("Candidate ID", candidate.CandidateId),
            ("Program ID", candidate.ProgramId),
            ("Batch ID", candidate.BatchId),
            ("Gender", candidate.Gender),
            ("Qualification", candidate.Qualification),
            ("State", candidate.State),
            ("District", candidate.District),
            ("Job Role", candidate.CourseOrJobRole),
            ("Assessment Status", candidate.AssessmentStatus),
            ("Certification Status", candidate.CertificationStatus),
            ("Placement Status", candidate.PlacementStatus),
            ("Employer Name", candidate.EmployerName),
            ("Consent or Record Reference", candidate.ConsentOrRecordReference),
            ("Remarks", candidate.Remarks)
        });
                }

                // Validate mandatory string fields
                foreach (var field in requiredFields)
                {
                    if (string.IsNullOrWhiteSpace(field.Value))
                    {
                        ModelState.AddModelError(
                            nameof(EditBatchVM.CandidateFile),
                            $"{field.Field} is required for candidate '{candidate.CandidateName}'.");
                    }
                }

                // Date of Birth is mandatory for both templates
                if (!candidate.DOB.HasValue)
                {
                    ModelState.AddModelError(
                        nameof(EditBatchVM.CandidateFile),
                        $"Date of Birth is required for candidate '{candidate.CandidateName}'.");
                }
                else if (candidate.DOB.Value.Date >= DateTime.Today)
                {
                    ModelState.AddModelError(
                        nameof(EditBatchVM.CandidateFile),
                        $"Date of Birth must be in the past for candidate '{candidate.CandidateName}'.");
                }

                // CSR mandatory date fields
                if (templateType == "CSR")
                {
                    if (!candidate.TrainingStartDate.HasValue)
                    {
                        ModelState.AddModelError(
                            nameof(EditBatchVM.CandidateFile),
                            $"Training Start Date is required for candidate '{candidate.CandidateName}'.");
                    }

                    if (!candidate.TrainingEndDate.HasValue)
                    {
                        ModelState.AddModelError(
                            nameof(EditBatchVM.CandidateFile),
                            $"Training End Date is required for candidate '{candidate.CandidateName}'.");
                    }

                    if (!candidate.PlacementDate.HasValue)
                    {
                        ModelState.AddModelError(
                            nameof(EditBatchVM.CandidateFile),
                            $"Placement Date is required for candidate '{candidate.CandidateName}'.");
                    }

                    if (candidate.TrainingStartDate.HasValue &&
                        candidate.TrainingEndDate.HasValue &&
                        candidate.TrainingEndDate.Value.Date < candidate.TrainingStartDate.Value.Date)
                    {
                        ModelState.AddModelError(
                            nameof(EditBatchVM.CandidateFile),
                            $"Training End Date cannot be earlier than Training Start Date for candidate '{candidate.CandidateName}'.");
                    }
                }
            }

            if (!ModelState.IsValid)
                return false;

            // Validate duplicate emails and mobile numbers.
            if (rows.GroupBy(
                    x => x.Email!.Trim(),
                    StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            {
                ModelState.AddModelError(
                    nameof(EditBatchVM.CandidateFile),
                    "The Excel file contains duplicate email addresses.");

                return false;
            }

            if (rows.GroupBy(
                    x => x.MobileNumber!.Trim(),
                    StringComparer.Ordinal).Any(g => g.Count() > 1))
            {
                ModelState.AddModelError(
                    nameof(EditBatchVM.CandidateFile),
                    "The Excel file contains duplicate mobile numbers.");

                return false;
            }

            var now = DateTime.UtcNow;

            // Store imported candidate IDs and their corresponding Excel rows.
            var importedCandidateIds = new HashSet<int>();
            var importedRows = new Dictionary<int, CandidateExcelRow>();

            foreach (var row in rows)
            {
                var email = row.Email!.Trim().ToLowerInvariant();
                var mobile = row.MobileNumber!.Trim();

                var emailMatch = await _context.Candidates
                    .FirstOrDefaultAsync(c =>
                        c.Email != null &&
                        c.Email.ToLower() == email);

                var mobileMatch = await _context.Candidates
                    .FirstOrDefaultAsync(c =>
                        c.MobileNumber == mobile);

                Candidate candidate;

                if (emailMatch != null &&
                    mobileMatch != null &&
                    emailMatch.Id != mobileMatch.Id)
                {
                    ModelState.AddModelError(
                        nameof(EditBatchVM.CandidateFile),
                        $"Candidate '{row.CandidateName}' has an email and mobile number belonging to different existing records.");

                    return false;
                }

                if (emailMatch != null || mobileMatch != null)
                {
                    candidate = emailMatch ?? mobileMatch!;

                    if (!string.Equals(
                            candidate.Email?.Trim(),
                            email,
                            StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(
                            candidate.MobileNumber?.Trim(),
                            mobile,
                            StringComparison.Ordinal))
                    {
                        ModelState.AddModelError(
                            nameof(EditBatchVM.CandidateFile),
                            $"Candidate '{row.CandidateName}' has conflicting email or mobile details.");

                        return false;
                    }
                }
                else
                {
                    // Create new candidate with ALL candidate master fields.
                    candidate = new Candidate
                    {
                        CandidateName = row.CandidateName.Trim(),
                        DOB = row.DOB!.Value,
                        MobileNumber = mobile,
                        Email = email,
                        Gender = row.Gender?.Trim(),
                        Qualification = row.Qualification?.Trim(),
                        State = row.State?.Trim(),
                        District = row.District?.Trim(),
                        CreatedOn = now
                    };

                    _context.Candidates.Add(candidate);

                    await _context.SaveChangesAsync();
                }

                importedCandidateIds.Add(candidate.Id);
                importedRows[candidate.Id] = row;
            }

            // Load existing enrollments for this batch only.
            var currentEnrollments = await _context.BatchCandidates
                .Where(x => x.BatchRecordId == batch.Id)
                .ToListAsync();

            // Remove enrollments whose candidates are no longer in Excel.
            var enrollmentsToRemove = currentEnrollments
                .Where(x => !importedCandidateIds.Contains(x.CandidateId))
                .ToList();

            _context.BatchCandidates.RemoveRange(enrollmentsToRemove);

            // Process every imported candidate.
            foreach (var candidateId in importedCandidateIds)
            {
                var row = importedRows[candidateId];

                // Find existing enrollment.
                var enrollment = currentEnrollments
                    .FirstOrDefault(x => x.CandidateId == candidateId);

                if (enrollment == null)
                {
                    // Create new enrollment.
                    enrollment = new BatchCandidate
                    {
                        BatchRecordId = batch.Id,
                        CandidateId = candidateId,
                        EnrollmentDate = row.EnrollmentDate ?? now,
                        CreatedOn = now,
                        Status = "Enrolled"
                    };

                    _context.BatchCandidates.Add(enrollment);
                }
                else
                {
                    // Update imported enrollment date if supplied.
                    if (row.EnrollmentDate.HasValue)
                    {
                        enrollment.EnrollmentDate = row.EnrollmentDate.Value;
                    }
                }

                // Map all Excel enrollment fields.

                enrollment.SourceCandidateId =
                    row.CandidateId?.Trim();

                enrollment.ProgramId =
                    row.ProgramId?.Trim();

                enrollment.CourseOrJobRole =
                    row.CourseOrJobRole?.Trim();

                enrollment.TrainingStartDate =
                    row.TrainingStartDate;

                enrollment.TrainingEndDate =
                    row.TrainingEndDate;

                // Assessment fields - populated after assessment
                enrollment.AssessmentStatus = null;
                enrollment.AssessmentScore = null;

                // Certification fields - populated after certification
                enrollment.CertificationStatus = null;
                enrollment.CertificateNumber = null;

                // Placement fields - populated after placement
                enrollment.PlacementStatus = null;
                enrollment.EmployerName = null;
                enrollment.PlacementDate = null;

                // Additional fields - updated later
                enrollment.ConsentOrRecordReference = null;
                enrollment.Remarks = null;
            }

            return true;
        }


        private async Task LoadEditDropdownsAsync(EditBatchVM vm)
        {
            vm.Schemes = await _context.Scheme
                .AsNoTracking()
                .Where(s => s.IsActive)
                .OrderBy(s => s.SchemeName)
                .Select(s => new SelectListItem
                {
                    Value = s.SchemeId.ToString(),
                    Text = s.SchemeName
                })
                .ToListAsync();

            vm.Projects = await _context.AdminProjects
    .AsNoTracking()
    .OrderBy(p => p.ProjectName)
    .Select(p => new SelectListItem
    {
        Value = p.ProjectId.ToString(),
        Text = p.ProjectName
    })
    .ToListAsync();

            vm.TrainingCenters = await _context.TrainingCenter
                .AsNoTracking()
                .OrderBy(c => c.TrainingCenterName)
                .Select(c => new SelectListItem
                {
                    Value = c.Id.ToString(),
                    Text = c.TrainingCenterName
                })
                .ToListAsync();

            vm.JobRoles = await _context.JobRoles
                .AsNoTracking()
                .Where(j => j.IsActive)
                .OrderBy(j => j.JobRoleTitle)
                .Select(j => new SelectListItem
                {
                    Value = j.Id.ToString(),
                    Text = j.JobRoleTitle
                })
                .ToListAsync();

            vm.Trainers = await _context.TrainerRegistration
                .AsNoTracking()
                .OrderBy(t => t.CandidateName)
                .Select(t => new SelectListItem
                {
                    Value = t.Id.ToString(),
                    Text = t.CandidateName
                })
                .ToListAsync();
        }


        // Download Paid or CSR candidate Excel sample

        //[HttpGet]
        //public IActionResult DownloadCandidateSample(string templateType = "Paid")
        //{
        //    if (string.IsNullOrWhiteSpace(templateType))
        //        templateType = "Paid";

        //    templateType = templateType.Trim();

        //    string[] headers;
        //    object[][] sampleData;

        //    if (templateType.Equals("Paid", StringComparison.OrdinalIgnoreCase))
        //    {
        //        templateType = "Paid";

        //        headers = new[]
        //        {
        //    "Candidate ID", "Program ID", "Batch ID", "Candidate Name",
        //    "Mobile Number", "Email", "Gender", "Date of Birth",
        //    "Qualification", "State", "District", "Course or Job Role",
        //    "Enrollment Date", "Training Start Date", "Training End Date",
        //    "Assessment Status", "Assessment Score", "Certification Status",
        //    "Certificate Number", "Placement Status", "Employer Name",
        //    "Placement Date", "Remarks"
        //};

        //        sampleData = new object[][]
        //        {
        //    new object[]
        //    {
        //        "CAND001", "PROG001", "BATCH001", "Amit Sharma",
        //        "9000000001", "amit.example@example.com", "Male",
        //        "15-05-2000", "Graduate", "Delhi", "New Delhi",
        //        "Data Entry Operator", "01-09-2026", "01-09-2026",
        //        "30-11-2026", "Completed", 85, "Certified",
        //        "CERT001", "Placed", "ABC Technologies",
        //        "15-12-2026", "Sample record"
        //    },
        //    new object[]
        //    {
        //        "CAND002", "PROG001", "BATCH001", "Priya Verma",
        //        "9000000002", "priya.example@example.com", "Female",
        //        "20-08-2001", "12th Pass", "Uttar Pradesh", "Noida",
        //        "Office Assistant", "01-09-2026", "01-09-2026",
        //        "30-11-2026", "Pending", 0, "Pending",
        //        "", "Pending", "", "", "Sample record"
        //    },
        //    new object[]
        //    {
        //        "CAND003", "PROG001", "BATCH001", "Rahul Kumar",
        //        "9000000003", "rahul.example@example.com", "Male",
        //        "10-01-1999", "Diploma", "Haryana", "Gurugram",
        //        "Computer Operator", "01-09-2026", "01-09-2026",
        //        "30-11-2026", "Completed", 78, "Certified",
        //        "CERT003", "Not Placed", "", "", "Sample record"
        //    }
        //        };
        //    }
        //    else if (templateType.Equals("CSR", StringComparison.OrdinalIgnoreCase))
        //    {
        //        templateType = "CSR";

        //        headers = new[]
        //        {
        //    "Candidate ID*", "Program ID*", "Batch ID*", "Candidate Name*",
        //    "Mobile Number*", "Email*", "Gender*", "Date of Birth*",
        //    "Qualification*", "State*", "District*", "Job role*",
        //    "Training Start Date*", "Training End Date*",
        //    "Assessment Status*", "Certification Status*", "Placement Status*",
        //    "Employer Name*", "Placement Date*",
        //    "Consent or Record Reference*", "Remarks*"
        //};

        //        sampleData = new object[][]
        //        {
        //    new object[]
        //    {
        //        "CAND001", "PROG001", "BATCH001", "Amit Sharma",
        //        "9000000001", "amit.example@example.com", "Male",
        //        "15-05-2000", "Graduate", "Delhi", "New Delhi",
        //        "Data Entry Operator", "01-09-2026", "30-11-2026",
        //        "Completed", "Certified", "Placed",
        //        "ABC Technologies", "15-12-2026",
        //        "CONSENT-001", "Sample record"
        //    },
        //    new object[]
        //    {
        //        "CAND002", "PROG001", "BATCH001", "Priya Verma",
        //        "9000000002", "priya.example@example.com", "Female",
        //        "20-08-2001", "12th Pass", "Uttar Pradesh", "Noida",
        //        "Office Assistant", "01-09-2026", "30-11-2026",
        //        "Pending", "Pending", "Pending",
        //        "N/A", "N/A", "CONSENT-002", "Sample record"
        //    },
        //    new object[]
        //    {
        //        "CAND003", "PROG001", "BATCH001", "Rahul Kumar",
        //        "9000000003", "rahul.example@example.com", "Male",
        //        "10-01-1999", "Diploma", "Haryana", "Gurugram",
        //        "Computer Operator", "01-09-2026", "30-11-2026",
        //        "Completed", "Certified", "Not Placed",
        //        "N/A", "N/A", "CONSENT-003", "Sample record"
        //    }
        //        };
        //    }
        //    else
        //    {
        //        return BadRequest("Invalid template type. Select Paid or CSR.");
        //    }

        //    using var workbook = new XLWorkbook();
        //    var worksheet = workbook.Worksheets.Add($"{templateType} Candidates");

        //    // Add headers
        //    for (int col = 0; col < headers.Length; col++)
        //    {
        //        worksheet.Cell(1, col + 1).Value = headers[col];
        //    }

        //    // Add sample records
        //    for (int row = 0; row < sampleData.Length; row++)
        //    {
        //        for (int col = 0; col < sampleData[row].Length; col++)
        //        {
        //            worksheet.Cell(row + 2, col + 1).Value =
        //                XLCellValue.FromObject(sampleData[row][col]);
        //        }
        //    }

        //    // Format header row
        //    var headerRange = worksheet.Range(1, 1, 1, headers.Length);

        //    headerRange.Style.Font.Bold = true;
        //    headerRange.Style.Font.FontColor = XLColor.White;
        //    headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#1B2A4A");
        //    headerRange.Style.Alignment.Horizontal =
        //        XLAlignmentHorizontalValues.Center;
        //    headerRange.Style.Alignment.Vertical =
        //        XLAlignmentVerticalValues.Center;
        //    headerRange.Style.Alignment.WrapText = true;

        //    worksheet.Row(1).Height = 32;

        //    // Mark sample rows visually
        //    var sampleRange = worksheet.Range(
        //        2, 1, sampleData.Length + 1, headers.Length);

        //    sampleRange.Style.Alignment.Vertical =
        //        XLAlignmentVerticalValues.Center;

        //    // Freeze headers and enable filtering
        //    worksheet.SheetView.FreezeRows(1);
        //    worksheet.Range(
        //        1, 1, sampleData.Length + 1, headers.Length).SetAutoFilter();

        //    // Adjust column widths
        //    worksheet.Columns(1, headers.Length).AdjustToContents();

        //    for (int i = 1; i <= headers.Length; i++)
        //    {
        //        if (worksheet.Column(i).Width > 28)
        //            worksheet.Column(i).Width = 28;
        //    }

        //    using var stream = new MemoryStream();
        //    workbook.SaveAs(stream);
        //    stream.Position = 0;

        //    return File(
        //        stream.ToArray(),
        //        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        //        $"{templateType}_Candidate_Sample.xlsx"
        //    );
        //}

        // GET: /Batch/DownloadTemplate?templateType=CSR   (or Paid)
        [HttpGet]
        public IActionResult DownloadTemplate(string templateType)
        {
            // Whitelist: only CSR or Paid are valid for the candidate templates
            if (!string.Equals(templateType, BatchTemplateDefinitions.CsrType, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(templateType, BatchTemplateDefinitions.PaidType, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("Template type must be CSR or Paid.");
            }

            var bytes = _templateService.GenerateBatchCandidateTemplate(templateType);
            var fileName = _templateService.GetFileName(templateType);

            return File(
                bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                fileName);
        }


        [HttpGet]
        public async Task<IActionResult> Monitoring(int id)
        {
            var tpId = GetCurrentTPId();

            var batch = await _context.Batches
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && x.TPId == tpId);

            if (batch == null)
                return NotFound();

            var monitoring = await _context.BatchMonitorings
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.BatchId == batch.Id);

            var vm = new BatchMonitoringVM
            {
                BatchId = batch.Id,
                BatchNumber = batch.BatchId,
                MonitoringDateTime = monitoring?.MonitoringDateTime
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Monitoring(BatchMonitoringVM vm)
        {
            var tpId = GetCurrentTPId();

            var batch = await _context.Batches
                .FirstOrDefaultAsync(x => x.Id == vm.BatchId && x.TPId == tpId);

            if (batch == null)
                return NotFound();

            vm.BatchNumber = batch.BatchId;

            if (vm.MonitoringDateTime.HasValue &&
                vm.MonitoringDateTime.Value <= DateTime.Now)
            {
                ModelState.AddModelError(
                    nameof(vm.MonitoringDateTime),
                    "Monitoring date and time must be in the future.");
            }

            if (!ModelState.IsValid)
                return View(vm);

            var monitoring = await _context.BatchMonitorings
                .FirstOrDefaultAsync(x => x.BatchId == batch.Id);

            if (monitoring == null)
            {
                monitoring = new BatchMonitoring
                {
                    BatchId = batch.Id,
                    MonitoringDateTime = vm.MonitoringDateTime!.Value,
                    Status = "Scheduled",
                    CreatedOn = DateTime.UtcNow
                };

                _context.BatchMonitorings.Add(monitoring);
            }
            else
            {
                monitoring.MonitoringDateTime = vm.MonitoringDateTime!.Value;
                monitoring.Status = "Scheduled";
            }

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = "Monitoring scheduled successfully.";

            return RedirectToAction(nameof(Details), new { id = batch.Id });
        }
        [HttpGet]
        public IActionResult SelectTemplate()
        {
            return View();
        }

        [HttpGet]
        public IActionResult CreateGovernment()
        {
            var model = new GovernmentBatchVM
            {
                StartDate = DateTime.Today,
                EndDate = DateTime.Today
            };

            return View(model);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateGovernment(GovernmentBatchVM vm)
        {
            if (!ModelState.IsValid)
                return View("CreateGovernment", vm);

            // Government Excel processing
            // Create Batch record
            // Save Government tracker details

            return RedirectToAction(nameof(Index));
        }



        //private static string? AttendanceBlockReason(Batch b, int candidateCount)
        //{
        //    if (b.TemplateType is not ("CSR" or "Paid")) return "Attendance applies to CSR and Paid batches only.";
        //    if (b.Status != "Approved") return "Only approved batches can have attendance uploaded.";
        //    if (candidateCount == 0) return "This batch has no candidates.";
        //    if (b.AssessmentStatus == "Ready for Assessment")
        //        return "This batch is marked Ready for Assessment, so attendance can no longer be changed.";
        //    if (DateTime.Today <= b.EndDate.Date)
        //        return $"Attendance can be uploaded after the batch end date ({b.EndDate:dd/MM/yyyy}).";
        //    return null;
        //}
        private static string? AttendanceBlockReason(Batch b, int candidateCount)
        {
            if (b.TemplateType is not ("CSR" or "Paid")) return "Attendance applies to CSR and Paid batches only.";
            if (b.Status != "Approved") return "Only approved batches can have attendance uploaded.";
            if (candidateCount == 0) return "This batch has no candidates.";
            if (b.AssessmentStatus == "Ready for Assessment")
                return "This batch is marked Ready for Assessment, so attendance can no longer be changed.";
            return null;
        }
        private async Task<BatchAttendanceUploadVM> BuildAttendanceVMAsync(Batch batch)
        {
            var count = await _context.BatchCandidates.CountAsync(x => x.BatchRecordId == batch.Id);
            var reason = AttendanceBlockReason(batch, count);
            var hasAttendance = await _context.BatchAttendances.AnyAsync(a => a.BatchRecordId == batch.Id);

            var vm = new BatchAttendanceUploadVM
            {
                BatchRecordId = batch.Id,
                BatchCode = batch.BatchId,
                TemplateType = batch.TemplateType,
                StartDate = batch.StartDate,
                EndDate = batch.EndDate,
                BatchStatus = batch.Status,
                AssessmentStatus = batch.AssessmentStatus,
                ThresholdPercent = AttendanceThreshold,
                BlockReason = reason,
                CanUpload = reason == null,
                CanMarkReady = reason == null && hasAttendance,
                SchemeName = await _context.Scheme.Where(x => x.SchemeId == batch.SchemeId).Select(x => x.SchemeName).FirstOrDefaultAsync(),
                ProjectName = await _context.AdminProjects
                .Where(x => x.ProjectId == batch.ProjectId)
                .Select(x => x.ProjectName)
                .FirstOrDefaultAsync(),
                CenterName = await _context.TrainingCenter.Where(x => x.Id == batch.TrainingCenterId).Select(x => x.TrainingCenterName).FirstOrDefaultAsync(),
                JobRoleName = await _context.JobRoles.Where(x => x.Id == batch.JobRoleId).Select(x => x.JobRoleTitle).FirstOrDefaultAsync(),
                TrainerName = await _context.TrainerRegistration.Where(x => x.Id == batch.TrainerRegistrationId).Select(x => x.CandidateName).FirstOrDefaultAsync(),
                UploadHistory = await _context.BatchAttendanceUploads.AsNoTracking()
                    .Where(x => x.BatchRecordId == batch.Id).OrderByDescending(x => x.UploadedOn).ToListAsync()
            };

            if (hasAttendance)
            {
                var agg = await _context.BatchAttendances.AsNoTracking().Where(a => a.BatchRecordId == batch.Id)
                    .GroupBy(a => a.BatchCandidateId)
                    .Select(g => new
                    {
                        g.Key,
                        Marked = g.Count(),
                        Present = g.Count(x => x.Status == "Present"),
                        Absent = g.Count(x => x.Status == "Absent"),
                        Leave = g.Count(x => x.Status == "Leave")
                    })
                    .ToListAsync();
                var people = await _context.BatchCandidates.AsNoTracking().Where(bc => bc.BatchRecordId == batch.Id)
                    .Select(bc => new { bc.Id, Key = bc.SourceCandidateId, Name = bc.Candidate!.CandidateName }).ToListAsync();
                vm.Summary = (from a in agg
                              join p in people on a.Key equals p.Id
                              let pct = a.Marked == 0 ? 0m : Math.Round(a.Present * 100m / a.Marked, 1)
                              orderby p.Key
                              select new AttendanceSummaryRow
                              {
                                  CandidateKey = p.Key ?? "",
                                  CandidateName = p.Name,
                                  MarkedDays = a.Marked,
                                  Present = a.Present,
                                  Absent = a.Absent,
                                  Leave = a.Leave,
                                  Percent = pct,
                                  Below = pct < AttendanceThreshold
                              }).ToList();
            }
            return vm;
        }

        private async Task<Batch?> OwnedBatchAsync(int id, bool track)
        {
            var tpId = GetCurrentTPId();
            if (!tpId.HasValue) return null;
            var q = track ? _context.Batches : _context.Batches.AsNoTracking();
            return await q.FirstOrDefaultAsync(x => x.Id == id && x.TPId == tpId.Value);
        }

        [HttpGet]
        public async Task<IActionResult> UploadAttendance(int id)
        {
            var batch = await OwnedBatchAsync(id, false);
            if (batch == null) return NotFound();
            return View(await BuildAttendanceVMAsync(batch));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadAttendance(BatchAttendanceUploadVM model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var batch = await OwnedBatchAsync(model.BatchRecordId, false);
            if (batch == null || string.IsNullOrEmpty(userId)) return NotFound();
            if (batch.TrainingCompletedOn.HasValue)
            {
                TempData["Error"] = "Training is completed. Attendance can no longer be changed.";
                return RedirectToAction(nameof(UploadAttendance), new { id = model.BatchRecordId });
            }
            var enrolled = (await _context.BatchCandidates.AsNoTracking()
                    .Where(bc => bc.BatchRecordId == batch.Id && bc.SourceCandidateId != null)
                    .Select(bc => new { bc.Id, Key = bc.SourceCandidateId!, Name = bc.Candidate!.CandidateName }).ToListAsync())
                .GroupBy(e => e.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => (g.First().Id, g.First().Name), StringComparer.OrdinalIgnoreCase);

            var vm = await BuildAttendanceVMAsync(batch);
            var file = model.AttendanceFile;

            if (!vm.CanUpload) { ModelState.AddModelError(string.Empty, vm.BlockReason ?? "Upload is not allowed."); return View(vm); }
            if (file == null || file.Length == 0) { ModelState.AddModelError(string.Empty, "Please select an attendance Excel file."); return View(vm); }
            if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
            { ModelState.AddModelError(string.Empty, "Only .xlsx files are supported."); return View(vm); }
            if (file.Length > 10 * 1024 * 1024) { ModelState.AddModelError(string.Empty, "Maximum file size allowed is 10 MB."); return View(vm); }

            var parse = _attendance.Parse(file, batch.BatchId, batch.StartDate, batch.EndDate, enrolled);
            if (!parse.Success)
            {
                vm.Errors = parse.Errors;
                ModelState.AddModelError(string.Empty, $"The file has {parse.Errors.Count} error(s). Nothing was saved.");
                await LogUploadAsync(batch.Id, "Attendance", file.FileName, userId, parse.TotalRows, 0, parse.Errors.Count, "Failed", parse.Errors);
                return View(vm);
            }

            var folder = Path.Combine(AttendanceRoot, batch.Id.ToString());
            Directory.CreateDirectory(folder);
            var stored = $"{Guid.NewGuid():N}.xlsx";
            var fullPath = Path.Combine(folder, stored);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await using (var fs = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write))
                    await file.CopyToAsync(fs);

                await _context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM dbo.BatchAttendance WHERE BatchRecordId = {batch.Id}");
                await _context.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.BatchAttendanceUploads SET IsCurrent = 0 WHERE BatchRecordId = {batch.Id}");

                var upload = new BatchAttendanceUpload
                {
                    BatchRecordId = batch.Id,
                    FileName = Path.GetFileName(file.FileName),
                    FilePath = $"batch-attendance/{batch.Id}/{stored}",
                    UploadedOn = DateTime.UtcNow,
                    UploadedBy = User.Identity?.Name,
                    UploadedByUserId = userId,
                    TotalRows = parse.TotalRows,
                    MarkedRows = parse.Rows.Count,
                    IsCurrent = true
                };
                _context.BatchAttendanceUploads.Add(upload);
                await _context.SaveChangesAsync();

                _context.BatchAttendances.AddRange(parse.Rows.Select(r => new BatchAttendance
                {
                    BatchRecordId = batch.Id,
                    BatchCandidateId = r.BatchCandidateId,
                    UploadId = upload.Id,
                    AttendanceDate = r.Date,
                    Status = r.Status,
                    InTime = r.InTime,
                    OutTime = r.OutTime,
                    Remarks = r.Remarks
                }));
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                if (System.IO.File.Exists(fullPath)) System.IO.File.Delete(fullPath);
                ModelState.AddModelError(string.Empty, "Attendance upload failed. Nothing was saved. Please try again.");
                return View(await BuildAttendanceVMAsync(batch));
            }

            await LogUploadAsync(batch.Id, "Attendance", file.FileName, userId, parse.TotalRows, parse.Rows.Count, 0, "Success", null);
            TempData["Success"] = $"Attendance uploaded: {parse.Rows.Count} marked entries" +
                                  (parse.Unmarked > 0 ? $" ({parse.Unmarked} unmarked rows skipped)." : ".");
            return RedirectToAction(nameof(UploadAttendance), new { id = batch.Id });
        }

        [HttpGet]
        public async Task<IActionResult> DownloadAttendanceTemplate(int id)
        {

            var batch = await OwnedBatchAsync(id, false);
            if (batch == null) return NotFound();
            if (batch.TemplateType == "CSR")
                return RedirectToAction("Index", "TPWeeklyTraining", new { area = "TP", id = batch.Id });

            var people = (await _context.BatchCandidates.AsNoTracking()
                    .Where(bc => bc.BatchRecordId == id && bc.SourceCandidateId != null)
                    .Select(bc => new { Key = bc.SourceCandidateId!, Name = bc.Candidate!.CandidateName }).ToListAsync())
                .OrderBy(p => p.Key).Select(p => (p.Key, p.Name)).ToList();

            var bytes = _attendance.GenerateTemplate(batch.BatchId, batch.StartDate, batch.EndDate, people);
            if (bytes == null)
            {
                TempData["Error"] = $"The batch has too many candidates and days for one file (maximum {AttendanceTemplate.MaxRows} rows).";
                return RedirectToAction(nameof(UploadAttendance), new { id });
            }
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        $"Attendance_{batch.BatchId}.xlsx");
        }

        //[HttpPost, ValidateAntiForgeryToken]
        //public async Task<IActionResult> ReadyForAssessment(int id)
        //{
        //    var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        //    var batch = await OwnedBatchAsync(id, true);
        //    if (batch == null || string.IsNullOrEmpty(userId)) return NotFound();

        //    var count = await _context.BatchCandidates.CountAsync(x => x.BatchRecordId == id);
        //    var reason = AttendanceBlockReason(batch, count);
        //    if (reason == null && !await _context.BatchAttendances.AnyAsync(a => a.BatchRecordId == id))
        //        reason = "Upload the attendance first.";
        //    if (reason != null) { TempData["Error"] = reason; return RedirectToAction(nameof(UploadAttendance), new { id }); }

        //    batch.AssessmentStatus = "Ready for Assessment";
        //    batch.ReadyForAssessmentOn = DateTime.UtcNow;
        //    batch.ReadyForAssessmentByUserId = userId;
        //    batch.UpdatedOn = DateTime.UtcNow;
        //    await _context.SaveChangesAsync();

        //    TempData["Success"] = "The batch is now Ready for Assessment.";
        //    return RedirectToAction(nameof(UploadAttendance), new { id });
        //}

        [HttpGet]
        public async Task<IActionResult> DownloadAttendanceFile(int id)
        {
            var upload = await _context.BatchAttendanceUploads.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
            if (upload == null || await OwnedBatchAsync(upload.BatchRecordId, false) == null) return NotFound();

            var legacy = upload.FilePath.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase);
            var root = Path.GetFullPath(legacy ? _environment.WebRootPath : Path.GetDirectoryName(AttendanceRoot)!);
            var full = AttendanceFiles.Resolve(_environment, upload.FilePath);
            if (full == null) return NotFound();
            return PhysicalFile(full, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", upload.FileName);
        }
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CompletePaidTraining(int id)
        {
            var batch = await OwnedBatchAsync(id, true);          // tracked entity, owned by this TP
            if (batch == null) return NotFound();

            if (batch.TemplateType != "Paid" || batch.Status != "Approved")
                return NotFound();

            string? error = null;
            if (batch.TrainingCompletedOn.HasValue)
                error = "Training is already marked as completed.";
            else if (!await _context.BatchCandidates.AnyAsync(x => x.BatchRecordId == id))
                error = "This batch has no candidates.";
            else if (!await _context.BatchAttendanceUploads.AnyAsync(x => x.BatchRecordId == id))
                error = "Upload the attendance file first. It is the batch completion record.";

            if (error != null)
            {
                TempData["ErrorMessage"] = error;
                return RedirectToAction(nameof(Details), new { id });
            }

            batch.TrainingCompletedOn = DateTime.UtcNow;
            batch.TrainingCompletedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            batch.UpdatedOn = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = "Training marked as completed.";
            if (DateTime.Today < batch.EndDate.Date)
                TempData["WarningMessage"] = $"Completed before the batch end date ({batch.EndDate:dd/MM/yyyy}).";

            return RedirectToAction(nameof(Details), new { id });
        }
        //[HttpPost, ValidateAntiForgeryToken]
        //public async Task<IActionResult> CompletePaidTraining(int id)
        //{
        //    var batch = await OwnedBatchAsync(id, true);          // tracked entity, owned by this TP
        //    if (batch == null) return NotFound();

        //    if (batch.TemplateType != "Paid" || batch.Status != "Approved")
        //        return NotFound();

        //    string? error = null;
        //    if (batch.TrainingCompletedOn.HasValue)
        //        error = "Training is already marked as completed.";
        //    else if (DateTime.Today < batch.EndDate.Date)
        //        error = $"Training can be marked complete on or after {batch.EndDate:dd/MM/yyyy}.";
        //    else if (!await _context.BatchCandidates.AnyAsync(x => x.BatchRecordId == id))
        //        error = "This batch has no candidates.";
        //    else if (!await _context.BatchAttendanceUploads.AnyAsync(x => x.BatchRecordId == id))
        //        error = "Upload the attendance file first. It is the batch completion record.";

        //    if (error != null)
        //    {
        //        TempData["ErrorMessage"] = error;
        //        return RedirectToAction(nameof(Details), new { id });
        //    }

        //    batch.TrainingCompletedOn = DateTime.UtcNow;
        //    batch.TrainingCompletedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        //    batch.UpdatedOn = DateTime.UtcNow;
        //    await _context.SaveChangesAsync();

        //    TempData["SuccessMessage"] = "Training marked as completed.";
        //    return RedirectToAction(nameof(Details), new { id });
        //}
    }
}
