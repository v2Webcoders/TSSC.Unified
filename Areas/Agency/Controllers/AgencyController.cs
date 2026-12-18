using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using QUIZAPP.Models;
using QUIZAPP.Services;
using TSSC.Unified.Models;

namespace TSSC.Unified.Areas.Agency.Controllers
{
    [Area("Agency")]
    [Authorize]
    public class AgencyController :Controller
    {

        private readonly ILogger<AgencyController> _logger;
        private readonly AppdbContext _context;
        private readonly UserManager<AppUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IWebHostEnvironment _environment;
        private readonly EmailService _emailService;
        public AgencyController(
            ILogger<AgencyController> logger,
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
        public async Task<IActionResult> AssignedBatches()
        {
            var currentUserId = _userManager.GetUserId(User);

            var agency = await _context.AssessmentAgency
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.UserId == currentUserId &&
                    x.IsActive);

            if (agency == null)
            {
                TempData["error"] = "Assessment Agency not found.";
                return View(new List<BatchMaster>());
            }

            var batches = await _context.BatchMaster
                .AsNoTracking()
                .Include(x => x.JobRole)
                .Include(x => x.DomainAssessmentAgency)
                .Include(x => x.PlatformAssessmentAgency)
                .Include(x => x.DomainMasterTrainer)
                .Include(x => x.PlatformMasterTrainer)
                .Where(x =>
                    x.AgencyApprovalStatus == "Approved" &&
                    x.AgencySent &&
                    (x.DomainAssessmentAgencyId == agency.Id ||
                     x.PlatformAssessmentAgencyId == agency.Id))
                .OrderByDescending(x => x.Id)
                .ToListAsync();

            ViewBag.LoggedInAgencyId = agency.Id;

            return View(batches);
        }
        [HttpGet]
        public async Task<IActionResult> ViewBatch(int id)
        {
            var currentUserId = _userManager.GetUserId(User);

            var agency = await _context.AssessmentAgency
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.UserId == currentUserId &&
                    x.IsActive);

            if (agency == null)
            {
                TempData["error"] = "Assessment Agency not found.";
                return RedirectToAction(nameof(AssignedBatches));
            }

            var batch = await _context.BatchMaster
                .AsNoTracking()
                .Include(x => x.JobRole)
                .Include(x => x.DomainAssessmentAgency)
                .Include(x => x.PlatformAssessmentAgency)
                .Include(x => x.DomainMasterTrainer)
                .Include(x => x.PlatformMasterTrainer)
                .FirstOrDefaultAsync(x =>
                    x.Id == id &&
                    x.AgencyApprovalStatus == "Approved" &&
                    x.AgencySent &&
                    (x.DomainAssessmentAgencyId == agency.Id ||
                     x.PlatformAssessmentAgencyId == agency.Id));

            if (batch == null)
            {
                TempData["error"] = "Batch not found.";
                return RedirectToAction(nameof(AssignedBatches));
            }

            var trainers = await _context.BatchMasterTrainers
                .AsNoTracking()
                .Include(x => x.TrainerRegistration)
                .Where(x => x.BatchId == id)
                .OrderByDescending(x => x.Id)
                .ToListAsync();

            ViewBag.Batch = batch;
            ViewBag.LoggedInAgencyId = agency.Id;
            ViewBag.IsDomainAgency = batch.DomainAssessmentAgencyId == agency.Id;
            ViewBag.IsPlatformAgency = batch.PlatformAssessmentAgencyId == agency.Id;

            return View(trainers);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadResult(int batchId, IFormFile resultFile, string resultType)
        {
            var currentUserId = _userManager.GetUserId(User);

            var agency = await _context.AssessmentAgency
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.UserId == currentUserId &&
                    x.IsActive);

            if (agency == null)
            {
                TempData["error"] = "Assessment Agency not found.";
                return RedirectToAction(nameof(AssignedBatches));
            }

            resultType = resultType?.Trim();

