using DocumentFormat.OpenXml.InkML;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using NuGet.DependencyResolver;
using QUIZAPP;
using QUIZAPP.Models;
using QUIZAPP.Services;
using System.Linq;
using System.Net.NetworkInformation;
using TSSC.Unified.Models;
using TSSC.Unified.ViewModel;
namespace TSSC.Unified.Areas.HRMS.Controllers
{
    [Area("HRMS")]
    [Authorize]
    public class TrainerController :Controller
    {

        private readonly ILogger<TrainerController> _logger;
        private readonly AppdbContext _context;
        private readonly UserManager<AppUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IWebHostEnvironment _environment;
        private readonly EmailService _emailService;
        public TrainerController(
            ILogger<TrainerController> logger,
            AppdbContext context,
            UserManager<AppUser> userManager,
            RoleManager<IdentityRole> roleManager,
            IWebHostEnvironment environment,
            EmailService emailService)
        {
            _logger = logger;
            _context = context;
            _userManager = userManager;
            _roleManager = roleManager;
            _environment = environment;
            _emailService = emailService;
        }
        [HttpGet]
        public async Task<IActionResult> RegistrationList()
        {
            var registrations = await _context.TrainerRegistration
                .AsNoTracking()
                .OrderByDescending(x => x.Id)
                .ToListAsync();

            var jobRoleDictionary = await _context.JobRoles
    .AsNoTracking()
    .ToDictionaryAsync(x => x.Id, x => x.JobRoleTitle);

            ViewBag.JobRoleNames = jobRoleDictionary;

            var latestScreenings = await _context.ScreeningSchedule
                .AsNoTracking()
                .GroupBy(x => x.TrainerRegistrationId)
                .Select(g => g
                    .OrderByDescending(x => x.Id)
                    .First())
                .ToListAsync();

            var screeningDictionary = latestScreenings
                .ToDictionary(
                    x => x.TrainerRegistrationId,
                    x => x);

            var currentUser = await _userManager.GetUserAsync(User);

            var employee = currentUser != null
                ? await _context.Employee.FirstOrDefaultAsync(
                    x => x.ApplicationUserId == currentUser.Id)
                : null;

            bool isReportingManager = employee != null &&
                await _context.Employee.AnyAsync(
                    x => x.ReportingManagerId == employee.EmployeeId);

            // IMPORTANT: Pass manager status to the View
            ViewBag.IsReportingManager = isReportingManager;

            if (isReportingManager)
            {
                var requestedTrainerIds = latestScreenings
                    .Where(x =>
                        x.ResultRequested &&
                        string.Equals(
                            x.Status,
                            "Scheduled",
                            StringComparison.OrdinalIgnoreCase))
                    .Select(x => x.TrainerRegistrationId)
                    .ToHashSet();

                registrations = registrations
                    .Where(x => requestedTrainerIds.Contains(x.Id))
                    .ToList();
            }

            ViewBag.LatestScreenings = screeningDictionary;

            return View(registrations);
        }

       
        public async Task<IActionResult> Details(int id)
        {
            var registration = await _context.TrainerRegistration
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id);

            if (registration == null)
            {
                return NotFound("Trainer registration not found.");
            }
            var screening = await _context.ScreeningSchedule
        .AsNoTracking()
        .Where(x => x.TrainerRegistrationId == id)
        .OrderByDescending(x => x.Id)
        .FirstOrDefaultAsync();

            ViewBag.Screening = screening;

            ViewBag.Qualifications = await _context.TrainerRegistrationQualification
                .AsNoTracking()
                .Where(x => x.TrainerRegistrationId == id)
                .ToListAsync();

            ViewBag.Experiences = await _context.TrainerRegistrationExperience
                .AsNoTracking()
                .Where(x => x.TrainerRegistrationId == id)
                .ToListAsync();

            ViewBag.Documents = await _context.TrainerRegistrationDocument
                .AsNoTracking()
                .Where(x => x.TrainerRegistrationId == id)
                .ToListAsync();

