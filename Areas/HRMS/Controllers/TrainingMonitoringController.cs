using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using QUIZAPP.Models;
using QUIZAPP.Services;
using TSSC.Unified.Models;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.HRMS.Controllers
{
    [Area("HRMS")]
    [Authorize(Roles = "MonitoringTeam")]
    public class TrainingMonitoringController : Controller
    {
        private readonly AppdbContext _context;
        private readonly EmailService _emailService;
        private readonly UserManager<AppUser> _userManager;
        private readonly IWebHostEnvironment _environment;
        private readonly IConfiguration _configuration;

        public TrainingMonitoringController(
            AppdbContext context,
            EmailService emailService,
            UserManager<AppUser> userManager,
            IWebHostEnvironment environment, IConfiguration configuration)
        {
            _context = context;
            _emailService = emailService;
            _userManager = userManager;
            _environment = environment;
            _configuration = configuration;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "MonitoringTeam")]
        public async Task<IActionResult> ApproveBatch(int batchId)
        {
            var userId = _userManager.GetUserId(User);

            if (string.IsNullOrEmpty(userId))
                return Forbid();

            var batch = await _context.Batches
                .FirstOrDefaultAsync(b => b.Id == batchId);

            if (batch == null)
                return NotFound();

            if (!string.Equals(
                batch.Status?.Trim(),
                "Pending",
                StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Only pending batches can be approved.";
                return RedirectToAction(nameof(Index));
            }

            // Candidate enrollment email template.
            var candidateTemplatePath = Path.Combine(
                _environment.WebRootPath,
                "EmailTemplates",
                "CandidateBatchEnroll.html");

            // TP approval email template.
            var tpTemplatePath = Path.Combine(
                _environment.WebRootPath,
                "EmailTemplates",
                "TPBatchApproved.html");

            if (!System.IO.File.Exists(candidateTemplatePath))
            {
                TempData["Error"] =
                    "The candidate email template could not be found.";

                return RedirectToAction(nameof(Index));
            }

            if (!System.IO.File.Exists(tpTemplatePath))
            {
                TempData["Error"] =
                    "The TP approval email template could not be found.";

                return RedirectToAction(nameof(Index));
            }

            var enrollments = await _context.BatchCandidates
                .Include(bc => bc.Candidate)
                .Where(bc => bc.BatchRecordId == batch.Id)
                .ToListAsync();

            var candidateEmails = new List<(
                string Email,
                Dictionary<string, string> Replacements)>();

            string? tpEmail = null;
            Dictionary<string, string>? tpReplacements = null;

            try
            {
                foreach (var enrollment in enrollments)
                {
                    var candidate = enrollment.Candidate;

                    if (candidate == null)
                        continue;

                    var email = candidate.Email?
                        .Trim()
                        .ToLowerInvariant();

                    if (string.IsNullOrWhiteSpace(email))
                    {
                        throw new InvalidOperationException(
                            $"Candidate '{candidate.CandidateName}' has no email address.");
                    }

                    AppUser? appUser = null;
                    var isNewUser = false;
                    var temporaryPassword = string.Empty;

                    // Resolve an already-linked Identity account.
                    if (!string.IsNullOrWhiteSpace(candidate.ApplicationUserId))
                    {
                        appUser = await _userManager.FindByIdAsync(
                            candidate.ApplicationUserId);

                        if (appUser == null)
                        {
                            throw new InvalidOperationException(
                                $"The linked login account for {email} was not found.");
                        }

                        if (!string.Equals(
                            appUser.Email,
                            email,
                            StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidOperationException(
                                $"The email for {candidate.CandidateName} does not match the linked account.");
                        }
                    }
                    else
                    {
                        // Reuse an existing account if the email already exists.
                        appUser = await _userManager.FindByEmailAsync(email);
                    }

                    // Create a login only if no account exists.
                    if (appUser == null)
                    {
                        temporaryPassword = GenerateTemporaryPassword();

                        appUser = new AppUser
                        {
                            Name=candidate.CandidateName,
                            UserName = email,
                            Email = email,
                            EmailConfirmed = false,
                            Password=temporaryPassword
                        };

                        var createResult = await _userManager.CreateAsync(
                            appUser,
                            temporaryPassword);

                        if (!createResult.Succeeded)
                        {
                            throw new InvalidOperationException(
                                $"Could not create login for {email}: " +
                                string.Join(", ",
                                    createResult.Errors.Select(e => e.Description)));
                        }

                        isNewUser = true;
                    }

                    // Ensure Candidate role is assigned.
                    if (!await _userManager.IsInRoleAsync(appUser, "Candidate"))
                    {
                        var roleResult = await _userManager.AddToRoleAsync(
                            appUser,
                            "Candidate");

                        if (!roleResult.Succeeded)
                        {
                            throw new InvalidOperationException(
                                $"Could not assign Candidate role to {email}: " +
                                string.Join(", ",
                                    roleResult.Errors.Select(e => e.Description)));
                        }
                    }

                    // Link the candidate profile to the login account.
                    candidate.ApplicationUserId = appUser.Id;
                    enrollment.Status = "Enrolled";

                    var replacements = new Dictionary<string, string>
                    {
                        ["Name"] = candidate.CandidateName ?? "Candidate",
                        ["UserName"] = email,
                        ["Password"] = isNewUser
                            ? temporaryPassword
                            : "Use your existing password",
                        ["BaseUrl"] = _configuration["AbsPath"]
                            ?? "https://erp.tsscindia.com/",
                        ["BatchId"] = batch.BatchId,
                        ["StartDate"] = batch.StartDate.ToString("dd MMM yyyy"),
                        ["EndDate"] = batch.EndDate.ToString("dd MMM yyyy")
                    };

                    candidateEmails.Add((email, replacements));
                }

                // Approve the batch.
                batch.Status = "Approved";
                batch.ApprovedByUserId = userId;
                batch.ApprovedOn = DateTime.UtcNow;
                batch.ApprovalRemarks = null;

                await _context.SaveChangesAsync();

                // Resolve the TP's registered email address.
                var tpRegistration = await _context.TPRegistrations
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == batch.TPId);

                if (tpRegistration != null &&
                    !string.IsNullOrWhiteSpace(tpRegistration.ApplicationUserId))
                {
                    var tpUser = await _userManager.FindByIdAsync(
                        tpRegistration.ApplicationUserId);

                    if (!string.IsNullOrWhiteSpace(tpUser?.Email))
                    {
                        tpEmail = tpUser.Email;

                        tpReplacements = new Dictionary<string, string>
                        {
                            ["Name"] = tpUser.UserName ?? "Training Partner",
                            ["BatchId"] = batch.BatchId,
                            ["Status"] = "Approved",
                            ["StartDate"] = batch.StartDate.ToString("dd MMM yyyy"),
                            ["EndDate"] = batch.EndDate.ToString("dd MMM yyyy"),
                            ["BaseUrl"] = _configuration["AbsPath"]
                                ?? "https://erp.tsscindia.com/"
                        };
                    }
                }
            }
            catch (Exception ex)
            {
                // Replace with _logger.LogError(ex, ...) in production.
                TempData["Error"] =
                    $"Batch approval processing failed: {ex.Message}";

                return RedirectToAction(nameof(Index));
            }

            // Send TP approval notification.
            var tpEmailSent = false;

            if (!string.IsNullOrWhiteSpace(tpEmail) &&
                tpReplacements != null)
            {
                try
                {
                    await _emailService.SendEmailAsync(
                        tpEmail,
                        "Batch Approval Notification",
                        tpTemplatePath,
                        tpReplacements);

                    tpEmailSent = true;
                }
                catch (Exception)
                {
                    // Log the email failure. The batch remains approved.
                }
            }

            // Send candidate enrollment notifications.
            var sentCount = 0;
            var failedCount = 0;

            foreach (var item in candidateEmails)
            {
                try
                {
                    await _emailService.SendEmailAsync(
                        item.Email,
                        $"TSSC Batch Details - {batch.BatchId}",
                        candidateTemplatePath,
                        item.Replacements);

                    sentCount++;
                }
                catch (Exception)
                {
                    failedCount++;
                    // Log the email failure.
                }
            }

            var tpMessage = tpEmailSent
                ? "TP notification sent."
                : "TP notification could not be sent.";

            TempData["Success"] =
                $"Batch approved successfully. {tpMessage} " +
                $"{sentCount} candidate email(s) sent; " +
                $"{failedCount} failed.";

           return  RedirectToAction("BatchList", "BatchMonitoring");
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "MonitoringTeam")]
        public async Task<IActionResult> RejectBatch(int batchId, string? remarks)
        {
            var userId = _userManager.GetUserId(User);

            if (string.IsNullOrEmpty(userId))
                return Forbid();

            if (string.IsNullOrWhiteSpace(remarks))
            {
                TempData["Error"] = "Rejection remarks are required.";
                return RedirectToAction(nameof(Index));
            }

            remarks = remarks.Trim();

            if (remarks.Length > 1000)
            {
                TempData["Error"] = "Rejection remarks cannot exceed 1000 characters.";
                return RedirectToAction(nameof(Index));
            }

            var batch = await _context.Batches.FindAsync(batchId);

            if (batch == null)
                return NotFound();

            if (!string.Equals(
                batch.Status?.Trim(),
                "Pending",
                StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Only pending batches can be rejected.";
                return RedirectToAction("BatchList", "BatchMonitoring");
            }

            batch.Status = "Rejected";
            batch.ApprovedByUserId = userId;
            batch.ApprovedOn = DateTime.UtcNow;
            batch.ApprovalRemarks = remarks;

            await _context.SaveChangesAsync();

            TempData["Success"] = "Batch rejected successfully.";

            return RedirectToAction("BatchList", "BatchMonitoring");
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
        public async Task<IActionResult> Details(int id)
        {
            var batch = await _context.Batches
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id);

            if (batch == null)
                return NotFound();

            var model = new BatchDetailsVM
            {
                Id = batch.Id,
                BatchId = batch.BatchId,

                // Batch information
                TemplateType = batch.TemplateType,
                ApprovedOn = batch.ApprovedOn,
                ApprovalRemarks = batch.ApprovalRemarks,

                SchemeId = batch.SchemeId ?? 0,
                ProjectId = batch.ProjectId ?? 0,
                TrainingCenterId = batch.TrainingCenterId ?? 0,
                JobRoleId = batch.JobRoleId ?? 0,
                TrainerRegistrationId = batch.TrainerRegistrationId ?? 0,

                StartDate = batch.StartDate,
                EndDate = batch.EndDate,
                Status = batch.Status,
                CreatedOn = batch.CreatedOn,

                // Related information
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
                    .CountAsync(x => x.BatchRecordId == batch.Id),

                // Latest monitoring information
                MonitoringId = await _context.BatchMonitorings
                    .Where(m => m.BatchId == batch.Id)
                    .OrderByDescending(m => m.CreatedOn)
                    .ThenByDescending(m => m.Id)
                    .Select(m => (int?)m.Id)
                    .FirstOrDefaultAsync(),

                MonitoringDateTime = await _context.BatchMonitorings
                    .Where(m => m.BatchId == batch.Id)
                    .OrderByDescending(m => m.CreatedOn)
                    .ThenByDescending(m => m.Id)
                    .Select(m => (DateTime?)m.MonitoringDateTime)
                    .FirstOrDefaultAsync(),

                MonitoringStatus = await _context.BatchMonitorings
                    .Where(m => m.BatchId == batch.Id)
                    .OrderByDescending(m => m.CreatedOn)
                    .ThenByDescending(m => m.Id)
                    .Select(m => m.Status)
                    .FirstOrDefaultAsync()
            };

            // Candidate and enrollment details
            model.Candidates = await _context.BatchCandidates
                .AsNoTracking()
                .Where(x => x.BatchRecordId == batch.Id)
                .OrderBy(x => x.SourceCandidateId)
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
                    Remarks = x.Remarks
                })
                .ToListAsync();

            // Recent upload history
            model.UploadHistory = await _context.BatchUploadLogs
                .AsNoTracking()
                .Where(l => l.BatchRecordId == batch.Id)
                .OrderByDescending(l => l.UploadedOn)
                .Take(10)
                .ToListAsync();
            if (batch.TemplateType is "CSR" or "Paid")
                model.AttendanceUploads = await _context.BatchAttendanceUploads.AsNoTracking()
                    .Where(u => u.BatchRecordId == batch.Id)
                    .OrderByDescending(u => u.UploadedOn).Take(10).ToListAsync();
            return View(model);
        }
        
        [HttpGet]
        public async Task<IActionResult> DownloadAttendanceFile(int id)
        {
            var upload = await _context.BatchAttendanceUploads.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
            if (upload == null) return NotFound();

            var full = AttendanceFiles.Resolve(_environment, upload.FilePath);
            if (full == null) return NotFound();
            return PhysicalFile(full, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", upload.FileName);
        }

    }
}