            if (!string.Equals(resultType, "Domain", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(resultType, "Platform", StringComparison.OrdinalIgnoreCase))
            {
                TempData["error"] = "Invalid result type.";
                return RedirectToAction(nameof(AssignedBatches));
            }

            resultType = resultType.Equals("Domain", StringComparison.OrdinalIgnoreCase)
                ? "Domain"
                : "Platform";

            if (resultType != "Domain" && resultType != "Platform")
            {
                TempData["error"] = "Invalid result type.";
                return RedirectToAction(nameof(AssignedBatches));
            }

            var batch = await _context.BatchMaster
                .FirstOrDefaultAsync(x =>
                    x.Id == batchId &&
                    x.AgencyApprovalStatus == "Approved" &&
                    x.AgencySent &&
                    (
                        (resultType == "Domain" &&
                         x.DomainAssessmentAgencyId == agency.Id)
                        ||
                        (resultType == "Platform" &&
                         x.PlatformAssessmentAgencyId == agency.Id)
                    ));

            if (batch == null)
            {
                TempData["error"] = "Invalid or unauthorized batch.";
                return RedirectToAction(nameof(AssignedBatches));
            }

            // Check whether this agency has already uploaded its result
            if (resultType == "Domain" && batch.DomainResultUploaded)
            {
                TempData["error"] = "Domain result has already been uploaded.";
                return RedirectToAction(nameof(AssignedBatches));
            }

            if (resultType == "Platform" && batch.PlatformResultUploaded)
            {
                TempData["error"] = "Platform result has already been uploaded.";
                return RedirectToAction(nameof(AssignedBatches));
            }

            if (resultFile == null || resultFile.Length == 0)
            {
                TempData["error"] = "Please select an Excel result file.";
                return RedirectToAction(nameof(AssignedBatches));
            }

            const long maxFileSize = 10 * 1024 * 1024;

            if (resultFile.Length > maxFileSize)
            {
                TempData["error"] = "Result file size must not exceed 10 MB.";
                return RedirectToAction(nameof(AssignedBatches));
            }

            var extension = Path.GetExtension(resultFile.FileName)
                .ToLowerInvariant();

            if (extension != ".xlsx" && extension != ".xls")
            {
                TempData["error"] = "Only Excel files (.xlsx, .xls) are allowed.";
                return RedirectToAction(nameof(AssignedBatches));
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                var folderName = !string.IsNullOrWhiteSpace(batch.BatchCode)
                    ? batch.BatchCode
                    : $"Batch-{batch.Id}";

                foreach (var invalidChar in Path.GetInvalidFileNameChars())
                {
                    folderName = folderName.Replace(
                        invalidChar.ToString(), string.Empty);
                }

                // Separate folder for each assessment type
                var uploadFolder = Path.Combine(
                    _environment.WebRootPath,
                    "uploads",
                    "assessment-results",
                    folderName,
                    resultType);

                Directory.CreateDirectory(uploadFolder);

                var originalName =
                    Path.GetFileNameWithoutExtension(resultFile.FileName);

                foreach (var invalidChar in Path.GetInvalidFileNameChars())
                {
                    originalName = originalName.Replace(
                        invalidChar.ToString(), string.Empty);
                }

                if (string.IsNullOrWhiteSpace(originalName))
                {
                    originalName = "AssessmentResult";
                }

                var now = DateTime.Now;

                var fileName =
                    $"{originalName}_{now:yyyyMMddHHmmss}_{Guid.NewGuid():N}{extension}";

                var filePath = Path.Combine(uploadFolder, fileName);

                await using (var stream = new FileStream(
                    filePath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    await resultFile.CopyToAsync(stream);
                }

                var relativePath = Path.Combine(
                    "uploads",
                    "assessment-results",
                    folderName,
                    resultType,
                    fileName).Replace("\\", "/");

                // Save according to agency type
                if (resultType == "Domain")
                {
                    batch.DomainResultUploaded = true;
                    batch.DomainResultUploadedDate = now;
                    batch.DomainResultFileName = fileName;
                    batch.DomainResultFilePath = relativePath;
                }
                else
                {
                    batch.PlatformResultUploaded = true;
                    batch.PlatformResultUploadedDate = now;
                    batch.PlatformResultFileName = fileName;
                    batch.PlatformResultFilePath = relativePath;
                }

                batch.UpdatedDate = now;
                batch.UpdatedBy = currentUserId;

                // Overall result is complete only after both agencies upload
                bool bothResultsUploaded =
                    batch.DomainResultUploaded &&
                    batch.PlatformResultUploaded;

                batch.ResultUploaded = bothResultsUploaded;

                if (bothResultsUploaded)
                {
                    batch.ResultUploadedDate = now;

                    var batchTrainers = await _context.BatchMasterTrainers
                        .Include(x => x.TrainerRegistration)
                        .Where(x => x.BatchId == batchId)
                        .ToListAsync();

                    foreach (var batchTrainer in batchTrainers)
                    {
                        batchTrainer.ResultUploaded = true;
                        batchTrainer.ResultUploadedDate = now;
                    }

                    await _context.SaveChangesAsync();

                    // Send trainer result email only after both results are uploaded
                    foreach (var batchTrainer in batchTrainers)
                    {
                        var trainer = batchTrainer.TrainerRegistration;

                        if (trainer == null ||
                            string.IsNullOrWhiteSpace(trainer.Email) ||
                            batchTrainer.ResultEmailSent)
                        {
                            continue;
                        }

                        try
                        {
                            var templatePath = Path.Combine(
                                _environment.WebRootPath,
                                "EmailTemplates",
                                "TrainerResultDeclared.html");

                            if (!System.IO.File.Exists(templatePath))
                            {
                                _logger.LogError(
                                    "Result email template not found: {Path}",
                                    templatePath);
                                continue;
                            }

                            var baseUrl =
                                $"{Request.Scheme}://{Request.Host}";

                            var replacements = new Dictionary<string, string>
                            {
                                ["BaseUrl"] = baseUrl,
                                ["TrainerName"] = trainer.CandidateName ?? string.Empty,
                                ["RegistrationNo"] = trainer.RegistrationNo ?? string.Empty,
                                ["BatchCode"] = batch.BatchCode ?? string.Empty,
                                ["BatchName"] = batch.BatchName ?? string.Empty,
                                ["PortalUrl"] =
                                    $"{baseUrl}/Trainer/Trainer/ApplicationStatus"
                            };

                            var emailResult = await _emailService.SendEmailAsync(
                                trainer.Email.Trim(),
                                "Result Declared - Certificate Request - TSSC",
                                templatePath,
                                replacements);

                            if (string.Equals(
                                emailResult?.Trim(),
                                "True",
                                StringComparison.OrdinalIgnoreCase))
                            {
                                batchTrainer.ResultEmailSent = true;
                                batchTrainer.ResultEmailSentDate = DateTime.Now;
                            }
                            else
                            {
                                _logger.LogError(
                                    "Result email failed for TrainerId {TrainerId}. Response: {Response}",
                                    trainer.Id,
                                    emailResult);
                            }
                        }
                        catch (Exception emailEx)
                        {
                            _logger.LogError(
                                emailEx,
                                "Error sending result email to TrainerId {TrainerId}",
                                trainer.Id);
                        }
                    }

                    await _context.SaveChangesAsync();
                }
                else
                {
                    await _context.SaveChangesAsync();
                }

                await transaction.CommitAsync();

                TempData["msg"] = bothResultsUploaded
                    ? $"Both Domain and Platform results uploaded successfully for batch {batch.BatchCode}."
                    : $"{resultType} result uploaded successfully. Waiting for the other agency to upload its result.";
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();

                _logger.LogError(
                    ex,
                    "Error uploading {ResultType} result for BatchId {BatchId}",
                    resultType,
                    batchId);

                TempData["error"] = "Unable to upload result file.";
            }

            return RedirectToAction(nameof(AssignedBatches));
        }


        //COMMENTED BY LAXMI TO FIX ISSUE
        //[HttpGet]
        //public async Task<IActionResult> AssignedBatches()
        //{
        //    var currentUserId = _userManager.GetUserId(User);

        //    var employee = await _context.Employee
        //        .AsNoTracking()
        //        .FirstOrDefaultAsync(x => x.ApplicationUserId == currentUserId);

        //    if (employee == null)
        //    {
        //        TempData["error"] = "Employee record not found.";
        //        return RedirectToAction("Login", "Account");
        //    }

        //    var agency = await _context.AssessmentAgency
        //        .AsNoTracking()
        //        .FirstOrDefaultAsync(x =>
        //            x.UserId == employee.EmployeeId.ToString() &&
        //            x.IsActive);

        //    if (agency == null)
        //    {
        //        TempData["error"] = "Assessment Agency not found.";
        //        return View(new List<BatchMaster>());
        //    }

        //    var batches = await _context.BatchMaster
        //        .AsNoTracking()
        //        .Include(x => x.JobRole)
        //        .Include(x => x.DomainAssessmentAgency)
        //        .Include(x => x.PlatformAssessmentAgency)
        //        .Include(x => x.DomainMasterTrainer)
        //        .Include(x => x.PlatformMasterTrainer)
        //        .Where(x =>
        //            x.AgencyApprovalStatus == "Approved" &&
        //            x.AgencySent &&
        //            (x.DomainAssessmentAgencyId == agency.Id ||
        //             x.PlatformAssessmentAgencyId == agency.Id))
        //        .OrderByDescending(x => x.Id)
        //        .ToListAsync();

        //    ViewBag.LoggedInAgencyId = agency.Id;

        //    return View(batches);
        //}
        //[HttpGet]
        //public async Task<IActionResult> ViewBatch(int id)
        //{
        //    var currentUserId = _userManager.GetUserId(User);

        //    var employee = await _context.Employee
        //        .AsNoTracking()
        //        .FirstOrDefaultAsync(x => x.ApplicationUserId == currentUserId);

        //    if (employee == null)
        //    {
        //        TempData["error"] = "Employee record not found.";
        //        return RedirectToAction("Login", "Account");
        //    }

        //    var agency = await _context.AssessmentAgency
        //        .AsNoTracking()
        //        .FirstOrDefaultAsync(x =>
        //            x.UserId == employee.EmployeeId.ToString() &&
        //            x.IsActive);

        //    if (agency == null)
        //    {
        //        TempData["error"] = "Assessment Agency not found.";
        //        return RedirectToAction(nameof(AssignedBatches));
        //    }

        //    var batch = await _context.BatchMaster
        //        .AsNoTracking()
        //        .Include(x => x.JobRole)
        //        .Include(x => x.DomainAssessmentAgency)
        //        .Include(x => x.PlatformAssessmentAgency)
        //        .Include(x => x.DomainMasterTrainer)
        //        .Include(x => x.PlatformMasterTrainer)
        //        .FirstOrDefaultAsync(x =>
        //            x.Id == id &&
        //            x.AgencyApprovalStatus == "Approved" &&
        //            x.AgencySent &&
        //            (x.DomainAssessmentAgencyId == agency.Id ||
        //             x.PlatformAssessmentAgencyId == agency.Id));

        //    if (batch == null)
        //    {
        //        TempData["error"] = "Batch not found.";
        //        return RedirectToAction(nameof(AssignedBatches));
        //    }

        //    var trainers = await _context.BatchMasterTrainers
        //        .AsNoTracking()
        //        .Include(x => x.TrainerRegistration)
        //        .Where(x => x.BatchId == id)
        //        .OrderByDescending(x => x.Id)
        //        .ToListAsync();

        //    ViewBag.Batch = batch;
        //    ViewBag.LoggedInAgencyId = agency.Id;
        //    ViewBag.IsDomainAgency = batch.DomainAssessmentAgencyId == agency.Id;
        //    ViewBag.IsPlatformAgency = batch.PlatformAssessmentAgencyId == agency.Id;

        //    return View(trainers);
        //}

        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> UploadResult(int batchId,IFormFile resultFile,string resultType)
        //{
        //    var currentUserId = _userManager.GetUserId(User);

        //    var employee = await _context.Employee
        //        .AsNoTracking()
        //        .FirstOrDefaultAsync(x => x.ApplicationUserId == currentUserId);

        //    if (employee == null)
        //    {
        //        TempData["error"] = "Employee record not found.";
        //        return RedirectToAction(nameof(AssignedBatches));
        //    }

        //    var agency = await _context.AssessmentAgency
        //        .AsNoTracking()
        //        .FirstOrDefaultAsync(x =>
        //            x.UserId == employee.EmployeeId.ToString() &&
        //            x.IsActive);

        //    if (agency == null)
        //    {
        //        TempData["error"] = "Assessment Agency not found.";
        //        return RedirectToAction(nameof(AssignedBatches));
        //    }

        //    resultType = resultType?.Trim();

        //    if (resultType != "Domain" && resultType != "Platform")
        //    {
        //        TempData["error"] = "Invalid result type.";
        //        return RedirectToAction(nameof(AssignedBatches));
        //    }

        //    var batch = await _context.BatchMaster
        //        .FirstOrDefaultAsync(x =>
        //            x.Id == batchId &&
        //            x.AgencyApprovalStatus == "Approved" &&
        //            x.AgencySent &&
        //            (
        //                (resultType == "Domain" &&
        //                 x.DomainAssessmentAgencyId == agency.Id)
        //                ||
        //                (resultType == "Platform" &&
        //                 x.PlatformAssessmentAgencyId == agency.Id)
        //            ));

        //    if (batch == null)
        //    {
        //        TempData["error"] = "Invalid or unauthorized batch.";
        //        return RedirectToAction(nameof(AssignedBatches));
        //    }

        //    // Check whether this agency has already uploaded its result
        //    if (resultType == "Domain" && batch.DomainResultUploaded)
        //    {
        //        TempData["error"] = "Domain result has already been uploaded.";
        //        return RedirectToAction(nameof(AssignedBatches));
        //    }

        //    if (resultType == "Platform" && batch.PlatformResultUploaded)
        //    {
        //        TempData["error"] = "Platform result has already been uploaded.";
        //        return RedirectToAction(nameof(AssignedBatches));
        //    }

        //    if (resultFile == null || resultFile.Length == 0)
        //    {
        //        TempData["error"] = "Please select an Excel result file.";
        //        return RedirectToAction(nameof(AssignedBatches));
        //    }

        //    const long maxFileSize = 10 * 1024 * 1024;

        //    if (resultFile.Length > maxFileSize)
        //    {
        //        TempData["error"] = "Result file size must not exceed 10 MB.";
        //        return RedirectToAction(nameof(AssignedBatches));
        //    }

        //    var extension = Path.GetExtension(resultFile.FileName)
        //        .ToLowerInvariant();

        //    if (extension != ".xlsx" && extension != ".xls")
        //    {
        //        TempData["error"] = "Only Excel files (.xlsx, .xls) are allowed.";
        //        return RedirectToAction(nameof(AssignedBatches));
        //    }

        //    await using var transaction =
        //        await _context.Database.BeginTransactionAsync();

        //    try
        //    {
        //        var folderName = !string.IsNullOrWhiteSpace(batch.BatchCode)
        //            ? batch.BatchCode
        //            : $"Batch-{batch.Id}";

        //        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        //        {
        //            folderName = folderName.Replace(
        //                invalidChar.ToString(), string.Empty);
        //        }

        //        // Separate folder for each assessment type
        //        var uploadFolder = Path.Combine(
        //            _environment.WebRootPath,
        //            "uploads",
        //            "assessment-results",
        //            folderName,
        //            resultType);

        //        Directory.CreateDirectory(uploadFolder);

        //        var originalName =
        //            Path.GetFileNameWithoutExtension(resultFile.FileName);

        //        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        //        {
        //            originalName = originalName.Replace(
        //                invalidChar.ToString(), string.Empty);
        //        }

        //        if (string.IsNullOrWhiteSpace(originalName))
        //        {
        //            originalName = "AssessmentResult";
        //        }

        //        var now = DateTime.Now;

        //        var fileName =
        //            $"{originalName}_{now:yyyyMMddHHmmss}_{Guid.NewGuid():N}{extension}";

        //        var filePath = Path.Combine(uploadFolder, fileName);

        //        await using (var stream = new FileStream(
        //            filePath,
        //            FileMode.CreateNew,
        //            FileAccess.Write,
        //            FileShare.None))
        //        {
        //            await resultFile.CopyToAsync(stream);
        //        }

        //        var relativePath = Path.Combine(
        //            "uploads",
        //            "assessment-results",
        //            folderName,
        //            resultType,
        //            fileName).Replace("\\", "/");

        //        // Save according to agency type
        //        if (resultType == "Domain")
        //        {
        //            batch.DomainResultUploaded = true;
        //            batch.DomainResultUploadedDate = now;
        //            batch.DomainResultFileName = fileName;
        //            batch.DomainResultFilePath = relativePath;
        //        }
        //        else
        //        {
        //            batch.PlatformResultUploaded = true;
        //            batch.PlatformResultUploadedDate = now;
        //            batch.PlatformResultFileName = fileName;
        //            batch.PlatformResultFilePath = relativePath;
        //        }

        //        batch.UpdatedDate = now;
        //        batch.UpdatedBy = currentUserId;

        //        // Overall result is complete only after both agencies upload
        //        bool bothResultsUploaded =
        //            batch.DomainResultUploaded &&
        //            batch.PlatformResultUploaded;

        //        batch.ResultUploaded = bothResultsUploaded;

        //        if (bothResultsUploaded)
        //        {
        //            batch.ResultUploadedDate = now;

        //            var batchTrainers = await _context.BatchMasterTrainers
        //                .Include(x => x.TrainerRegistration)
        //                .Where(x => x.BatchId == batchId)
        //                .ToListAsync();

        //            foreach (var batchTrainer in batchTrainers)
        //            {
        //                batchTrainer.ResultUploaded = true;
        //                batchTrainer.ResultUploadedDate = now;
        //            }

        //            await _context.SaveChangesAsync();

        //            // Send trainer result email only after both results are uploaded
        //            foreach (var batchTrainer in batchTrainers)
        //            {
        //                var trainer = batchTrainer.TrainerRegistration;

        //                if (trainer == null ||
        //                    string.IsNullOrWhiteSpace(trainer.Email) ||
        //                    batchTrainer.ResultEmailSent)
        //                {
        //                    continue;
        //                }

        //                try
        //                {
        //                    var templatePath = Path.Combine(
        //                        _environment.WebRootPath,
        //                        "EmailTemplates",
        //                        "TrainerResultDeclared.html");

        //                    if (!System.IO.File.Exists(templatePath))
        //                    {
        //                        _logger.LogError(
        //                            "Result email template not found: {Path}",
        //                            templatePath);
        //                        continue;
        //                    }

        //                    var baseUrl =
        //                        $"{Request.Scheme}://{Request.Host}";

        //                    var replacements = new Dictionary<string, string>
        //                    {
        //                        ["BaseUrl"] = baseUrl,
        //                        ["TrainerName"] = trainer.CandidateName ?? string.Empty,
        //                        ["RegistrationNo"] = trainer.RegistrationNo ?? string.Empty,
        //                        ["BatchCode"] = batch.BatchCode ?? string.Empty,
        //                        ["BatchName"] = batch.BatchName ?? string.Empty,
        //                        ["PortalUrl"] =
        //                            $"{baseUrl}/Trainer/Trainer/ApplicationStatus"
        //                    };

        //                    var emailResult = await _emailService.SendEmailAsync(
        //                        trainer.Email.Trim(),
        //                        "Result Declared - Certificate Request - TSSC",
        //                        templatePath,
        //                        replacements);

        //                    if (string.Equals(
        //                        emailResult?.Trim(),
        //                        "True",
        //                        StringComparison.OrdinalIgnoreCase))
        //                    {
        //                        batchTrainer.ResultEmailSent = true;
        //                        batchTrainer.ResultEmailSentDate = DateTime.Now;
        //                    }
        //                    else
        //                    {
        //                        _logger.LogError(
        //                            "Result email failed for TrainerId {TrainerId}. Response: {Response}",
        //                            trainer.Id,
        //                            emailResult);
        //                    }
        //                }
        //                catch (Exception emailEx)
        //                {
        //                    _logger.LogError(
        //                        emailEx,
        //                        "Error sending result email to TrainerId {TrainerId}",
        //                        trainer.Id);
        //                }
        //            }

        //            await _context.SaveChangesAsync();
        //        }
        //        else
        //        {
        //            await _context.SaveChangesAsync();
        //        }

        //        await transaction.CommitAsync();

        //        TempData["msg"] = bothResultsUploaded
        //            ? $"Both Domain and Platform results uploaded successfully for batch {batch.BatchCode}."
        //            : $"{resultType} result uploaded successfully. Waiting for the other agency to upload its result.";
        //    }
        //    catch (Exception ex)
        //    {
        //        await transaction.RollbackAsync();

        //        _logger.LogError(
        //            ex,
        //            "Error uploading {ResultType} result for BatchId {BatchId}",
        //            resultType,
        //            batchId);

        //        TempData["error"] = "Unable to upload result file.";
        //    }

        //    return RedirectToAction(nameof(AssignedBatches));
        //}

    }
}