            var jobRoleName = await _context.JobRoles
    .Where(x => x.Id == registration.JobRoleId)
    .Select(x => x.JobRoleTitle)
    .FirstOrDefaultAsync();
            ViewBag.JobRoleName = jobRoleName;
            return View(registration);
        }
        [HttpGet]
        public async Task<IActionResult> GetTrainersByJobRole(int jobRoleId)
        {
            var trainers = await _context.TrainerRegistration
                .AsNoTracking()
                .Where(x =>
                    x.JobRoleId == jobRoleId &&
                    x.Status == "Approved" &&
                    x.IsActive && x.PaymentStatus=="Success" &&
                    x.FinanceApproved == true &&

                    _context.ScreeningSchedule
                        .Where(s =>
                            s.TrainerRegistrationId == x.Id)
                        .OrderByDescending(s => s.Id)
                        .Select(s => (string?)s.Status)
                        .FirstOrDefault() == "Success" &&

                    !_context.BatchMasterTrainers
                        .Any(bt =>
                            bt.TrainerRegistrationId == x.Id)
                )
                .OrderBy(x => x.CandidateName)
                .Select(x => new
                {
                    id = x.Id,
                    registrationNo = x.RegistrationNo,
                    trainerName = x.CandidateName,
                    email = x.Email,
                    mobile = x.Mobile
                })
                .ToListAsync();

            return Json(trainers);
        }
        [HttpGet]
        public async Task<IActionResult> CreateBatch()
        {
            var model = new BatchCreateVM
            {
                BatchCode = $"BAT-{DateTime.Now:yyyyMMddHHmmssfff}"
            };

            model.JobRoleList = await _context.JobRoles
                .AsNoTracking()
                .OrderBy(x => x.JobRoleTitle)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.JobRoleTitle
                })
                .ToListAsync();

            model.MasterTrainerList = await _context.TrainerRegistration
     .AsNoTracking()
     .Where(x =>
         x.RegistrantType == "MasterTrainer" &&
         x.CertificateUploaded == true &&
         x.PaymentStatus == "Success" &&
         x.FinanceApproved == true
     )
     .OrderBy(x => x.CandidateName)
     .Select(x => new SelectListItem
     {
         Value = x.Id.ToString(),
         Text = x.CandidateName + " (" + x.RegistrationNo + ")"
     })
     .ToListAsync();

            model.AssessmentAgencyList = await _context.AssessmentAgency
                .AsNoTracking()
                .Where(x => x.IsActive)
                .OrderBy(x => x.AgencyName)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.AgencyName
                })
                .ToListAsync();

            return View(model);
        }
        //[HttpGet]
        //public async Task<IActionResult> CreateBatch()
        //{

        //    var model = new BatchCreateVM();
        //    {
        //        BatchCode = $"BAT-{DateTime.Now:yyyyMMddHHmmssfff}"};

        //    model.JobRoleList = await _context.JobRoles
        //        .AsNoTracking()
        //        .OrderBy(x => x.JobRoleTitle)
        //        .Select(x => new SelectListItem
        //        {
        //            Value = x.Id.ToString(),
        //            Text = x.JobRoleTitle
        //        })
        //        .ToListAsync();

        //    model.TPList = await _context.TPRegistrations
        //        .AsNoTracking()
        //        .OrderBy(x => x.OrganizationName)
        //        .Select(x => new SelectListItem
        //        {
        //            Value = x.Id.ToString(),
        //            Text = x.OrganizationName
        //        })
        //        .ToListAsync();
        //    model.AssessmentAgencyList = await _context.AssessmentAgency
        //.AsNoTracking()
        //.Where(x => x.IsActive)
        //.OrderBy(x => x.AgencyName)
        //.Select(x => new SelectListItem
        //{
        //    Value = x.Id.ToString(),
        //    Text = x.AgencyName
        //})
        //.ToListAsync();
        //    return View(model);
        //}
        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> CreateBatch(BatchCreateVM model)
        //{
        //    // Reload dropdowns if validation fails
        //    async Task LoadDropdowns()
        //    {
        //        model.JobRoleList = await _context.JobRoles
        //            .AsNoTracking()
        //            .OrderBy(x => x.JobRoleTitle)
        //            .Select(x => new SelectListItem
        //            {
        //                Value = x.Id.ToString(),
        //                Text = x.JobRoleTitle
        //            })
        //            .ToListAsync();

        //        // TPList = ...
        //        model.TPList = await _context.TPRegistrations
        //   .AsNoTracking()
        //   .OrderBy(x => x.OrganizationName)
        //   .Select(x => new SelectListItem
        //   {
        //       Value = x.Id.ToString(),
        //       Text = x.OrganizationName
        //   })
        //   .ToListAsync();
        //    }

        //    if (!ModelState.IsValid)
        //    {
        //        await LoadDropdowns();
        //        return View(model);
        //    }

        //    if (model.SelectedTrainerIds == null ||
        //        !model.SelectedTrainerIds.Any())
        //    {
        //        ModelState.AddModelError(
        //            "SelectedTrainerIds",
        //            "Please select at least one trainer."
        //        );

        //        await LoadDropdowns();
        //        return View(model);
        //    }

        //    await using var transaction =
        //        await _context.Database.BeginTransactionAsync();

        //    try
        //    {
        //        // Validate Job Role
        //        var jobRoleExists = await _context.JobRoles
        //            .AnyAsync(x => x.Id == model.JobRoleId);

        //        if (!jobRoleExists)
        //        {
        //            ModelState.AddModelError(
        //                "JobRoleId",
        //                "Selected Job Role is invalid."
        //            );

        //            await transaction.RollbackAsync();
        //            await LoadDropdowns();
        //            return View(model);
        //        }

        //        // Create Batch
        //        var batchCode = $"BAT-{DateTime.Now:yyyyMMddHHmmssfff}";
        //        var batch = new BatchMaster
        //        {

        //            BatchName = model.BatchName.Trim(),

        //            JobRoleId = model.JobRoleId!.Value,

        //            TPId = model.TPId,

        //            StartDate = model.StartDate,

        //            EndDate = model.EndDate,
        //            BatchMasterTrainer = model.BatchMasterTrainer,
        //            Status = "Active",

        //            CreatedDate = DateTime.Now,

        //            UpdatedDate = null,

        //            CreatedBy = _userManager.GetUserId(User),
        //            UpdatedBy = null,
        //            BatchCode= batchCode
        //        };

        //        _context.BatchMaster.Add(batch);

        //        await _context.SaveChangesAsync();

        //        // Save selected trainers
        //        foreach (var trainerId in model.SelectedTrainerIds.Distinct())
        //        {
        //            var trainerExists = await _context.TrainerRegistration
        //                .AnyAsync(x =>
        //                    x.Id == trainerId &&
        //                    x.JobRoleId == model.JobRoleId &&
        //                    x.Status == "Approved");

        //            if (!trainerExists)
        //            {
        //                continue;
        //            }

        //            var batchTrainer = new BatchMasterTrainer
        //            {
        //                BatchId = batch.Id,
        //                TrainerRegistrationId = trainerId,
        //                CreatedDate = DateTime.Now
        //            };

        //            _context.BatchMasterTrainers.Add(batchTrainer);
        //        }

        //        await _context.SaveChangesAsync();

        //        await transaction.CommitAsync();

        //        TempData["msg"] =
        //            $"Batch '{batch.BatchName}' created successfully.";

        //        return RedirectToAction(
        //            "BatchList",
        //            "Trainer",
        //            new
        //            {
        //                area = "HRMS"
        //            });
        //    }
        //    catch (Exception ex)
        //    {
        //        try
        //        {
        //            await transaction.RollbackAsync();
        //        }
        //        catch
        //        {
        //            // Ignore rollback exception
        //        }

        //        _logger.LogError(
        //            ex,
        //            "Error while creating batch."
        //        );

        //        ModelState.AddModelError(
        //            "",
        //            "Unable to create batch. Please try again."
        //        );

        //        await LoadDropdowns();
        //        return View(model);
        //    }
        //}

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateBatch(BatchCreateVM model)
        {
            // Reload dropdowns
            async Task LoadDropdowns()
            {
                model.JobRoleList = await _context.JobRoles
                    .AsNoTracking()
                    .OrderBy(x => x.JobRoleTitle)
                    .Select(x => new SelectListItem
                    {
                        Value = x.Id.ToString(),
                        Text = x.JobRoleTitle
                    })
                    .ToListAsync();

                model.MasterTrainerList = await _context.TrainerRegistration
     .AsNoTracking()
     .Where(x =>
         x.RegistrantType == "MasterTrainer" &&
         x.CertificateUploaded == true &&
         x.PaymentStatus == "Success" &&
         x.FinanceApproved == true
     )
     .OrderBy(x => x.CandidateName)
     .Select(x => new SelectListItem
     {
         Value = x.Id.ToString(),
         Text = x.CandidateName + " (" + x.RegistrationNo + ")"
     })
     .ToListAsync();

                model.AssessmentAgencyList = await _context.AssessmentAgency
                    .AsNoTracking()
                    .Where(x => x.IsActive)
                    .OrderBy(x => x.AgencyName)
                    .Select(x => new SelectListItem
                    {
                        Value = x.Id.ToString(),
                        Text = x.AgencyName
                    })
                    .ToListAsync();
            }

            // 1. Basic validation
            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View(model);
            }

            if (model.SelectedTrainerIds == null ||
                !model.SelectedTrainerIds.Any())
            {
                ModelState.AddModelError(
                    "SelectedTrainerIds",
                    "Please select at least one trainer."
                );
            }

            // 2. Validate dates
            if (model.DomainStartDate > model.DomainEndDate)
            {
                ModelState.AddModelError(
                    "DomainEndDate",
                    "Domain End Date must be greater than Start Date."
                );
            }

            if (model.PlatformStartDate > model.PlatformEndDate)
            {
                ModelState.AddModelError(
                    "PlatformEndDate",
                    "Platform End Date must be greater than Start Date."
                );
            }

            // 3. Validate Master Trainers
            bool domainTrainerExists = await _context.TrainerRegistration
                .AnyAsync(x =>
                    x.Id == model.DomainMasterTrainerId &&
                    x.RegistrantType == "MasterTrainer");

            bool platformTrainerExists = await _context.TrainerRegistration
                .AnyAsync(x =>
                    x.Id == model.PlatformMasterTrainerId &&
                    x.RegistrantType == "MasterTrainer");

            //if (!domainTrainerExists)
            //{
            //    ModelState.AddModelError(
            //        "DomainMasterTrainerId",
            //        "Please select a valid Domain Master Trainer."
            //    );
            //}

            //if (!platformTrainerExists)
            //{
            //    ModelState.AddModelError(
            //        "PlatformMasterTrainerId",
            //        "Please select a valid Platform Master Trainer."
            //    );
            //}

            // 4. Validate Assessment Agencies
            bool domainAgencyExists = await _context.AssessmentAgency
                .AnyAsync(x =>
                    x.Id == model.DomainAssessmentAgencyId &&
                    x.IsActive);

            bool platformAgencyExists = await _context.AssessmentAgency
                .AnyAsync(x =>
                    x.Id == model.PlatformAssessmentAgencyId &&
                    x.IsActive);

            if (!domainAgencyExists)
            {
                ModelState.AddModelError(
                    "DomainAssessmentAgencyId",
                    "Please select a valid Domain Assessment Agency."
                );
            }

            if (!platformAgencyExists)
            {
                ModelState.AddModelError(
                    "PlatformAssessmentAgencyId",
                    "Please select a valid Platform Assessment Agency."
                );
            }

            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View(model);
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                // 5. Validate Job Role
                bool jobRoleExists = await _context.JobRoles
                    .AnyAsync(x => x.Id == model.JobRoleId);

                if (!jobRoleExists)
                {
                    ModelState.AddModelError(
                        "JobRoleId",
                        "Selected Job Role is invalid."
                    );

                    await transaction.RollbackAsync();
                    await LoadDropdowns();
                    return View(model);
                }

                var currentUserId = _userManager.GetUserId(User);
                var now = DateTime.Now;

                // 6. Create Batch with Domain and Platform assignments
                var batch = new BatchMaster
                {
                    BatchCode = model.BatchCode,

                    BatchName = model.BatchName.Trim(),

                    JobRoleId = model.JobRoleId!.Value,

                    Status = "Active",

                    CreatedDate = now,
                    CreatedBy = currentUserId,

                    // DOMAIN TRAINING
                    DomainStartDate = model.DomainStartDate,
                    DomainEndDate = model.DomainEndDate,
                    DomainMasterTrainerId = model.DomainMasterTrainerId,
                    DomainAssessmentAgencyId = model.DomainAssessmentAgencyId,

                    DomainAssignedBy = currentUserId,
                    DomainAssignedDate = now,

                    // PLATFORM TRAINING
                    PlatformStartDate = model.PlatformStartDate,
                    PlatformEndDate = model.PlatformEndDate,
                    PlatformMasterTrainerId = model.PlatformMasterTrainerId,
                    PlatformAssessmentAgencyId = model.PlatformAssessmentAgencyId,

                    PlatformAssignedBy = currentUserId,
                    PlatformAssignedDate = now,
                    AgencyApprovalStatus = "Pending",
                    VerticalHeadApprovedBy = null,
                    VerticalHeadApprovedDate = null,
                };

                _context.BatchMaster.Add(batch);

                await _context.SaveChangesAsync();

                // 7. Save selected trainers
                foreach (var trainerId in model.SelectedTrainerIds.Distinct())
                {
                    var trainerExists = await _context.TrainerRegistration
                        .AnyAsync(x =>
                            x.Id == trainerId &&
                            x.JobRoleId == model.JobRoleId &&
                            x.Status == "Approved");

                    if (!trainerExists)
                        continue;

                    var batchTrainer = new BatchMasterTrainer
                    {
                        BatchId = batch.Id,
                        TrainerRegistrationId = trainerId,
                        CreatedDate = now
                    };

                    _context.BatchMasterTrainers.Add(batchTrainer);
                }

                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                TempData["msg"] =
                    $"Batch '{batch.BatchName}' created successfully. " +
                    "Domain and Platform agency assignments sent for Manager approval.";

                return RedirectToAction(
                    "BatchList",
                    "Trainer",
                    new { area = "HRMS" }
                );
            }
            catch (Exception ex)
            {
                try
                {
                    await transaction.RollbackAsync();
                }
                catch
                {
                    // Ignore rollback exception
                }

                _logger.LogError(ex, "Error while creating batch.");

                ModelState.AddModelError(
                    "",
                    "Unable to create batch. Please try again."
                );

                await LoadDropdowns();
                return View(model);
            }
        }

        // ============================================
        // BATCH LIST
        // ============================================

        //[HttpGet]
        //public async Task<IActionResult> BatchList()
        //{
        //    var batches = await _context.BatchMaster
        //        .AsNoTracking()
        //        .Include(x => x.JobRole)
        //        .Include(x => x.TPRegistration)
        //        .OrderByDescending(x => x.Id)
        //        .ToListAsync();

        //    return View(batches);
        //}
        [HttpGet]
        public async Task<IActionResult> BatchList()
        {
            var batches = await _context.BatchMaster
                .AsNoTracking()
                .Include(x => x.JobRole)
                .Include(x => x.TPRegistration)
                .Include(x => x.DomainAssessmentAgency)
                .Include(x => x.PlatformAssessmentAgency)
                .Include(x => x.DomainMasterTrainer)
                .Include(x => x.PlatformMasterTrainer)
                .OrderByDescending(x => x.Id)
                .ToListAsync();

            return View(batches);
        }


        // ============================================
        // GET TRAINERS OF A BATCH
        // ============================================

        [HttpGet]
        public async Task<IActionResult> GetBatchTrainers(int batchId)
        {
            var trainers = await _context.BatchMasterTrainers
                .AsNoTracking()
                .Where(x => x.BatchId == batchId)
                .OrderBy(x => x.TrainerRegistration.CandidateName)
                .Select(x => new
                {
                    id = x.TrainerRegistrationId,

                    registrationNo = x.TrainerRegistration.RegistrationNo,

                    trainerName = x.TrainerRegistration.CandidateName,

                    email = x.TrainerRegistration.Email,

                    mobile = x.TrainerRegistration.Mobile,

                    // Latest screening
                    screening = _context.ScreeningSchedule
                        .Where(s =>
                            // s.BatchId == x.BatchId &&
                            s.TrainerRegistrationId == x.TrainerRegistrationId)
                        .OrderByDescending(s => s.Id)
                        .Select(s => new
                        {
                            id = s.Id,
                            status = s.Status,
                            screeningDate = s.ScreeningDate,
                            startTime = s.StartTime,
                            endTime = s.EndTime,
                            remarks = s.Remarks,
                            emailSent = s.EmailSent
                        })
                        .FirstOrDefault()
                })
                .ToListAsync();

            var now = DateTime.Now;

            var result = trainers.Select(x =>
            {
                bool canUpdateResult = false;

                if (x.screening != null &&
                    x.screening.status == "Scheduled" &&
                    x.screening.endTime.HasValue)
                {
                    var screeningEndDateTime =
                        x.screening.screeningDate.Date
                        .Add(x.screening.endTime.Value);

                    canUpdateResult = now >= screeningEndDateTime;
                }

                return new
                {
                    x.id,
                    x.registrationNo,
                    x.trainerName,
                    x.email,
                    x.mobile,

                    screeningId = x.screening?.id,
                    screeningStatus = x.screening?.status,

                    screeningDate = x.screening?.screeningDate,

                    startTime = x.screening?.startTime,
                    endTime = x.screening?.endTime,

                    remarks = x.screening?.remarks,

                    emailSent = x.screening?.emailSent ?? false,

                    canUpdateResult = canUpdateResult
                };
            }).ToList();

            return Json(result);
        }

        //    [HttpGet]
        //    public async Task<IActionResult> CreateScreening(int trainerId)
        //    {
        //        //var trainer = await _context.TrainerRegistration
        //        //    .AsNoTracking()
        //        //    .FirstOrDefaultAsync(x => x.Id == trainerId);
        //        var trainer = await _context.TrainerRegistration
        //    .AsNoTracking()
        //    .FirstOrDefaultAsync(x =>
        //        x.Id == trainerId &&
        //        x.EmployeeApprovalStatus == "Approved");


        //        if (trainer == null)
        //        {
        //            return NotFound("Trainer not found.");
        //        }

        //        var model = new ScreeningScheduleVM
        //        {
        //            TrainerRegistrationId = trainerId
        //        };

        //        model.TrainerList = new List<SelectListItem>
        //{
        //    new SelectListItem
        //    {
        //        Value = trainerId.ToString(),
        //        Text = $"{trainer.CandidateName} ({trainer.RegistrationNo})",
        //        Selected = true
        //    }
        //};

        //        return View(model);
        //    }

        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> CreateScreening(ScreeningScheduleVM model)
        //{
        //    async Task LoadTrainer()
        //    {
        //        model.TrainerList = new List<SelectListItem>();

        //        if (!model.TrainerRegistrationId.HasValue)
        //            return;

        //        var trainerForView = await _context.TrainerRegistration
        //            .AsNoTracking()
        //            .FirstOrDefaultAsync(x =>
        //                x.Id == model.TrainerRegistrationId.Value);

        //        if (trainerForView != null)
        //        {
        //            model.TrainerList = new List<SelectListItem>
        //    {
        //        new SelectListItem
        //        {
        //            Value = trainerForView.Id.ToString(),
        //            Text = $"{trainerForView.CandidateName} ({trainerForView.RegistrationNo})",
        //            Selected = true
        //        }
        //    };
        //        }
        //    }
        //    if (!ModelState.IsValid)
        //    {
        //        await LoadTrainer();
        //        return View(model);
        //    }
        //    if (!model.TrainerRegistrationId.HasValue)
        //    {
        //        TempData["error"] = "Trainer is required.";

        //        await LoadTrainer();
        //        return View(model);
        //    }

        //    var trainer = await _context.TrainerRegistration
        //        .FirstOrDefaultAsync(x =>
        //            x.Id == model.TrainerRegistrationId.Value);

        //    if (trainer == null)
        //    {
        //        TempData["error"] = "Trainer not found.";
        //        return RedirectToAction(nameof(RegistrationList));
        //    }


        //    if (!model.ScreeningDate.HasValue)
        //    {
        //        ModelState.AddModelError(
        //            "ScreeningDate",
        //            "Screening Date is required.");

        //        await LoadTrainer();
        //        return View(model);
        //    }

        //    if (!model.StartTime.HasValue)
        //    {
        //        ModelState.AddModelError(
        //            "StartTime",
        //            "Start Time is required.");

        //        await LoadTrainer();
        //        return View(model);
        //    }

        //    if (model.EndTime.HasValue &&
        //        model.EndTime.Value <= model.StartTime.Value)
        //    {
        //        ModelState.AddModelError(
        //            "EndTime",
        //            "End Time must be greater than Start Time.");

        //        await LoadTrainer();
        //        return View(model);
        //    }
        //    if (string.IsNullOrWhiteSpace(model.ScreeningMode))
        //    {
        //        ModelState.AddModelError(
        //            "ScreeningMode",
        //            "Please select Screening Mode.");

        //        await LoadTrainer();
        //        return View(model);
        //    }


        //    var screeningMode = model.ScreeningMode.Trim();

        //    if (string.Equals(
        //            screeningMode,
        //            "Online",
        //            StringComparison.OrdinalIgnoreCase) &&
        //        string.IsNullOrWhiteSpace(model.MeetingLink))
        //    {
        //        ModelState.AddModelError(
        //            "MeetingLink",
        //            "Meeting Link is required for online screening.");

        //        await LoadTrainer();
        //        return View(model);
        //    }

        //    if (string.Equals(
        //            screeningMode,
        //            "Offline",
        //            StringComparison.OrdinalIgnoreCase) &&
        //        string.IsNullOrWhiteSpace(model.Location))
        //    {
        //        ModelState.AddModelError(
        //            "Location",
        //            "Location is required for offline screening.");

        //        await LoadTrainer();
        //        return View(model);
        //    }

        //    var duplicate = await _context.ScreeningSchedule
        //        .AsNoTracking()
        //        .AnyAsync(x =>
        //            x.TrainerRegistrationId ==
        //                trainer.Id &&

        //            x.ScreeningDate ==
        //                model.ScreeningDate.Value &&

        //            x.StartTime ==
        //                model.StartTime.Value &&

        //            x.Status != "Cancelled");

        //    if (duplicate)
        //    {
        //        TempData["error"] =
        //            "Screening is already scheduled for this trainer on the selected date and time.";

        //        return RedirectToAction(
        //            nameof(CreateScreening),
        //            new
        //            {
        //                trainerId = trainer.Id
        //            });
        //    }
        //    var screening = new ScreeningSchedule
        //    {
        //        TrainerRegistrationId = trainer.Id,

        //        ScreeningDate =
        //            model.ScreeningDate.Value,

        //        StartTime =
        //            model.StartTime.Value,

        //        EndTime =
        //            model.EndTime,

        //        ScreeningMode =
        //            screeningMode,

        //        Location =
        //            string.Equals(
        //                screeningMode,
        //                "Offline",
        //                StringComparison.OrdinalIgnoreCase)
        //                ? model.Location?.Trim()
        //                : null,

        //        MeetingLink =
        //            string.Equals(
        //                screeningMode,
        //                "Online",
        //                StringComparison.OrdinalIgnoreCase)
        //                ? model.MeetingLink?.Trim()
        //                : null,

        //        Remarks =
        //            string.IsNullOrWhiteSpace(model.Remarks)
        //                ? null
        //                : model.Remarks.Trim(),

        //        Status = "Scheduled",

        //        CreatedDate = DateTime.Now,

        //        EmailSent = false
        //    };

        //    _context.ScreeningSchedule.Add(screening);

        //    await _context.SaveChangesAsync();

        //    bool emailSent = false;

        //    if (!string.IsNullOrWhiteSpace(trainer.Email))
        //    {
        //        try
        //        {
        //            string templatePath = Path.Combine(
        //                _environment.WebRootPath,
        //                "EmailTemplates",
        //                "TrainerScreeningSchedule.html");

        //            if (!System.IO.File.Exists(templatePath))
        //            {
        //                _logger.LogError(
        //                    "Screening email template not found. Path: {TemplatePath}",
        //                    templatePath);
        //            }
        //            else
        //            {
        //                string baseUrl =
        //                    $"{Request.Scheme}://{Request.Host}";

        //                var replacements =
        //                    new Dictionary<string, string>
        //                    {
        //                        ["BaseUrl"] =
        //                            baseUrl,

        //                        ["TrainerName"] =
        //                            trainer.CandidateName ?? string.Empty,

        //                        ["RegistrationNo"] =
        //                            trainer.RegistrationNo ?? string.Empty,

        //                        ["ScreeningDate"] =
        //                            model.ScreeningDate.Value
        //                                .ToString("dd-MM-yyyy"),

        //                        ["StartTime"] =
        //                            model.StartTime.Value
        //                                .ToString(@"hh\:mm"),

        //                        ["EndTime"] =
        //                            model.EndTime.HasValue
        //                                ? model.EndTime.Value
        //                                    .ToString(@"hh\:mm")
        //                                : "N/A",

        //                        ["ScreeningMode"] =
        //                            screeningMode,

        //                        ["Location"] =
        //                            string.Equals(
        //                                screeningMode,
        //                                "Offline",
        //                                StringComparison.OrdinalIgnoreCase)
        //                                ? model.Location?.Trim()
        //                                    ?? string.Empty
        //                                : string.Empty,

        //                        ["MeetingLink"] =
        //                            string.Equals(
        //                                screeningMode,
        //                                "Online",
        //                                StringComparison.OrdinalIgnoreCase)
        //                                ? model.MeetingLink?.Trim()
        //                                    ?? string.Empty
        //                                : string.Empty,

        //                        ["Remarks"] =
        //                            string.IsNullOrWhiteSpace(
        //                                model.Remarks)
        //                                ? "N/A"
        //                                : model.Remarks.Trim()
        //                    };


        //                string result =
        //                    await _emailService.SendEmailAsync(
        //                        trainer.Email.Trim(),
        //                        "Trainer Screening Scheduled - TSSC",
        //                        templatePath,
        //                        replacements);
        //                //added in 01dec2026
        //                // Send the same screening email to Sanjay
        //                string sanjayResult =
        //                    await _emailService.SendEmailAsync(
        //                        "sanjaymehrotra@tsscindia.com",
        //                        "Trainer Screening Scheduled - TSSC",
        //                        templatePath,
        //                        replacements);

        //                if (!string.Equals(
        //                        sanjayResult?.Trim(),
        //                        "True",
        //                        StringComparison.OrdinalIgnoreCase))
        //                {
        //                    _logger.LogError(
        //                        "Screening email failed for Sanjay Mehrotra. Result: {Result}",
        //                        sanjayResult);
        //                }
        //                //added in 01dec2026

        //                if (string.Equals(
        //                        result?.Trim(),
        //                        "True",
        //                        StringComparison.OrdinalIgnoreCase))
        //                {
        //                    screening.EmailSent = true;

        //                    await _context.SaveChangesAsync();

        //                    emailSent = true;

        //                    _logger.LogInformation(
        //                        "Screening email sent successfully. " +
        //                        "ScreeningId: {ScreeningId}, TrainerId: {TrainerId}, Email: {Email}",
        //                        screening.Id,
        //                        trainer.Id,
        //                        trainer.Email);
        //                }
        //                else
        //                {
        //                    _logger.LogError(
        //                        "Screening email failed. " +
        //                        "ScreeningId: {ScreeningId}, TrainerId: {TrainerId}, " +
        //                        "Email: {Email}, ServiceResult: {Result}",
        //                        screening.Id,
        //                        trainer.Id,
        //                        trainer.Email,
        //                        result);
        //                }
        //            }
        //        }
        //        catch (Exception ex)
        //        {
        //            _logger.LogError(
        //                ex,
        //                "Exception while sending screening email. " +
        //                "ScreeningId: {ScreeningId}, TrainerId: {TrainerId}, Email: {Email}",
        //                screening.Id,
        //                trainer.Id,
        //                trainer.Email);
        //        }
        //    }
        //    else
        //    {
        //        _logger.LogWarning(
        //            "Trainer email is empty. TrainerId: {TrainerId}",
        //            trainer.Id);
        //    }
        //    if (emailSent)
        //    {
        //        TempData["msg"] =
        //            "Screening scheduled successfully and email sent to the trainer.";
        //    }
        //    else
        //    {
        //        TempData["msg"] =
        //            "Screening scheduled successfully, but email could not be sent.";
        //    }


        //    return RedirectToAction(
        //        nameof(RegistrationList));
        //}

        [HttpGet]
        public async Task<IActionResult> CreateScreening(
    int trainerId,
    int? screeningId,
    bool isReschedule = false)
        {
            var trainer = await _context.TrainerRegistration
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Id == trainerId &&
                    x.EmployeeApprovalStatus == "Approved");

            if (trainer == null)
            {
                return NotFound("Trainer not found.");
            }

            var model = new ScreeningScheduleVM
            {
                TrainerRegistrationId = trainerId,
                IsReschedule = isReschedule
            };

            // Reschedule: fetch existing meeting details
            if (isReschedule)
            {
                var existingScreening = await _context.ScreeningSchedule
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x =>
                        x.Id == screeningId &&
                        x.TrainerRegistrationId == trainerId &&
                        x.Status == "Scheduled");

                if (existingScreening == null)
                {
                    return NotFound("Scheduled screening not found.");
                }

                model.ScreeningId = existingScreening.Id;
                model.ScreeningDate = existingScreening.ScreeningDate;
                model.StartTime = existingScreening.StartTime;
                model.EndTime = existingScreening.EndTime;
                model.ScreeningMode = existingScreening.ScreeningMode;
                model.Location = existingScreening.Location;
                model.MeetingLink = existingScreening.MeetingLink;
                model.Remarks = existingScreening.Remarks;
            }

            model.TrainerList = new List<SelectListItem>
    {
        new SelectListItem
        {
            Value = trainerId.ToString(),
            Text = $"{trainer.CandidateName} ({trainer.RegistrationNo})",
            Selected = true
        }
    };

            return View(model);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateScreening(ScreeningScheduleVM model)
        {
            async Task LoadTrainer()
            {
                model.TrainerList = new List<SelectListItem>();

                if (!model.TrainerRegistrationId.HasValue)
                    return;

                var trainerForView = await _context.TrainerRegistration
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x =>
                        x.Id == model.TrainerRegistrationId.Value);

                if (trainerForView != null)
                {
                    model.TrainerList = new List<SelectListItem>
            {
                new SelectListItem
                {
                    Value = trainerForView.Id.ToString(),
                    Text = $"{trainerForView.CandidateName} ({trainerForView.RegistrationNo})",
                    Selected = true
                }
            };
                }
            }

            if (!ModelState.IsValid)
            {
                await LoadTrainer();
                return View(model);
            }

            if (!model.TrainerRegistrationId.HasValue)
            {
                TempData["error"] = "Trainer is required.";

                await LoadTrainer();
                return View(model);
            }

            var trainer = await _context.TrainerRegistration
                .FirstOrDefaultAsync(x =>
                    x.Id == model.TrainerRegistrationId.Value);

            if (trainer == null)
            {
                TempData["error"] = "Trainer not found.";
                return RedirectToAction(nameof(RegistrationList));
            }

            // Fetch existing screening for reschedule
            ScreeningSchedule? screening = null;

            if (model.IsReschedule)
            {
                if (!model.ScreeningId.HasValue)
                {
                    TempData["error"] = "Screening ID is required.";
                    return RedirectToAction(nameof(RegistrationList));
                }

                screening = await _context.ScreeningSchedule
                    .FirstOrDefaultAsync(x =>
                        x.Id == model.ScreeningId.Value &&
                        x.TrainerRegistrationId == trainer.Id &&
                        x.Status == "Scheduled");

                if (screening == null)
                {
                    TempData["error"] = "Scheduled screening not found.";
                    return RedirectToAction(nameof(RegistrationList));
                }
            }

            if (!model.ScreeningDate.HasValue)
            {
                ModelState.AddModelError(
                    "ScreeningDate",
                    "Screening Date is required.");

                await LoadTrainer();
                return View(model);
            }

            if (!model.StartTime.HasValue)
            {
                ModelState.AddModelError(
                    "StartTime",
                    "Start Time is required.");

                await LoadTrainer();
                return View(model);
            }

            if (model.EndTime.HasValue &&
                model.EndTime.Value <= model.StartTime.Value)
            {
                ModelState.AddModelError(
                    "EndTime",
                    "End Time must be greater than Start Time.");

                await LoadTrainer();
                return View(model);
            }

            if (string.IsNullOrWhiteSpace(model.ScreeningMode))
            {
                ModelState.AddModelError(
                    "ScreeningMode",
                    "Please select Screening Mode.");

                await LoadTrainer();
                return View(model);
            }

            var screeningMode = model.ScreeningMode.Trim();

            if (string.Equals(
                    screeningMode,
                    "Online",
                    StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(model.MeetingLink))
            {
                ModelState.AddModelError(
                    "MeetingLink",
                    "Meeting Link is required for online screening.");

                await LoadTrainer();
                return View(model);
            }

            if (string.Equals(
                    screeningMode,
                    "Offline",
                    StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(model.Location))
            {
                ModelState.AddModelError(
                    "Location",
                    "Location is required for offline screening.");

                await LoadTrainer();
                return View(model);
            }

            // Duplicate check - exclude current screening during reschedule
            var duplicate = await _context.ScreeningSchedule
                .AsNoTracking()
                .AnyAsync(x =>
                    x.TrainerRegistrationId == trainer.Id &&
                    x.ScreeningDate == model.ScreeningDate.Value &&
                    x.StartTime == model.StartTime.Value &&
                    x.Status != "Cancelled" &&
                    (!model.IsReschedule ||
                     x.Id != model.ScreeningId.Value));

            if (duplicate)
            {
                ModelState.AddModelError(
                    "ScreeningDate",
                    "Screening is already scheduled for this trainer on the selected date and time.");

                await LoadTrainer();
                return View(model);
            }

            // Update existing record or create new record
            if (model.IsReschedule)
            {
                screening!.ScreeningDate = model.ScreeningDate.Value;
                screening.StartTime = model.StartTime.Value;
                screening.EndTime = model.EndTime;
                screening.ScreeningMode = screeningMode;

                screening.Location =
                    string.Equals(
                        screeningMode,
                        "Offline",
                        StringComparison.OrdinalIgnoreCase)
                        ? model.Location?.Trim()
                        : null;

                screening.MeetingLink =
                    string.Equals(
                        screeningMode,
                        "Online",
                        StringComparison.OrdinalIgnoreCase)
                        ? model.MeetingLink?.Trim()
                        : null;

                screening.Remarks =
                    string.IsNullOrWhiteSpace(model.Remarks)
                        ? null
                        : model.Remarks.Trim();

                screening.MeetingReschedule = true;
                screening.EmailSent = false;
            }
            else
            {
                screening = new ScreeningSchedule
                {
                    TrainerRegistrationId = trainer.Id,

                    ScreeningDate = model.ScreeningDate.Value,
                    StartTime = model.StartTime.Value,
                    EndTime = model.EndTime,
                    ScreeningMode = screeningMode,

                    Location =
                        string.Equals(
                            screeningMode,
                            "Offline",
                            StringComparison.OrdinalIgnoreCase)
                            ? model.Location?.Trim()
                            : null,

                    MeetingLink =
                        string.Equals(
                            screeningMode,
                            "Online",
                            StringComparison.OrdinalIgnoreCase)
                            ? model.MeetingLink?.Trim()
                            : null,

                    Remarks =
                        string.IsNullOrWhiteSpace(model.Remarks)
                            ? null
                            : model.Remarks.Trim(),

                    Status = "Scheduled",
                    CreatedDate = DateTime.Now,
                    EmailSent = false,
                    MeetingReschedule = false
                };

                _context.ScreeningSchedule.Add(screening);
            }

            await _context.SaveChangesAsync();

            bool emailSent = false;

            if (!string.IsNullOrWhiteSpace(trainer.Email))
            {
                try
                {
                    string templatePath = Path.Combine(
                        _environment.WebRootPath,
                        "EmailTemplates",
                        "TrainerScreeningSchedule.html");

                    if (!System.IO.File.Exists(templatePath))
                    {
                        _logger.LogError(
                            "Screening email template not found. Path: {TemplatePath}",
                            templatePath);
                    }
                    else
                    {
                        string baseUrl =
                            $"{Request.Scheme}://{Request.Host}";

                        var replacements = new Dictionary<string, string>
                        {
                            ["BaseUrl"] = baseUrl,

                            ["TrainerName"] =
                                trainer.CandidateName ?? string.Empty,

                            ["RegistrationNo"] =
                                trainer.RegistrationNo ?? string.Empty,

                            ["ScreeningDate"] =
                                model.ScreeningDate.Value.ToString("dd-MM-yyyy"),

                            ["StartTime"] =
                                model.StartTime.Value.ToString(@"hh\:mm"),

                            ["EndTime"] =
                                model.EndTime.HasValue
                                    ? model.EndTime.Value.ToString(@"hh\:mm")
                                    : "N/A",

                            ["ScreeningMode"] = screeningMode,

                            ["Location"] =
                                string.Equals(
                                    screeningMode,
                                    "Offline",
                                    StringComparison.OrdinalIgnoreCase)
                                    ? model.Location?.Trim() ?? string.Empty
                                    : string.Empty,

                            ["MeetingLink"] =
                                string.Equals(
                                    screeningMode,
                                    "Online",
                                    StringComparison.OrdinalIgnoreCase)
                                    ? model.MeetingLink?.Trim() ?? string.Empty
                                    : string.Empty,

                            ["Remarks"] =
                                string.IsNullOrWhiteSpace(model.Remarks)
                                    ? "N/A"
                                    : model.Remarks.Trim()
                        };

                        string emailSubject = model.IsReschedule
                            ? "Trainer Screening Rescheduled - TSSC"
                            : "Trainer Screening Scheduled - TSSC";

                        string result =
                            await _emailService.SendEmailAsync(
                                trainer.Email.Trim(),
                                emailSubject,
                                templatePath,
                                replacements);

                        // Send the same screening email to Sanjay
                        string sanjayResult =
                            await _emailService.SendEmailAsync(
                                "sanjaymehrotra@tsscindia.com",
                                emailSubject,
                                templatePath,
                                replacements);

                        if (!string.Equals(
                                sanjayResult?.Trim(),
                                "True",
                                StringComparison.OrdinalIgnoreCase))
                        {
                            _logger.LogError(
                                "Screening email failed for Sanjay Mehrotra. Result: {Result}",
                                sanjayResult);
                        }

                        if (string.Equals(
                                result?.Trim(),
                                "True",
                                StringComparison.OrdinalIgnoreCase))
                        {
                            screening.EmailSent = true;

                            await _context.SaveChangesAsync();

                            emailSent = true;

                            _logger.LogInformation(
                                "Screening email sent successfully. " +
                                "ScreeningId: {ScreeningId}, TrainerId: {TrainerId}, Email: {Email}",
                                screening.Id,
                                trainer.Id,
                                trainer.Email);
                        }
                        else
                        {
                            _logger.LogError(
                                "Screening email failed. " +
                                "ScreeningId: {ScreeningId}, TrainerId: {TrainerId}, " +
                                "Email: {Email}, ServiceResult: {Result}",
                                screening.Id,
                                trainer.Id,
                                trainer.Email,
                                result);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Exception while sending screening email. " +
                        "ScreeningId: {ScreeningId}, TrainerId: {TrainerId}, Email: {Email}",
                        screening.Id,
                        trainer.Id,
                        trainer.Email);
                }
            }
            else
            {
                _logger.LogWarning(
                    "Trainer email is empty. TrainerId: {TrainerId}",
                    trainer.Id);
            }

            if (emailSent)
            {
                TempData["msg"] = model.IsReschedule
                    ? "Screening rescheduled successfully and email sent to the trainer."
                    : "Screening scheduled successfully and email sent to the trainer.";
            }
            else
            {
                TempData["msg"] = model.IsReschedule
                    ? "Screening rescheduled successfully, but email could not be sent."
                    : "Screening scheduled successfully, but email could not be sent.";
            }

            return RedirectToAction(nameof(RegistrationList));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateScreeningResult( int id,string status,string remarks)
        {
            var screening = await _context.ScreeningSchedule
                .Include(x => x.TrainerRegistration)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (screening == null)
            {
                TempData["error"] = "Screening record not found.";

                return RedirectToAction(
                    nameof(RegistrationList));
            }
            if (!string.Equals(
                    screening.Status,
                    "Scheduled",
                    StringComparison.OrdinalIgnoreCase))
            {
                TempData["error"] =
                    "Screening result has already been updated.";

                return RedirectToAction(
                    nameof(RegistrationList));
            }
            var validStatuses = new[]
            {
        "Success",
        "Rejected",
        "On Hold"
    };

            if (string.IsNullOrWhiteSpace(status) ||
                !validStatuses.Any(x =>
                    string.Equals(
                        x,
                        status.Trim(),
                        StringComparison.OrdinalIgnoreCase)))
            {
                TempData["error"] =
                    "Please select a valid screening result.";

                return RedirectToAction(
                    nameof(RegistrationList));
            }

            status = status.Trim();
            if (string.IsNullOrWhiteSpace(remarks))
            {
                TempData["error"] =
                    "Screening remarks are required.";

                return RedirectToAction(
                    nameof(RegistrationList));
            }

            remarks = remarks.Trim();
            if (!screening.EndTime.HasValue)
            {
                TempData["error"] =
                    "Screening end time is not available.";

                return RedirectToAction(
                    nameof(RegistrationList));
            }
            var screeningEndDateTime =
                screening.ScreeningDate.Date
                    .Add(screening.EndTime.Value);

            //if (DateTime.Now < screeningEndDateTime)
            //{
            //    TempData["error"] =
            //        "Screening result can be updated only after the screening end time.";

            //    return RedirectToAction(
            //        nameof(RegistrationList));
            //}

            screening.Status = status;
            screening.Remarks = remarks;
            screening.UpdatedDate = DateTime.Now;
            if (screening.TrainerRegistration != null)
            {
                switch (status)
                {
                    case "Success":

                        screening.TrainerRegistration.Status =
                            "Approved";

                        screening.TrainerRegistration.IsActive =
                            true;

                        break;


                    case "Rejected":

                        screening.TrainerRegistration.Status =
                            "Rejected";

                        screening.TrainerRegistration.IsActive =
                            false;

                        break;


                    case "On Hold":

                        screening.TrainerRegistration.Status =
                            "On Hold";

                        screening.TrainerRegistration.IsActive =
                            true;

                        break;
                }

                screening.TrainerRegistration.UpdatedDate =
                    DateTime.Now;
            }
            await _context.SaveChangesAsync();

            TempData["msg"] =
                $"Screening result updated successfully as {status}.";

            return RedirectToAction(
                nameof(RegistrationList));
        }
        [HttpGet]
        public async Task<IActionResult> PaymentApproval(string tab = "Pending")
        {
            var query = _context.TrainerRegistration
                .AsNoTracking()
                .Where(x =>
                    x.PaymentStatus == "Success" 
                    //&& x.PaymentVerified
                    );

            if (string.Equals(tab, "Approved", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.FinanceApproved);
            }
            else
            {
                query = query.Where(x => !x.FinanceApproved);
                tab = "Pending";
            }

            var trainers = await query
                .OrderByDescending(x => x.PaymentDate)
                .Select(x => new TrainerRegistrationViewModel
                {
                    Id = x.Id,
                    CandidateName = x.CandidateName,
                    JobRoleId = x.JobRoleId,

                    JobRoleName = _context.JobRoles
                        .Where(j => j.Id == x.JobRoleId)
                        .Select(j => j.JobRoleTitle)
                        .FirstOrDefault(),

                    Email = x.Email ?? string.Empty,

                    PaymentStatus = x.PaymentStatus,
                    PaymentDate = x.PaymentDate,
                    //PaymentVerified = x.PaymentVerified,
                    FinanceApproved = x.FinanceApproved,
                    FinanceApprovedDate = x.FinanceApprovedDate
                })
                .ToListAsync();

            ViewBag.ActiveTab = tab;

            return View(trainers);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApprovePayment(int id, string FinanceReferenceNo)
        {
            var trainer = await _context.TrainerRegistration
                .FirstOrDefaultAsync(x => x.Id == id);

            if (trainer == null)
            {
                TempData["error"] = "Trainer not found.";

                return RedirectToAction(
                    nameof(PaymentApproval),
                    new { tab = "Pending" });
            }

            if (/*!trainer.PaymentVerified ||*/
                !string.Equals(
                    trainer.PaymentStatus,
                    "Success",
                    StringComparison.OrdinalIgnoreCase))
            {
                TempData["error"] =
                    "Payment must be verified before Finance approval.";

                return RedirectToAction(
                    nameof(PaymentApproval),
                    new { tab = "Pending" });
            }

            trainer.FinanceApproved = true;
            trainer.FinanceApprovedDate = DateTime.Now;
            trainer.UpdatedDate = DateTime.Now;
            trainer.FinanceReferenceNo = FinanceReferenceNo;

            await _context.SaveChangesAsync();

            TempData["msg"] =
                "Payment approved by Finance successfully.";

            return RedirectToAction(
                nameof(PaymentApproval),
                new { tab = "Approved" });
        }
        //[HttpGet]
        //public async Task<IActionResult> AssignAgencyToBatch()
        //{
        //    var batches = await _context.BatchMaster
        //        .AsNoTracking()
        //        .Include(x => x.JobRole)
        //        .Include(x => x.AssessmentAgency)
        //        .Where(x =>
        //            _context.BatchMasterTrainers.Any(bt =>
        //                bt.BatchId == x.Id &&
        //                bt.TrainerRegistration != null &&
        //                bt.TrainerRegistration.FinanceApproved &&
        //                //bt.TrainerRegistration.PaymentVerified &&
        //                bt.TrainerRegistration.IsActive
        //            ))
        //        .OrderByDescending(x => x.Id)
        //        .ToListAsync();

        //    var agencies = await _context.AssessmentAgency
        //        .AsNoTracking()
        //        .Where(x => x.IsActive)
        //        .OrderBy(x => x.AgencyName)
        //        .ToListAsync();

        //    ViewBag.Agencies = agencies;

        //    return View(batches);
        //}
        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> AssignAgencyToBatch(int batchId,int assessmentAgencyId)
        //{
        //    var batch = await _context.BatchMaster
        //        .FirstOrDefaultAsync(x => x.Id == batchId);

        //    if (batch == null)
        //    {
        //        TempData["error"] = "Batch not found.";
        //        return RedirectToAction(nameof(AssignAgencyToBatch), new { batchId });
        //    }

        //    var agency = await _context.AssessmentAgency
        //        .FirstOrDefaultAsync(x =>
        //            x.Id == assessmentAgencyId &&
        //            x.IsActive);

        //    if (agency == null)
        //    {
        //        TempData["error"] = "Please select a valid active agency.";

        //        return RedirectToAction(
        //            nameof(AssignAgencyToBatch),
        //            new { batchId });
        //    }

        //    // Existing batch row update
        //    batch.AssessmentAgencyId = agency.Id;
        //    batch.AssignedBy = _userManager.GetUserId(User);
        //    batch.AssignedDate = DateTime.Now;

        //    // Send request to Vertical Head
        //    batch.AgencyApprovalStatus = "Pending";

        //    batch.UpdatedDate = DateTime.Now;

        //    await _context.SaveChangesAsync();

        //    TempData["msg"] =
        //        "Assessment Agency request sent to Vertical Head for approval.";

        //    return RedirectToAction(nameof(AssignAgencyToBatch), new { batchId });
        //}

        //[HttpGet]
        //public async Task<IActionResult> AgencyApprovalByManager()
        //{
        //    var batches = await _context.BatchMaster
        //        .AsNoTracking()
        //        .Include(x => x.JobRole)
        //        .Include(x => x.AssessmentAgency)
        //        .Where(x =>
        //            x.AssessmentAgencyId != null &&
        //            x.AgencyApprovalStatus == "Pending")
        //        .OrderByDescending(x => x.AssignedDate)
        //        .ToListAsync();

        //    return View(batches);
        //}
        [HttpGet]
        public async Task<IActionResult> AgencyApprovalByManager()
        {
            var batches = await _context.BatchMaster
                .AsNoTracking()
                .Include(x => x.JobRole)

                // Domain Details
                .Include(x => x.DomainAssessmentAgency)
                .Include(x => x.DomainMasterTrainer)

                // Platform Details
                .Include(x => x.PlatformAssessmentAgency)
                .Include(x => x.PlatformMasterTrainer)

                // Only pending batches
                .Where(x => x.AgencyApprovalStatus == "Pending")

                .OrderByDescending(x => x.CreatedDate)
                .ToListAsync();

            return View(batches);
        }
        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> AgencyApprovalByManager(int id)
        //{
        //    var batch = await _context.BatchMaster
        //        .FirstOrDefaultAsync(x => x.Id == id);

        //    if (batch == null)
        //    {
        //        TempData["error"] = "Batch not found.";
        //        return RedirectToAction(nameof(AgencyApprovalByManager));
        //    }

        //    if (batch.AssessmentAgencyId == null)
        //    {
        //        TempData["error"] = "Assessment Agency is not assigned.";
        //        return RedirectToAction(nameof(AgencyApprovalByManager));
        //    }

        //    if (!string.Equals(
        //            batch.AgencyApprovalStatus,
        //            "Pending",
        //            StringComparison.OrdinalIgnoreCase))
        //    {
        //        TempData["error"] = "This agency request has already been processed.";
        //        return RedirectToAction(nameof(AgencyApprovalByManager));
        //    }

        //    var currentUser = await _userManager.GetUserAsync(User);

        //    if (currentUser == null)
        //    {
        //        TempData["error"] = "Logged-in user not found.";
        //        return RedirectToAction(nameof(AgencyApprovalByManager));
        //    }

        //    var employee = await _context.Employee
        //        .FirstOrDefaultAsync(x => x.ApplicationUserId == currentUser.Id);

        //    if (employee == null)
        //    {
        //        TempData["error"] = "Employee record not found.";
        //        return RedirectToAction(nameof(AgencyApprovalByManager));
        //    }
        //    ////need to auto send batch to agency when manager approve
        //    batch.AgencySent = true;
        //    batch.AgencySentDate = DateTime.Now;
        //    //---------------------------------------------------
        //    batch.AgencyApprovalStatus = "Approved";
        //    batch.VerticalHeadApprovedBy = employee.EmployeeId.ToString();
        //    batch.VerticalHeadApprovedDate = DateTime.Now;
        //    await _context.SaveChangesAsync();

        //    // GET TRAINER / TOA FOR THIS BATCH
        //    // =====================================================

        //    var trainers = await _context.BatchMasterTrainers
        //        .AsNoTracking()
        //        .Include(x => x.TrainerRegistration)
        //        .Where(x =>
        //            x.BatchId == batch.Id &&
        //            x.TrainerRegistration != null &&
        //            x.TrainerRegistration.IsActive)
        //        .Select(x => x.TrainerRegistration!)
        //        .ToListAsync();

        //    // =====================================================
        //    // SEND EMAIL TO TOA / TRAINER
        //    // =====================================================

        //    foreach (var trainer in trainers)
        //    {
        //        if (string.IsNullOrWhiteSpace(trainer.Email))
        //            continue;

        //        try
        //        {
        //            string baseUrl = $"{Request.Scheme}://{Request.Host}";

        //            var replacements = new Dictionary<string, string>
        //{
        //    { "BaseUrl", baseUrl },

        //    { "Name",
        //        trainer.CandidateName ?? string.Empty },

        //    { "BatchName",
        //        batch.BatchName ?? string.Empty },

        //    { "BatchCode",
        //        batch.BatchCode ?? string.Empty },

        //    { "StartDate",
        //        batch.StartDate?.ToString("dd-MMM-yyyy") ?? "N/A" },

        //    { "PortalUrl",
        //        $"{baseUrl}/Trainer/Home/Index" },

        //    { "SupportEmail",
        //        "it@tsscindia.com" }
        //};


        //            // =====================================================
        //            // EMAIL 1 - SHORT BATCH READY EMAIL
        //            // =====================================================

        //            string templatePath1 = Path.Combine(
        //                _environment.WebRootPath,
        //                "EmailTemplates",
        //                "TrainerBatchReadyEmail.html"
        //            );

        //            string result1 = await _emailService.SendEmailAsync(
        //                trainer.Email,
        //                "Training Batch Ready - TSSC",
        //                templatePath1,
        //                replacements
        //            );


        //            // =====================================================
        //            // CHECK EMAIL 1
        //            // =====================================================

        //            if (result1 != "True")
        //            {
        //                batch.EmailSent = false;
        //                batch.UpdatedDate = DateTime.Now;

        //                await _context.SaveChangesAsync();

        //                _logger.LogError(
        //                    "First batch ready email failed for {Email}. Error: {Error}",
        //                    trainer.Email,
        //                    result1
        //                );

        //                TempData["error"] =
        //                    "Assessment Agency approved, but first email could not be sent.";

        //                continue;
        //            }


        //            // =====================================================
        //            // EMAIL 2 - DETAILED TRAINING NOTIFICATION
        //            // =====================================================

        //            string templatePath2 = Path.Combine(
        //                _environment.WebRootPath,
        //                "EmailTemplates",
        //                "TrainerBatchReadyNotification.html"
        //            );

        //            string result2 = await _emailService.SendEmailAsync(
        //                trainer.Email,
        //                "Training Instructions - TSSC",
        //                templatePath2,
        //                replacements
        //            );


        //            // =====================================================
        //            // CHECK EMAIL 2
        //            // =====================================================

        //            if (result2 != "True")
        //            {
        //                batch.EmailSent = false;
        //                batch.UpdatedDate = DateTime.Now;

        //                await _context.SaveChangesAsync();

        //                _logger.LogError(
        //                    "Second batch notification email failed for {Email}. Error: {Error}",
        //                    trainer.Email,
        //                    result2
        //                );

        //                TempData["error"] =
        //                    "First email sent, but second notification email could not be sent.";

        //                continue;
        //            }


        //            // =====================================================
        //            // BOTH EMAILS SUCCESSFULLY SENT
        //            // =====================================================

        //            batch.EmailSent = true;
        //            batch.UpdatedDate = DateTime.Now;

        //            await _context.SaveChangesAsync();

        //            TempData["msg"] =
        //                "Assessment Agency approved and both emails sent successfully.";
        //        }
        //        catch (Exception ex)
        //        {
        //            batch.EmailSent = false;
        //            batch.UpdatedDate = DateTime.Now;

        //            await _context.SaveChangesAsync();

        //            _logger.LogError(
        //                ex,
        //                "Unable to send batch emails to {Email}",
        //                trainer.Email
        //            );

        //            TempData["error"] =
        //                "Assessment Agency approved, but email sending failed.";
        //        }
        //    }


        //    TempData["msg"] = "Assessment Agency approved successfully.";

        //    return RedirectToAction(nameof(ApprovedAgency));
        //}

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AgencyApprovalByManager(int id, string decision)
        {
            var batch = await _context.BatchMaster
                .FirstOrDefaultAsync(x => x.Id == id);

            if (batch == null)
            {
                TempData["error"] = "Batch not found.";
                return RedirectToAction(nameof(AgencyApprovalByManager));
            }

            if (!string.Equals(
                batch.AgencyApprovalStatus,
                "Pending",
                StringComparison.OrdinalIgnoreCase))
            {
                TempData["error"] = "This batch has already been processed.";
                return RedirectToAction(nameof(AgencyApprovalByManager));
            }

            if (!string.Equals(decision, "Approved", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(decision, "Rejected", StringComparison.OrdinalIgnoreCase))
            {
                TempData["error"] = "Invalid approval decision.";
                return RedirectToAction(nameof(AgencyApprovalByManager));
            }

            if (batch.DomainAssessmentAgencyId == null ||
                batch.PlatformAssessmentAgencyId == null)
            {
                TempData["error"] = "Domain and Platform Assessment Agencies must be assigned.";
                return RedirectToAction(nameof(AgencyApprovalByManager));
            }

            var currentUser = await _userManager.GetUserAsync(User);

            if (currentUser == null)
            {
                TempData["error"] = "Logged-in user not found.";
                return RedirectToAction(nameof(AgencyApprovalByManager));
            }

            var employee = await _context.Employee
                .FirstOrDefaultAsync(x => x.ApplicationUserId == currentUser.Id);

            if (employee == null)
            {
                TempData["error"] = "Employee record not found.";
                return RedirectToAction(nameof(AgencyApprovalByManager));
            }

            var now = DateTime.Now;

            // ==========================================
            // REJECT BATCH
            // ==========================================

            if (string.Equals(
                decision,
                "Rejected",
                StringComparison.OrdinalIgnoreCase))
            {
                batch.AgencyApprovalStatus = "Rejected";

                batch.AgencySent = false;
                batch.AgencySentDate = null;

                batch.UpdatedBy = currentUser.Id;
                batch.UpdatedDate = now;

                await _context.SaveChangesAsync();

                // IMPORTANT: No email will be sent on rejection.

                TempData["msg"] =
                    "Batch rejected successfully. No email notifications were sent.";

                return RedirectToAction(nameof(AgencyApprovalByManager));
            }


            // ==========================================
            // APPROVE BATCH
            // ==========================================

            batch.AgencyApprovalStatus = "Approved";

            batch.VerticalHeadApprovedBy = employee.EmployeeId.ToString();
            batch.VerticalHeadApprovedDate = now;

            batch.AgencySent = true;
            batch.AgencySentDate = now;

            batch.UpdatedBy = currentUser.Id;
            batch.UpdatedDate = now;

            await _context.SaveChangesAsync();


            // ==========================================
            // GET TRAINERS OF THIS BATCH
            // ==========================================

            var trainers = await _context.BatchMasterTrainers
                .AsNoTracking()
                .Include(x => x.TrainerRegistration)
                .Where(x =>
                    x.BatchId == batch.Id &&
                    x.TrainerRegistration != null &&
                    x.TrainerRegistration.IsActive)
                .Select(x => x.TrainerRegistration!)
                .ToListAsync();


            // ==========================================
            // SEND EMAIL TO TRAINERS
            // ==========================================

            bool allEmailsSent = true;
            int emailRecipients = 0;

            foreach (var trainer in trainers)
            {
                if (string.IsNullOrWhiteSpace(trainer.Email))
                {
                    allEmailsSent = false;
                    continue;
                }

                emailRecipients++;

                try
                {
                    string baseUrl = $"{Request.Scheme}://{Request.Host}";

                    var replacements = new Dictionary<string, string>
            {
                { "BaseUrl", baseUrl },

                { "Name", trainer.CandidateName ?? string.Empty },

                { "BatchName", batch.BatchName ?? string.Empty },

                { "BatchCode", batch.BatchCode ?? string.Empty },

                { "StartDate",
                    batch.DomainStartDate?.ToString("dd-MMM-yyyy") ?? "N/A" },

                { "PortalUrl",
                    $"{baseUrl}/Trainer/Home/Index" },

                { "SupportEmail", "it@tsscindia.com" }
            };


                    // EMAIL 1 - BATCH READY

                    string templatePath1 = Path.Combine(
                        _environment.WebRootPath,
                        "EmailTemplates",
                        "TrainerBatchReadyEmail.html"
                    );

                    string result1 = await _emailService.SendEmailAsync(
                        trainer.Email,
                        "Training Batch Ready - TSSC",
                        templatePath1,
                        replacements
                    );

                    if (!string.Equals(
                        result1?.Trim(),
                        "True",
                        StringComparison.OrdinalIgnoreCase))
                    {
                        allEmailsSent = false;

                        _logger.LogError(
                            "First batch email failed for {Email}. Error: {Error}",
                            trainer.Email,
                            result1
                        );

                        continue;
                    }


                    // EMAIL 2 - TRAINING NOTIFICATION

                    string templatePath2 = Path.Combine(
                        _environment.WebRootPath,
                        "EmailTemplates",
                        "TrainerBatchReadyNotification.html"
                    );

                    string result2 = await _emailService.SendEmailAsync(
                        trainer.Email,
                        "Training Instructions - TSSC",
                        templatePath2,
                        replacements
                    );

                    if (!string.Equals(
                        result2?.Trim(),
                        "True",
                        StringComparison.OrdinalIgnoreCase))
                    {
                        allEmailsSent = false;

                        _logger.LogError(
                            "Second batch email failed for {Email}. Error: {Error}",
                            trainer.Email,
                            result2
                        );
                    }
                }
                catch (Exception ex)
                {
                    allEmailsSent = false;

                    _logger.LogError(
                        ex,
                        "Unable to send batch emails to {Email}",
                        trainer.Email
                    );
                }
            }


            // ==========================================
            // UPDATE EMAIL STATUS
            // ==========================================

            batch.EmailSent = emailRecipients > 0 && allEmailsSent;
            batch.UpdatedDate = DateTime.Now;

            await _context.SaveChangesAsync();


            if (emailRecipients == 0)
            {
                TempData["msg"] =
                    "Batch approved successfully. No trainer email recipients found.";
            }
            else if (allEmailsSent)
            {
                TempData["msg"] =
                    "Batch approved successfully and both emails sent to trainers.";
            }
            else
            {
                TempData["error"] =
                    "Batch approved successfully, but some trainer emails could not be sent.";
            }

            return RedirectToAction(nameof(AgencyApprovalByManager));
        }

        [HttpGet]
        public async Task<IActionResult> ApprovedAgency()
        {
            var batches = await _context.BatchMaster
                .AsNoTracking()
                .Include(x => x.JobRole)

                // Domain Agency
                .Include(x => x.DomainAssessmentAgency)

                // Platform Agency
                .Include(x => x.PlatformAssessmentAgency)

                // Manager-approved batches
                .Where(x => x.AgencyApprovalStatus == "Approved")

                .OrderByDescending(x => x.VerticalHeadApprovedDate)
                .ToListAsync();

            return View(batches);
        }
        [HttpGet]
        public async Task<IActionResult> RejectedByManager()
        {
            var batches = await _context.BatchMaster
                .AsNoTracking()
                .Include(x => x.JobRole)
                .Include(x => x.DomainAssessmentAgency)
                .Include(x => x.PlatformAssessmentAgency)
                .Where(x => x.AgencyApprovalStatus == "Rejected")
                .OrderByDescending(x => x.UpdatedDate)
                .ToListAsync();

            return View("ApprovedAgency", batches);
        }
        [HttpGet]
        public async Task<IActionResult> SendToAgency()
        {
            var batches = await _context.BatchMaster
                .AsNoTracking()
                .Include(x => x.JobRole)
                .Include(x => x.AssessmentAgency)
                .Where(x =>
                    x.AgencyApprovalStatus == "Approved" &&
                    !string.IsNullOrWhiteSpace(x.VerticalHeadApprovedBy) &&
                    x.EmailSent &&
                    !x.AgencySent)
                .OrderByDescending(x => x.VerticalHeadApprovedDate)
                .ToListAsync();

            return View(batches);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendBatchToAgency(int id)
        {
            var batch = await _context.BatchMaster
                .FirstOrDefaultAsync(x => x.Id == id);

            if (batch == null)
            {
                TempData["error"] = "Batch not found.";
                return RedirectToAction(nameof(SendToAgency));
            }

            if (!string.Equals(
                    batch.AgencyApprovalStatus,
                    "Approved",
                    StringComparison.OrdinalIgnoreCase))
            {
                TempData["error"] =
                    "This batch has not been approved by Vertical Head.";

                return RedirectToAction(nameof(SendToAgency));
            }

            if (string.IsNullOrWhiteSpace(batch.VerticalHeadApprovedBy))
            {
                TempData["error"] =
                    "Vertical Head approval details are not available.";

                return RedirectToAction(nameof(SendToAgency));
            }

            if (!batch.EmailSent)
            {
                TempData["error"] =
                    "Email has not been sent to the Assessment Agency yet.";

                return RedirectToAction(nameof(SendToAgency));
            }

            if (batch.AgencySent)
            {
                TempData["error"] =
                    "This batch has already been sent to Assessment Agency.";

                return RedirectToAction(nameof(SendToAgency));
            }

            batch.AgencySent = true;
            batch.AgencySentDate = DateTime.Now;

            await _context.SaveChangesAsync();

            TempData["msg"] =
                "Batch sent to Assessment Agency successfully.";

            return RedirectToAction(nameof(SendToAgency));
        }
        //[HttpGet]
        //public async Task<IActionResult> UploadCertificate()
        //{
        //    var batches = await _context.BatchMaster
        //        .AsNoTracking()
        //        .Include(x => x.JobRole)
        //        .Include(x => x.BatchMasterTrainers)
        //            .ThenInclude(x => x.TrainerRegistration)
        //        .Where(x =>
        //            x.BatchMasterTrainers.Any())
        //        .OrderByDescending(x => x.Id)
        //        .ToListAsync();

        //    return View(batches);
        //}
        [HttpGet]
        public async Task<IActionResult> UploadCertificate()
        {
            var batches = await _context.BatchMaster
                .AsNoTracking()
                .Include(x => x.JobRole)

                // Domain and Platform Agency
                .Include(x => x.DomainAssessmentAgency)
                .Include(x => x.PlatformAssessmentAgency)

                // Domain and Platform Master Trainer
                .Include(x => x.DomainMasterTrainer)
                .Include(x => x.PlatformMasterTrainer)

                // Batch Trainers
                .Include(x => x.BatchMasterTrainers)
                    .ThenInclude(x => x.TrainerRegistration)

                .Where(x => x.BatchMasterTrainers.Any())
                .OrderByDescending(x => x.Id)
                .ToListAsync();

            return View(batches);
        }
        [HttpGet]
        public async Task<IActionResult> CertificateCandidates(int batchId)
        {
            var batch = await _context.BatchMaster
                .AsNoTracking()
                .Include(x => x.JobRole)
                .FirstOrDefaultAsync(x => x.Id == batchId);

            if (batch == null)
            {
                TempData["error"] = "Batch not found.";

                return RedirectToAction(nameof(UploadCertificate));
            }


            var trainers = await _context.BatchMasterTrainers
                .AsNoTracking()
                .Include(x => x.TrainerRegistration)
                .Where(x =>
                    x.BatchId == batchId &&
                    x.TrainerRegistration != null &&
                    x.TrainerRegistration.RaiseReq &&
                    x.ResultUploaded)
                .OrderBy(x => x.TrainerRegistration!.CandidateName)
                .ToListAsync();


            ViewBag.Batch = batch;

            return View(trainers);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadTrainerCertificate(int trainerId, IFormFile certificateFile,string certificateNo)
        {
            var trainer = await _context.TrainerRegistration
                .FirstOrDefaultAsync(x =>
                    x.Id == trainerId &&
                    x.IsActive &&
                    x.RaiseReq);

            if (trainer == null)
            {
                TempData["error"] =
                    "Trainer certificate request not found.";

                return RedirectToAction(nameof(UploadCertificate));
            }
            var batchMapping = await _context.BatchMasterTrainers
                .Include(x => x.Batch)
                .FirstOrDefaultAsync(x =>
                    x.TrainerRegistrationId == trainerId &&
                    x.ResultUploaded);

            if (batchMapping == null)
            {
                TempData["error"] =
                    "Result has not been uploaded for this trainer.";

                return RedirectToAction(nameof(UploadCertificate));
            }
            if (certificateFile == null ||
                certificateFile.Length == 0)
            {
                TempData["error"] =
                    "Please select a certificate PDF.";

                return RedirectToAction(
                    nameof(CertificateCandidates),
                    new
                    {
                        batchId = batchMapping.BatchId
                    });
            }
            const long maxFileSize = 10 * 1024 * 1024;

            if (certificateFile.Length > maxFileSize)
            {
                TempData["error"] =
                    "Certificate file size must not exceed 10 MB.";

                return RedirectToAction(
                    nameof(CertificateCandidates),
                    new
                    {
                        batchId = batchMapping.BatchId
                    });
            }
            var extension =
                Path.GetExtension(certificateFile.FileName)
                    .ToLowerInvariant();

            if (extension != ".pdf")
            {
                TempData["error"] =
                    "Only PDF certificate files are allowed.";

                return RedirectToAction(
                    nameof(CertificateCandidates),
                    new
                    {
                        batchId = batchMapping.BatchId
                    });
            }
            try
            {
                var registrationNo =
                    !string.IsNullOrWhiteSpace(
                        trainer.RegistrationNo)
                            ? trainer.RegistrationNo
                            : $"Trainer-{trainer.Id}";


                foreach (var invalidChar
                    in Path.GetInvalidFileNameChars())
                {
                    registrationNo =
                        registrationNo.Replace(
                            invalidChar.ToString(),
                            string.Empty);
                }


                var uploadFolder = Path.Combine(
                    _environment.WebRootPath,
                    "uploads",
                    "TrainerCertificates",
                    registrationNo);


                Directory.CreateDirectory(uploadFolder);

                var fileName =
                    $"Certificate_{registrationNo}_{DateTime.Now:yyyyMMddHHmmss}_{Guid.NewGuid():N}.pdf";


                var filePath =
                    Path.Combine(
                        uploadFolder,
                        fileName);
                await using (var stream = new FileStream(
                    filePath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    await certificateFile.CopyToAsync(stream);
                }
                trainer.CertificateUploaded = true;
                trainer.CertificateNo = certificateNo;
                trainer.CertificateUploadedDate =
                    DateTime.Now;

                trainer.CertificateFileName =
                    fileName;

                trainer.CertificateFilePath =
                    Path.Combine(
                        "uploads",
                        "TrainerCertificates",
                        registrationNo,
                        fileName)
                    .Replace("\\", "/");

                trainer.UpdatedDate = DateTime.Now;
                await _context.SaveChangesAsync();


                TempData["msg"] =
                    $"Certificate uploaded successfully for {trainer.CandidateName}.";
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error uploading certificate for TrainerId {TrainerId}",
                    trainerId);

                TempData["error"] =
                    "Unable to upload certificate.";
            }


            return RedirectToAction(
                nameof(CertificateCandidates),
                new
                {
                    batchId = batchMapping.BatchId
                });
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestScreeningResult(int id)
        {
            var screening = await _context.ScreeningSchedule
                .FirstOrDefaultAsync(x => x.Id == id);

            if (screening == null)
                return NotFound();

            if (!string.Equals(
                screening.Status,
                "Scheduled",
                StringComparison.OrdinalIgnoreCase))
            {
                TempData["error"] = "This screening is not available for result request.";
                return RedirectToAction(nameof(RegistrationList));
            }

            if (screening.ResultRequested)
            {
                TempData["msg"] = "Result request has already been sent.";
                return RedirectToAction(nameof(RegistrationList));
            }

            screening.ResultRequested = true;
            await _context.SaveChangesAsync();

            TempData["msg"] = "Result request sent to Manager successfully.";

            return RedirectToAction(nameof(RegistrationList));
        }
        [HttpGet]
        public async Task<IActionResult> BatchDetails(int id)
        {
            var batch = await _context.BatchMaster
                .AsNoTracking()
                .Include(x => x.JobRole)
                .Include(x => x.DomainAssessmentAgency)
                .Include(x => x.PlatformAssessmentAgency)
                .Include(x => x.DomainMasterTrainer)
                .Include(x => x.PlatformMasterTrainer)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (batch == null)
            {
                return NotFound();
            }

            var trainers = await (
                from bt in _context.BatchMasterTrainers.AsNoTracking()
                join tr in _context.TrainerRegistration.AsNoTracking()
                    on bt.TrainerRegistrationId equals tr.Id
                where bt.BatchId == batch.Id
                orderby tr.CandidateName
                select tr
            ).ToListAsync();

            ViewBag.BatchTrainers = trainers;

            return View(batch);
        }

        [HttpGet]
        public async Task<IActionResult> BatchReassign(int id, string section = "agency")
        {
            var batch = await _context.BatchMaster
                .AsNoTracking()
                .Include(x => x.JobRole)
                .Include(x => x.DomainAssessmentAgency)
                .Include(x => x.PlatformAssessmentAgency)
                .Include(x => x.DomainMasterTrainer)
                .Include(x => x.PlatformMasterTrainer)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (batch == null)
            {
                TempData["error"] = "Batch not found.";
                return RedirectToAction(nameof(BatchList));
            }

            ViewBag.AssessmentAgencyList = await _context.AssessmentAgency
                .AsNoTracking()
                .Where(x => x.IsActive)
                .OrderBy(x => x.AgencyName)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.AgencyName
                })
                .ToListAsync();

            ViewBag.MasterTrainerList = await _context.TrainerRegistration
                .AsNoTracking()
                .Where(x => x.RegistrantType == "MasterTrainer")
                .OrderBy(x => x.CandidateName)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.CandidateName + " (" + x.RegistrationNo + ")"
                })
                .ToListAsync();

            ViewBag.ActiveSection =
                section?.Trim().ToLower() == "trainer"
                    ? "trainer"
                    : "agency";

            return View("BatchReassign", batch);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveBatchReassign(
    int id,
    int? DomainAssessmentAgencyId,
    int? PlatformAssessmentAgencyId,
    int? DomainMasterTrainerId,
    int? PlatformMasterTrainerId,
    DateTime? DomainStartDate,
    DateTime? DomainEndDate,
    DateTime? PlatformStartDate,
    DateTime? PlatformEndDate)
        {
            var currentUserId = _userManager.GetUserId(User);

            if (string.IsNullOrEmpty(currentUserId))
                return Unauthorized();

            var batch = await _context.BatchMaster
                .FirstOrDefaultAsync(x => x.Id == id);

            if (batch == null)
            {
                TempData["error"] = "Batch not found.";
                return RedirectToAction(nameof(BatchList));
            }

            // -----------------------------------------
            // DATE VALIDATION
            // -----------------------------------------

            if (!DomainStartDate.HasValue ||
                !DomainEndDate.HasValue ||
                !PlatformStartDate.HasValue ||
                !PlatformEndDate.HasValue)
            {
                TempData["error"] = "Please select all dates.";

                return RedirectToAction(nameof(BatchReassign), new { id });
            }

            if (DomainStartDate.Value.Date > DomainEndDate.Value.Date ||
                PlatformStartDate.Value.Date > PlatformEndDate.Value.Date)
            {
                TempData["error"] = "Start date cannot be greater than end date.";

                return RedirectToAction(nameof(BatchReassign), new { id });
            }

            // -----------------------------------------
            // CHECK WHAT HAS CHANGED
            // -----------------------------------------

            bool domainDateChanged =
                batch.DomainStartDate?.Date != DomainStartDate.Value.Date ||
                batch.DomainEndDate?.Date != DomainEndDate.Value.Date;

            bool platformDateChanged =
                batch.PlatformStartDate?.Date != PlatformStartDate.Value.Date ||
                batch.PlatformEndDate?.Date != PlatformEndDate.Value.Date;

            bool domainAgencyChanged =
                batch.DomainAssessmentAgencyId != DomainAssessmentAgencyId;

            bool platformAgencyChanged =
                batch.PlatformAssessmentAgencyId != PlatformAssessmentAgencyId;

            bool domainTrainerChanged =
                batch.DomainMasterTrainerId != DomainMasterTrainerId;

            bool platformTrainerChanged =
                batch.PlatformMasterTrainerId != PlatformMasterTrainerId;

            bool agencyChanged =
                domainAgencyChanged || platformAgencyChanged;

            bool trainerChanged =
                domainTrainerChanged || platformTrainerChanged;

            bool anyDateChanged =
                domainDateChanged || platformDateChanged;

            // -----------------------------------------
            // CHECK NO CHANGES
            // -----------------------------------------

            if (!agencyChanged && !trainerChanged && !anyDateChanged)
            {
                TempData["error"] = "No changes found.";
                return RedirectToAction(nameof(BatchDetails), new { id });
            }

            // -----------------------------------------
            // AGENCY VALIDATION
            // -----------------------------------------

            if (domainAgencyChanged)
            {
                if (!DomainAssessmentAgencyId.HasValue)
                {
                    TempData["error"] = "Please select Domain Assessment Agency.";
                    return RedirectToAction(nameof(BatchReassign), new { id });
                }

                bool validAgency = await _context.AssessmentAgency.AnyAsync(x =>
                    x.Id == DomainAssessmentAgencyId.Value && x.IsActive);

                if (!validAgency)
                {
                    TempData["error"] = "Invalid or inactive Domain Assessment Agency.";
                    return RedirectToAction(nameof(BatchReassign), new { id });
                }
            }

            if (platformAgencyChanged)
            {
                if (!PlatformAssessmentAgencyId.HasValue)
                {
                    TempData["error"] = "Please select Platform Assessment Agency.";
                    return RedirectToAction(nameof(BatchReassign), new { id });
                }

                bool validAgency = await _context.AssessmentAgency.AnyAsync(x =>
                    x.Id == PlatformAssessmentAgencyId.Value && x.IsActive);

                if (!validAgency)
                {
                    TempData["error"] = "Invalid or inactive Platform Assessment Agency.";
                    return RedirectToAction(nameof(BatchReassign), new { id });
                }
            }

            // -----------------------------------------
            // MASTER TRAINER VALIDATION
            // -----------------------------------------

            if (domainTrainerChanged && DomainMasterTrainerId.HasValue)
            {
                bool validTrainer = await _context.TrainerRegistration.AnyAsync(x =>
                    x.Id == DomainMasterTrainerId.Value &&
                    x.RegistrantType == "MasterTrainer");

                if (!validTrainer)
                {
                    TempData["error"] = "Invalid Domain Master Trainer selected.";
                    return RedirectToAction(nameof(BatchReassign), new { id });
                }
            }

            if (platformTrainerChanged && PlatformMasterTrainerId.HasValue)
            {
                bool validTrainer = await _context.TrainerRegistration.AnyAsync(x =>
                    x.Id == PlatformMasterTrainerId.Value &&
                    x.RegistrantType == "MasterTrainer");

                if (!validTrainer)
                {
                    TempData["error"] = "Invalid Platform Master Trainer selected.";
                    return RedirectToAction(nameof(BatchReassign), new { id });
                }
            }

            // -----------------------------------------
            // START TRANSACTION
            // -----------------------------------------

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                var now = DateTime.Now;

                // -----------------------------------------
                // DOMAIN AGENCY UPDATE
                // -----------------------------------------

                if (domainAgencyChanged)
                {
                    batch.DomainAssessmentAgencyId = DomainAssessmentAgencyId;
                    batch.DomainAssignedBy = currentUserId;
                    batch.DomainAssignedDate = now;

                    batch.DomainResultUploaded = false;
                    batch.DomainResultUploadedDate = null;
                    batch.DomainResultFileName = null;
                    batch.DomainResultFilePath = null;
                }

                // -----------------------------------------
                // PLATFORM AGENCY UPDATE
                // -----------------------------------------

                if (platformAgencyChanged)
                {
                    batch.PlatformAssessmentAgencyId = PlatformAssessmentAgencyId;
                    batch.PlatformAssignedBy = currentUserId;
                    batch.PlatformAssignedDate = now;

                    batch.PlatformResultUploaded = false;
                    batch.PlatformResultUploadedDate = null;
                    batch.PlatformResultFileName = null;
                    batch.PlatformResultFilePath = null;
                }

                // -----------------------------------------
                // AGENCY REASSIGNMENT AUDIT
                // -----------------------------------------

                if (agencyChanged)
                {
                    batch.AgencyReassignDate = now;

                    batch.ResultUploaded =
                        batch.DomainResultUploaded &&
                        batch.PlatformResultUploaded;

                    if (!batch.ResultUploaded)
                    {
                        batch.ResultUploadedDate = null;
                        batch.ResultFileName = null;
                        batch.ResultFilePath = null;
                    }

                    // Reset trainer result notification tracking
                    var batchTrainers = await _context.BatchMasterTrainers
                        .Where(x => x.BatchId == id)
                        .ToListAsync();

                    foreach (var item in batchTrainers)
                    {
                        item.ResultUploaded = false;
                        item.ResultUploadedDate = null;
                        item.ResultEmailSent = false;
                        item.ResultEmailSentDate = null;
                    }
                }

                // -----------------------------------------
                // MASTER TRAINER UPDATE
                // -----------------------------------------

                if (domainTrainerChanged)
                {
                    batch.DomainMasterTrainerId = DomainMasterTrainerId;
                }

                if (platformTrainerChanged)
                {
                    batch.PlatformMasterTrainerId = PlatformMasterTrainerId;
                }

                if (trainerChanged)
                {
                    batch.MasterTrainerReassignDate = now;
                }

                // -----------------------------------------
                // COMMON DATE UPDATE
                // -----------------------------------------

                batch.DomainStartDate = DomainStartDate.Value.Date;
                batch.DomainEndDate = DomainEndDate.Value.Date;

                batch.PlatformStartDate = PlatformStartDate.Value.Date;
                batch.PlatformEndDate = PlatformEndDate.Value.Date;

                // -----------------------------------------
                // RESET APPROVAL
                // -----------------------------------------

                batch.AgencyApprovalStatus = "Pending";

                batch.VerticalHeadApprovedBy = null;
                batch.VerticalHeadApprovedDate = null;

                batch.AgencySent = false;
                batch.AgencySentDate = null;

                batch.EmailSent = false;

                // -----------------------------------------
                // AUDIT FIELDS
                // -----------------------------------------

                batch.UpdatedDate = now;
                batch.UpdatedBy = currentUserId;

                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                // -----------------------------------------
                // SUCCESS MESSAGE
                // -----------------------------------------

                var updatedItems = new List<string>();

                if (agencyChanged)
                    updatedItems.Add("Assessment Agency");

                if (trainerChanged)
                    updatedItems.Add("Master Trainer");

                if (anyDateChanged)
                    updatedItems.Add("Training Dates");

                TempData["msg"] =
                    string.Join(", ", updatedItems) +
                    " updated successfully. Batch sent for Vertical Head approval.";
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();

                _logger.LogError(
                    ex,
                    "Error while reassigning batch. BatchId: {BatchId}",
                    id);

                TempData["error"] =
                    "Something went wrong while updating batch reassignment.";
            }

            return RedirectToAction(nameof(BatchDetails), new { id });
        }
        [HttpGet]
        public async Task<IActionResult> AddMoreBatchTrainers(int id)
        {
            var batch = await _context.BatchMaster
                .AsNoTracking()
                .Include(x => x.JobRole)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (batch == null)
            {
                TempData["error"] = "Batch not found.";
                return RedirectToAction(nameof(BatchList));
            }

            // Get only approved trainers for this batch's Job Role
            // Exclude trainers already assigned to this batch
            var availableTrainers = await _context.TrainerRegistration
    .AsNoTracking()
    .Where(x =>
        x.JobRoleId == batch.JobRoleId &&
        x.RegistrantType == "Trainer" &&
        x.PaymentStatus == "Success" &&
        x.FinanceApproved == true &&
        !_context.BatchMasterTrainers.Any(bt =>
            bt.BatchId == id &&
            bt.TrainerRegistrationId == x.Id
        )
    )
    .OrderBy(x => x.CandidateName)
    .ToListAsync();

            ViewBag.BatchId = batch.Id;
            ViewBag.BatchCode = batch.BatchCode;
            ViewBag.JobRoleTitle = batch.JobRole?.JobRoleTitle;

            return View("AddMoreBatchTrainers", availableTrainers);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddMoreBatchTrainers(
    int batchId,
    List<int> SelectedTrainerIds)
        {
            // Get existing batch
            var batch = await _context.BatchMaster
                .FirstOrDefaultAsync(x => x.Id == batchId);

            if (batch == null)
            {
                TempData["error"] = "Batch not found.";
                return RedirectToAction(nameof(BatchList));
            }

            // Check selected trainers
            var trainerIds = SelectedTrainerIds?
                .Distinct()
                .ToList() ?? new List<int>();

            if (!trainerIds.Any())
            {
                TempData["error"] = "Please select at least one trainer.";
                return RedirectToAction(nameof(AddMoreBatchTrainers),
                    new { id = batchId });
            }

            // Get logged-in user
            var currentUser = await _userManager.GetUserAsync(User);

            if (currentUser == null)
            {
                TempData["error"] = "Logged-in user not found.";
                return RedirectToAction(nameof(BatchList));
            }

            var now = DateTime.Now;
            int addedCount = 0;

            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                foreach (var trainerId in trainerIds)
                {
                    // Validate trainer eligibility
                    var trainer = await _context.TrainerRegistration
                        .FirstOrDefaultAsync(x =>
                            x.Id == trainerId &&
                            x.JobRoleId == batch.JobRoleId &&
                            x.RegistrantType == "Trainer" &&
                            x.PaymentStatus == "Success" &&
                            x.FinanceApproved == true
                        );

                    // Skip invalid or ineligible trainer
                    if (trainer == null)
                    {
                        continue;
                    }

                    // Check whether trainer is already assigned to this batch
                    bool alreadyAssigned = await _context.BatchMasterTrainers
                        .AnyAsync(x =>
                            x.BatchId == batchId &&
                            x.TrainerRegistrationId == trainerId);

                    if (alreadyAssigned)
                    {
                        continue;
                    }

                    // Create mapping for existing batch
                    var batchTrainer = new BatchMasterTrainer
                    {
                        BatchId = batch.Id,
                        TrainerRegistrationId = trainer.Id,
                        CreatedDate = now,
                        ResultUploaded = false,
                        ResultUploadedDate = null,
                        ResultEmailSent = false,
                        ResultEmailSentDate = null
                    };

                    _context.BatchMasterTrainers.Add(batchTrainer);

                    addedCount++;
                }

                if (addedCount == 0)
                {
                    await transaction.RollbackAsync();

                    TempData["error"] =
                        "No new eligible trainers were added. Please check trainer selection.";

                    return RedirectToAction(nameof(AddMoreBatchTrainers),
                        new { id = batchId });
                }

                // Send batch back to Vertical Head approval
                batch.AgencyApprovalStatus = "Pending";
                batch.VerticalHeadApprovedBy = null;
                batch.VerticalHeadApprovedDate = null;

                // Agencies will receive the batch again after approval
                batch.AgencySent = false;
                batch.AgencySentDate = null;

                // Reset batch-level email status
                batch.EmailSent = false;

                batch.UpdatedBy = currentUser.Id;
                batch.UpdatedDate = now;

                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                TempData["msg"] =
                    $"{addedCount} trainer(s) added successfully. Batch sent for Vertical Head approval.";
            }
            catch (Exception)
            {
                await transaction.RollbackAsync();

                TempData["error"] =
                    "Something went wrong while adding trainers. Please try again.";
            }

            return RedirectToAction(nameof(BatchList));
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveTrainerRegistration(int id, string remarks)
        {
            var currentUser = await _userManager.GetUserAsync(User);

            if (currentUser == null)
                return Challenge();

            var employee = await _context.Employee
                .FirstOrDefaultAsync(x => x.ApplicationUserId == currentUser.Id);

            if (employee == null)
                return Forbid();

            var trainer = await _context.TrainerRegistration
                .FirstOrDefaultAsync(x => x.Id == id);

            if (trainer == null)
                return NotFound();


            if (!string.Equals(
                trainer.EmployeeApprovalStatus,
                "Pending",
                StringComparison.OrdinalIgnoreCase))
            {
                TempData["error"] = "This registration is not pending for approval.";
                return RedirectToAction(nameof(RegistrationList));
            }

            trainer.EmployeeApprovalStatus = "Approved";
            trainer.EmployeeRemarks = remarks?.Trim();
            trainer.EmployeeReviewedBy = employee.EmployeeId.ToString();
            trainer.EmployeeReviewedOn = DateTime.Now;

            await _context.SaveChangesAsync();

            TempData["msg"] = "Trainer registration approved successfully.";

            return RedirectToAction(nameof(RegistrationList));
        }



        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectTrainerRegistration(int id, string remarks)
        {
            var currentUser = await _userManager.GetUserAsync(User);

            if (currentUser == null)
                return Challenge();

            var employee = await _context.Employee
                .FirstOrDefaultAsync(x => x.ApplicationUserId == currentUser.Id);

            if (employee == null)
                return Forbid();

            var trainer = await _context.TrainerRegistration
                .FirstOrDefaultAsync(x => x.Id == id);

            if (trainer == null)
                return NotFound();

            if (!string.Equals(
                trainer.EmployeeApprovalStatus,
                "Pending",
                StringComparison.OrdinalIgnoreCase))
            {
                TempData["error"] = "This registration is not pending for review.";
                return RedirectToAction(nameof(RegistrationList));
            }

            if (string.IsNullOrWhiteSpace(remarks))
            {
                TempData["error"] = "Rejection remarks are mandatory.";
                return RedirectToAction(nameof(RegistrationList));
            }

            trainer.EmployeeApprovalStatus = "Rejected";
            trainer.EmployeeRemarks = remarks.Trim();
            trainer.EmployeeReviewedBy = employee.EmployeeId.ToString();
            trainer.EmployeeReviewedOn = DateTime.Now;

            await _context.SaveChangesAsync();

            // SEND REJECTION EMAIL TO TRAINER
            try
            {
                if (!string.IsNullOrWhiteSpace(trainer.Email))
                {
                    string templatePath = Path.Combine(
                        _environment.WebRootPath,
                        "EmailTemplates",
                        "TrainerRegistrationRejected.html"
                    );

                    string baseUrl = $"{Request.Scheme}://{Request.Host}";

                    var replacements = new Dictionary<string, string>
            {
                { "BaseUrl", baseUrl },
                { "Name", trainer.CandidateName ?? "Trainer" },
                { "RegistrationNo", trainer.RegistrationNo ?? "-" },
                { "Remarks", System.Net.WebUtility.HtmlEncode(trainer.EmployeeRemarks) }
            };

                    string result = await _emailService.SendEmailAsync(
                        trainer.Email,
                        "Trainer Registration Rejected - Action Required | TSSC",
                        templatePath,
                        replacements
                    );

                    if (result != "True")
                    {
                        _logger.LogError(
                            "Trainer rejection email failed for {Email}. Error: {Error}",
                            trainer.Email,
                            result
                        );
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Unable to send rejection email to trainer {Email}",
                    trainer.Email
                );
            }

            TempData["msg"] =
                "Trainer registration rejected. Trainer can edit and resubmit the form.";

            return RedirectToAction(nameof(RegistrationList));
        }


    }
}
