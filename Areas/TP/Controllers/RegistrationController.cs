using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using QUIZAPP.Models;
using QUIZAPP;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;
using TSSC.Unified.Models;
using System.Security.Cryptography;
using QUIZAPP.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using iText.IO.Font.Constants;
using iText.IO.Image;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.Kernel.Pdf;
using ClosedXML.Excel;
using iText.Barcodes;
using iText.Layout.Element;
using System.Globalization;
using Microsoft.AspNetCore.Mvc.Rendering;
using System.Text;
using iText.IO.Font;

namespace TSSC.Unified.Areas.TP.Controllers
{
    [Area("TP")]
    public class RegistrationController : Controller
    {
        private bool IsAjax =>
           Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        private readonly AppdbContext _context;
        private readonly IWebHostEnvironment _environment;
        private readonly UserManager<AppUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly EmailService _emailService;
        private readonly ILogger<RegistrationController> _logger;
        private readonly IConfiguration _configuration;
        private readonly ITPNotifier _tpNotifier;
        public RegistrationController(
        AppdbContext context,
        IWebHostEnvironment environment,
        UserManager<AppUser> userManager,
        RoleManager<IdentityRole> roleManager, EmailService emailService, ILogger<RegistrationController> logger, IConfiguration configuration, ITPNotifier tpNotifier)
        {
            _context = context;
            _environment = environment;
            _userManager = userManager;
            _roleManager = roleManager;
            _emailService = emailService;
            _logger = logger;
            _configuration = configuration;
            _tpNotifier = tpNotifier;
        }
        [HttpGet]
        public async Task<IActionResult> Create(string? membershipType, int? planId)
        {
            var allowedTypes = new[]
            {
        "Associate Member",
        "Industry Member",
        "Platinum Industry Member",
        "Academia Member"
    };

            if (string.IsNullOrWhiteSpace(membershipType) ||
                !allowedTypes.Contains(membershipType))
            {
                return BadRequest("Invalid membership type.");
            }

            var category = CategoryFromType(membershipType);   // Associate / Industry / Academia
            await LoadPlans(category!);                        // sets ViewBag.Plans

            var model = new TPRegistrationVM
            {
                MembershipType = membershipType,
                MembershipFeePlanId = planId                   // only used if an old link passes planId
            };
            await LoadRouteDataAsync();
            LoadFinancialYears();

            return View(model);
        }
        private static string? CategoryFromType(string? membershipType) => membershipType switch
        {
            "Associate Member" => "Associate",
            "Industry Member" or "Platinum Industry Member" => "Industry",
            "Academia Member" => "Academia",
            _ => null
        };

        private async Task LoadPlans(string category)
        {
            ViewBag.Plans = await _context.MembershipFeePlans
                .Where(p => p.IsActive && p.Category == category)
                .OrderBy(p => p.DisplayOrder)
                .ToListAsync();
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestFormLimits(MultipartBodyLengthLimit = 104857600)]
        public async Task<IActionResult> Create(TPRegistrationVM model)
        {
            var rawDate = Request.Form[nameof(model.DateOfIncorporation)].ToString();

            if (!DateTime.TryParseExact(
                    rawDate,
                    "dd/MM/yyyy",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var incorporationDate))
            {
                ModelState.AddModelError(
                    nameof(model.DateOfIncorporation),
                    "Enter a valid date in DD/MM/YYYY format.");
            }
            else
            {
                model.DateOfIncorporation = incorporationDate;
            }

            // Plan list for the view, loaded once so every error return below has it
            var category = CategoryFromType(model.MembershipType);
            if (category != null) await LoadPlans(category);

            // Never trust the fee from the form. Read the plan from the database.
            var plan = category == null ? null : await _context.MembershipFeePlans
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == model.MembershipFeePlanId
                                       && p.IsActive
                                       && p.Category == category);

            if (plan == null)
            {
                ModelState.Remove(nameof(model.MembershipFeePlanId));   // avoids a duplicate message
                ModelState.AddModelError(nameof(model.MembershipFeePlanId), "Select a membership plan.");
            }

            //Added for Registration Type Flow Version 3
            string? ownerId = _configuration["Affiliation:DefaultOwnerUserId"]; ;
            if (model.RegistrationRoute == "Referral")
            {
                var ok = !string.IsNullOrEmpty(model.ReferredRegionalUserId) &&
                    await _context.Employee.AnyAsync(e => e.ApplicationUserId == model.ReferredRegionalUserId && e.Region != null);
                if (!ok) ModelState.AddModelError(nameof(model.ReferredRegionalUserId), "Select a Regional Head.");
            }
            else if (model.RegistrationRoute == "Independent")
            {
               
                if (string.IsNullOrEmpty(ownerId))
                    ModelState.AddModelError("", "Independent registration is not available right now.");
                model.ReferredRegionalUserId = null;   // ignore anything posted
            }
            else
            {
                ModelState.AddModelError(nameof(model.RegistrationRoute), "Select a valid registration type.");
            }
            if (!ModelState.IsValid)
                return await InvalidResult(model);

            const long maxPdfSize = 2 * 1024 * 1024; // 2 MB

            var uploadedFiles = new (IFormFile? File, string FieldName, string Label)[]
{
    (model.FinancialDocumentFY1,    nameof(model.FinancialDocumentFY1),    "Financial Document FY1"),
    (model.FinancialDocumentFY2,    nameof(model.FinancialDocumentFY2),    "Financial Document FY2"),
    (model.FinancialDocumentFY3,    nameof(model.FinancialDocumentFY3),    "Financial Document FY3"),
    (model.RegistrationCertificate, nameof(model.RegistrationCertificate), "Registration Certificate"),
    (model.PANCardCopy,             nameof(model.PANCardCopy),             "PAN Card Copy"),
    (model.GSTCertificate,          nameof(model.GSTCertificate),          "GST Certificate"),
    (model.AddressProof,            nameof(model.AddressProof),            "Address Proof"),
    (model.CancelledCheque,         nameof(model.CancelledCheque),         "Cancelled Cheque"),
    (model.UndertakingDocument,     nameof(model.UndertakingDocument),     "Undertaking"),
    (model.AuthorizedPersonIdProof, nameof(model.AuthorizedPersonIdProof), "Authorized Person ID Proof")
};

            foreach (var (file, fieldName, label) in uploadedFiles)
            {
                if (file == null || file.Length == 0)
                    continue;

                var extension = Path.GetExtension(file.FileName);

                var allowed = fieldName is nameof(model.CancelledCheque)
                                        or nameof(model.AuthorizedPersonIdProof)
                    ? new[] { ".pdf", ".jpg", ".jpeg", ".png" }
                    : new[] { ".pdf" };

                if (!allowed.Contains(extension, StringComparer.OrdinalIgnoreCase))
                {
                    ModelState.AddModelError(fieldName, $"{label}: file type not allowed.");
                    continue;
                }

                if (!await HasValidSignatureAsync(file, extension))
                {
                    ModelState.AddModelError(fieldName, $"{label}: file content does not match its type.");
                    continue;
                }

                if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase) &&
                    file.Length > maxPdfSize)
                {
                    ModelState.AddModelError(fieldName, $"{label} PDF must not exceed 2 MB.");
                }
            }

            if (!ModelState.IsValid)
                return await InvalidResult(model);

            if (!await _roleManager.RoleExistsAsync("TrainingPartner"))
            {
                ModelState.AddModelError("", "TrainingPartner role is not configured.");
                return await InvalidResult(model);
            }

            var existingUser = await _userManager.FindByEmailAsync(model.Email);
            if (existingUser != null)
            {
                ModelState.AddModelError(nameof(model.Email),
                    "An account already exists with this email address.");
                return await InvalidResult(model);
            }

            TPRegistration? application = null;

            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                var firstStage = await _context.TPWorkflowApprovers
    .Where(x => x.IsActive)
    .OrderBy(x => x.SequenceNo)
    .Select(x => x.StageCode)
    .FirstAsync();
                application = new TPRegistration
                {
                    MembershipType = plan!.PlanName == "Platinum Industry"
                    ? "Platinum Industry Member"
                    : category + " Member",
                    MembershipFeePlanId = plan.Id,
                    MembershipFee = plan.Fee,
                    MembershipDurationYears = plan.DurationYears,
                    OrganizationName = model.OrganizationName,
                    OrganizationType = model.OrganizationType,
                    RegistrationNumber = model.RegistrationNumber,
                    DateOfIncorporation = model.DateOfIncorporation,
                    PANNumber = model.PANNumber.ToUpperInvariant(),

                    IsGSTAvailable = model.IsGSTAvailable,
                    GSTNumber = model.IsGSTAvailable
                        ? model.GSTNumber?.Trim().ToUpperInvariant()
                        : null,

                    SectorExperience = model.SectorExperience,
                    YearsOfExperience = model.YearsOfExperience,
                    PreviousProjects = model.PreviousProjects,
                    TrainingCentersCount = model.TrainingCentersCount,
                    TrainersAvailableCount = model.TrainersAvailableCount,

                    RegisteredOfficeAddress = model.RegisteredOfficeAddress,
                    State = model.State,
                    District = model.District,
                    City = model.City,
                    PinCode = model.PinCode,
                    Email = model.Email,
                    MobileNumber = model.MobileNumber,
                    AlternateContactPerson = model.AlternateContactPerson,

                    //AnnualTurnoverLast3Years = model.AnnualTurnoverLast3Years,
                    AnnualTurnoverFY1 = model.AnnualTurnoverFY1,
                    AnnualTurnoverYear1 = model.AnnualTurnoverYear1,

                    AnnualTurnoverFY2 = model.AnnualTurnoverFY2,
                    AnnualTurnoverYear2 = model.AnnualTurnoverYear2,

                    AnnualTurnoverFY3 = model.AnnualTurnoverFY3,
                    AnnualTurnoverYear3 = model.AnnualTurnoverYear3,
                    BankAccountNumber = model.BankAccountNumber,
                    IFSCCode = model.IFSCCode,
                    BankName = model.BankName,

                    AuthorizedSignatoryName = model.AuthorizedSignatoryName,
                    Designation = model.Designation,
                    AuthorizedPersonEmail = model.AuthorizedPersonEmail,
                    AuthorizedPersonMobile = model.AuthorizedPersonMobile,

                    DeclarationAccepted = model.DeclarationAccepted,

                    Status = "Submitted",
                    OverallApprovalStatus = "In_Progress",
                    //CurrentStage = firstStage,
                    OwnerEmail = string.IsNullOrWhiteSpace(model.OwnerEmail) ? null : model.OwnerEmail.Trim(),
                    OwnerContactNumber = string.IsNullOrWhiteSpace(model.OwnerContactNumber) ? null : model.OwnerContactNumber.Trim(),

                    CreatedOn = DateTime.UtcNow,

                    RegistrationRoute = model.RegistrationRoute,
                    ReferredRegionalUserId = model.RegistrationRoute == "Referral" ? model.ReferredRegionalUserId : null,
                    IndependentOwnerUserId = ownerId,
                    AssignedRegionalUserId = model.RegistrationRoute == "Referral" ? model.ReferredRegionalUserId : null,
                    AssignedRegionalOn = model.RegistrationRoute == "Referral" ? DateTime.UtcNow : null,
                    //Affiliations_Status = model.RegistrationRoute == "Referral" ? "Skipped" : "Pending",
                    Affiliations_Status = "Pending",
                    CurrentStage = model.RegistrationRoute == "Referral" ? "REGIONAL" : firstStage,
                };

                _context.TPRegistrations.Add(application);
                await _context.SaveChangesAsync();

                foreach (var (file, _, label) in uploadedFiles.Where(x => x.File != null && x.File.Length > 0))
                {
                    var savedFileName = await SaveFileAsync(file!, application.Id, label);

                    _context.TPRegistrationDocuments.Add(new TPRegistrationDocument
                    {
                        TPRegistrationId = application.Id,
                        DocumentType = label,
                        FileName = savedFileName,
                        UploadedOn = DateTime.UtcNow
                    });
                }

                await _context.SaveChangesAsync();

                var temporaryPassword = GenerateTemporaryPassword();
                var user = new AppUser
                {
                    UserName = model.Email,
                    Email = model.Email,
                    PhoneNumber = model.MobileNumber,
                    EmailConfirmed = false,
                    Password = temporaryPassword
                };

                var createUserResult = await _userManager.CreateAsync(user, temporaryPassword);
                if (!createUserResult.Succeeded)
                    throw new InvalidOperationException(
                        string.Join(" ", createUserResult.Errors.Select(x => x.Description)));

                var addRoleResult = await _userManager.AddToRoleAsync(user, "TrainingPartner");
                if (!addRoleResult.Succeeded)
                    throw new InvalidOperationException(
                        string.Join(" ", addRoleResult.Errors.Select(x => x.Description)));

                application.ApplicationUserId = user.Id;
                await _context.SaveChangesAsync();

                await transaction.CommitAsync();
                var baseUrl = _configuration["AppSettings:AbsPath"]!.TrimEnd('/');
               
                // Send only after everything is committed.
                try
                {
                    var templatePath = Path.Combine(
                        _environment.WebRootPath, "emailtemplates", "tp_registration-submitted.html");

                    await _emailService.SendEmailAsync(
                        user.Email!,
                        "TSSC TP Registration Submitted Successfully",
                        templatePath,
                        new Dictionary<string, string>
                        {
                            ["Name"] = application.AuthorizedSignatoryName,
                            ["OrganizationName"] = application.OrganizationName,
                            ["UserName"] = user.Email!,
                            ["Password"] = temporaryPassword,
                            ["ApplicationId"] = application.Id.ToString(),
                            ["LoginUrl"] = $"{baseUrl}/Account/Login"
                        });
                    await _tpNotifier.NotifyProgressAsync(application, null, "Submitted");
                }
                catch (Exception emailException)
                {
                    _logger.LogError(emailException,
                        "TP Registration {ApplicationId} saved, but the acknowledgement email failed.",
                        application.Id);
                }

                TempData["Success"] =
                    "TP registration submitted successfully. Your account has been created.";

                if (IsAjax)
                    return Json(new { redirectUrl = Url.Action(nameof(Confirmation)) });

                return RedirectToAction(nameof(Confirmation));
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();

                if (application != null)
                {
                    try
                    {
                        var uploadFolder = Path.Combine(
                            _environment.WebRootPath, "uploads", "tp-registrations",
                            application.Id.ToString());

                        if (Directory.Exists(uploadFolder))
                            Directory.Delete(uploadFolder, recursive: true);
                    }
                    catch (Exception cleanupEx)
                    {
                        _logger.LogWarning(cleanupEx, "Upload cleanup failed for {Id}", application.Id);
                    }
                }

                _logger.LogError(ex, "TP registration failed.");

                // Shows the real error only when running in Development
                var message = _environment.IsDevelopment()
                    ? (ex.InnerException?.Message ?? ex.Message)
                    : "Registration could not be submitted. Please try again.";

                ModelState.AddModelError("", message);
                return await InvalidResult(model);
            }
        }

        // ---------- helpers: add to the controller ----------

        //private IActionResult InvalidResult(TPRegistrationVM model)
        //{
        //    if (!IsAjax)
        //    {
        //        LoadFinancialYears();      // add this
        //        return View(model);
        //    }

        //    var errors = ModelState
        //        .Where(kv => kv.Value?.Errors.Count > 0)
        //        .ToDictionary(
        //            kv => kv.Key,
        //            kv => kv.Value!.Errors.Select(e => e.ErrorMessage).ToArray());

        //    return BadRequest(new { errors });
        //}
        private async Task<IActionResult> InvalidResult(TPRegistrationVM model)
        {
            if (!IsAjax)
            {
                await LoadPlans(CategoryFromType(model.MembershipType)!);
                await LoadRouteDataAsync();
                LoadFinancialYears();

                return View("Create", model);
            }

            var errors = ModelState
                .Where(kv => kv.Value?.Errors.Count > 0)
                .ToDictionary(
                    kv => kv.Key,
                    kv => kv.Value!.Errors.Select(e => e.ErrorMessage).ToArray());

            return BadRequest(new { errors });
        }
        private static async Task<bool> HasValidSignatureAsync(IFormFile file, string extension)
        {
            var header = new byte[8];
            await using var stream = file.OpenReadStream();
            var read = await stream.ReadAsync(header.AsMemory(0, header.Length));
            if (read < 4) return false;

            return extension.ToLowerInvariant() switch
            {
                ".pdf" => header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46, // %PDF
                ".jpg" or ".jpeg" => header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
                ".png" => header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47,
                _ => false
            };
        }



        public IActionResult Confirmation()
        {
            return View();
        }

        private async Task<string> SaveFileAsync(
            IFormFile file,
            int applicationId,
            string documentType)
        {
            var allowedExtensions = new[] { ".pdf", ".jpg", ".jpeg", ".png" };
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();

            if (!allowedExtensions.Contains(extension))
                throw new InvalidOperationException("Invalid file type.");

            if (file.Length > 10 * 1024 * 1024)
                throw new InvalidOperationException("File size cannot exceed 10 MB.");

            var folderPath = Path.Combine(
                _environment.WebRootPath,
                "uploads",
                "tp-registrations",
                applicationId.ToString());

            Directory.CreateDirectory(folderPath);

            var savedFileName = $"{Guid.NewGuid()}{extension}";
            var filePath = Path.Combine(folderPath, savedFileName);

            await using var stream = new FileStream(filePath, FileMode.Create);
            await file.CopyToAsync(stream);

            return savedFileName;
        }

        private static string GenerateTemporaryPassword()
        {
            var upper = (char)('A' + RandomNumberGenerator.GetInt32(26));
            var lower = (char)('a' + RandomNumberGenerator.GetInt32(26));

            var digits = RandomNumberGenerator.GetInt32(100000, 1000000);

            return $"{upper}{lower}{digits}";
        }

        public async Task<IActionResult> TestRegistrationEmail(int id = 1)
        {
            var application = await _context.TPRegistrations
                .FirstOrDefaultAsync(x => x.Id == id);

            if (application == null)
                return NotFound("TP registration was not found.");

            AppUser? user = null;

            if (!string.IsNullOrWhiteSpace(application.ApplicationUserId))
            {
                user = await _userManager.FindByIdAsync(application.ApplicationUserId);
            }

            user ??= await _userManager.FindByEmailAsync(application.Email);

            var templatePath = Path.Combine(
                _environment.WebRootPath,
                "EmailTemplates",
                "tp_registration-submitted.html");

            await _emailService.SendEmailAsync(
                application.Email,
                "TP Registration Submitted Successfully",
                templatePath,
                new Dictionary<string, string>
                {
                    ["Name"] = application.AuthorizedSignatoryName,
                    ["OrganizationName"] = application.OrganizationName,
                    ["UserName"] = user?.Email ?? application.Email,

                    // Passwords cannot be read from ASP.NET Identity after creation.
                    ["Password"] = "Test email — password is not included",

                    ["ApplicationId"] = application.Id.ToString()
                });

            return Ok($"Test email sent successfully to {application.Email}");
        }

        [Authorize]
        public async Task<IActionResult> Details(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            // Only the TP who owns this registration can open it
            var registration = await _context.TPRegistrations
                .AsNoTracking()
                .Include(x => x.Documents)
                .Include(x => x.Invoice)
                .FirstOrDefaultAsync(x => x.Id == id && x.ApplicationUserId == user.Id);

            if (registration == null)
                return NotFound();   // same response for "not found" and "not yours"
            // Show who it is assigned to (employee name, falling back to login name)
            if (!string.IsNullOrEmpty(registration.AssignedRegionalUserId))
            {
                var assignee = await _context.Employee
                    .AsNoTracking()
                    .Where(e => e.ApplicationUserId == registration.AssignedRegionalUserId)
                    .Select(e => new { e.FirstName, e.LastName, e.EmployeeCode })
                    .FirstOrDefaultAsync();

                ViewBag.AssignedRegionalName = assignee != null
                    ? $"{assignee.FirstName} {assignee.LastName} ({assignee.EmployeeCode})".Trim()
                    : (await _userManager.FindByIdAsync(registration.AssignedRegionalUserId))?.UserName;
            }
            return View(registration);
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            var application = await _context.TPRegistrations
                .FirstOrDefaultAsync(x => x.Id == id && x.ApplicationUserId == userId);

            if (application == null)
                return NotFound();
            await LoadRouteDataAsync();
            // Editable only when the application was rejected at an approval stage
            bool canEdit = string.Equals(application.OverallApprovalStatus, "Rejected",
                StringComparison.OrdinalIgnoreCase);

            // Locked once money has been paid (online or manual proof)
            bool paid =
                string.Equals(application.PayUStatus, "Success", StringComparison.OrdinalIgnoreCase)
                || !string.IsNullOrWhiteSpace(application.PaymentProofFileName)
                || application.PaymentProcess_Status is "Submitted" or "Approved";

            if (paid)
            {
                TempData["ErrorMessage"] = "This application cannot be edited after payment has been received.";
                return RedirectToAction("Details", new { id });
            }

            if (!canEdit)
            {
                TempData["ErrorMessage"] = "This application is not open for editing.";
                return RedirectToAction("Details", new { id });
            }

            ViewBag.PlanName = application.MembershipFeePlanId.HasValue
                ? await _context.MembershipFeePlans
                    .Where(p => p.Id == application.MembershipFeePlanId.Value)
                    .Select(p => p.PlanName + " · " + p.DurationYears + " years")
                    .FirstOrDefaultAsync()
                : null;

            // Show the TP why it was rejected (first rejected stage's remarks)
            ViewBag.RejectionReason =
                application.Affiliations_Status == "Rejected" ? application.Affiliations_Remarks :
                application.Regional_Head_Status == "Rejected" ? application.Regional_Head_Remarks :
                application.Finance_Status == "Rejected" ? application.Finance_Remarks :
                application.Vertical_Head_Status == "Rejected" ? application.Vertical_Head_Remarks :
                application.SeniorReviewer1_Status == "Rejected" ? application.SeniorReviewer1_Remarks :
                application.SeniorReviewer2_Status == "Rejected" ? application.SeniorReviewer2_Remarks :
                application.CEO_Status == "Rejected" ? application.CEO_Remarks :
                application.AffiliationsVerify_Status == "Rejected" ? application.AffiliationsVerify_Remarks :
                null;

            var model = new TPRegistrationEditVM
            {
                Id = application.Id,
                MembershipType = application.MembershipType,
                OrganizationName = application.OrganizationName,
                OrganizationType = application.OrganizationType,
                RegistrationNumber = application.RegistrationNumber,
                DateOfIncorporation = application.DateOfIncorporation,
                PANNumber = application.PANNumber,
                IsGSTAvailable = application.IsGSTAvailable,
                GSTNumber = application.GSTNumber,
                RegistrationRoute = application.RegistrationRoute,
                ReferredRegionalUserId = application.ReferredRegionalUserId,
                SectorExperience = application.SectorExperience,
                YearsOfExperience = application.YearsOfExperience,
                PreviousProjects = application.PreviousProjects,
                TrainingCentersCount = application.TrainingCentersCount,
                TrainersAvailableCount = application.TrainersAvailableCount,

                RegisteredOfficeAddress = application.RegisteredOfficeAddress,
                State = application.State,
                District = application.District,
                City = application.City,
                PinCode = application.PinCode,
                Email = application.Email,
                MobileNumber = application.MobileNumber,
                AlternateContactPerson = application.AlternateContactPerson,
                OwnerEmail = application.OwnerEmail,                    // NEW
                OwnerContactNumber = application.OwnerContactNumber,    // NEW

                AnnualTurnoverFY1 = application.AnnualTurnoverFY1,
                AnnualTurnoverYear1 = application.AnnualTurnoverYear1,
                AnnualTurnoverFY2 = application.AnnualTurnoverFY2,
                AnnualTurnoverYear2 = application.AnnualTurnoverYear2,
                AnnualTurnoverFY3 = application.AnnualTurnoverFY3,
                AnnualTurnoverYear3 = application.AnnualTurnoverYear3,

                BankAccountNumber = application.BankAccountNumber,
                IFSCCode = application.IFSCCode,
                BankName = application.BankName,

                AuthorizedSignatoryName = application.AuthorizedSignatoryName,
                Designation = application.Designation,
                AuthorizedPersonEmail = application.AuthorizedPersonEmail,
                AuthorizedPersonMobile = application.AuthorizedPersonMobile,

                DeclarationAccepted = application.DeclarationAccepted
            };

            LoadFinancialYears();
            ViewBag.Documents = await _context.TPRegistrationDocuments
                .Where(x => x.TPRegistrationId == application.Id)
                .ToListAsync();

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestFormLimits(MultipartBodyLengthLimit = 104857600)]
        public async Task<IActionResult> Edit(TPRegistrationEditVM model)
        {
            var userId = _userManager.GetUserId(User);

            if (string.IsNullOrEmpty(userId))
                return RedirectToAction("Login", "Account");

            // =====================================================
            // LOAD APPLICATION + VERIFY OWNERSHIP
            // =====================================================

            var application = await _context.TPRegistrations
                .FirstOrDefaultAsync(x =>
                    x.Id == model.Id &&
                    x.ApplicationUserId == userId);

            if (application == null)
                return NotFound();

            // =====================================================
            // EDIT ONLY IF ANY STAGE IS REJECTED
            // =====================================================

            // =====================================================
            // EDIT ONLY IF ANY OF THE 11 STAGES IS REJECTED
            // =====================================================

            var canEdit = string.Equals(application.OverallApprovalStatus, "Rejected",
            StringComparison.OrdinalIgnoreCase);
            bool paid =
                string.Equals(application.PayUStatus, "Success",
                    StringComparison.OrdinalIgnoreCase)
                || !string.IsNullOrWhiteSpace(application.PaymentProofFileName)
                || application.PaymentProcess_Status is "Submitted" or "Approved";

            if (paid)
            {
                TempData["ErrorMessage"] =
                    "This application cannot be edited after payment has been received.";

                return RedirectToAction("Details", new { id = application.Id });
            }

            if (!canEdit)
            {
                TempData["ErrorMessage"] =
                    "This application is not open for editing.";

                return RedirectToAction("Details", new { id = application.Id });
            }

            // =====================================================
            // MODEL VALIDATION
            // =====================================================

            if (!ModelState.IsValid)
            {
                //ViewBag.Documents = await _context.TPRegistrationDocuments
                //    .Where(x => x.TPRegistrationId == application.Id)
                //    .ToListAsync();

                //return View(model);
                return await EditViewWithErrorsAsync(model, application.Id);
            }


            if (!model.DateOfIncorporation.HasValue)
            {
                ModelState.AddModelError(
                    nameof(model.DateOfIncorporation),
                    "Please enter a valid date of incorporation.");
                return await EditViewWithErrorsAsync(model, application.Id);
                //ViewBag.Documents = await _context.TPRegistrationDocuments
                //    .Where(x => x.TPRegistrationId == application.Id)
                //    .ToListAsync();

                //return View(model);
            }

            const long maxPdfSize = 2 * 1024 * 1024; // 2 MB

            // =====================================================
            // FILE SIZE VALIDATION
            // =====================================================

            var uploadedFiles = new (IFormFile? File, string FieldName, string Label)[]
            {
                (model.FinancialDocumentFY1, nameof(model.FinancialDocumentFY1), "Financial Document FY1"),
                (model.FinancialDocumentFY2, nameof(model.FinancialDocumentFY2), "Financial Document FY2"),
                (model.FinancialDocumentFY3, nameof(model.FinancialDocumentFY3), "Financial Document FY3"),
        (
            model.RegistrationCertificate,
            nameof(model.RegistrationCertificate),
            "Registration Certificate"
        ),
        (
            model.PANCardCopy,
            nameof(model.PANCardCopy),
            "PAN Card Copy"
        ),
        (
            model.GSTCertificate,
            nameof(model.GSTCertificate),
            "GST Certificate"
        ),
        (
            model.AddressProof,
            nameof(model.AddressProof),
            "Address Proof"
        ),
        (
            model.CancelledCheque,
            nameof(model.CancelledCheque),
            "Cancelled Cheque"
        ),
        (
            model.UndertakingDocument,
            nameof(model.UndertakingDocument),
            "Undertaking"
        ),
        (
            model.AuthorizedPersonIdProof,
            nameof(model.AuthorizedPersonIdProof),
            "Authorized Person ID Proof"
        )
            };

            //foreach (var uploadedFile in uploadedFiles)
            //{
            //    if (uploadedFile.File == null ||
            //        uploadedFile.File.Length == 0)
            //        continue;

            //    var extension =
            //        Path.GetExtension(uploadedFile.File.FileName);

            //    if (extension.Equals(
            //            ".pdf",
            //            StringComparison.OrdinalIgnoreCase) &&
            //        uploadedFile.File.Length > maxPdfSize)
            //    {
            //        ModelState.AddModelError(
            //            uploadedFile.FieldName,
            //            $"{uploadedFile.Label} PDF must not exceed 2 MB.");
            //    }
            //}
            foreach (var (file, fieldName, label) in uploadedFiles)
            {
                if (file == null || file.Length == 0)
                    continue;

                var extension = Path.GetExtension(file.FileName);

                // Cancelled cheque and ID proof may be images; everything else is PDF only
                var allowed = fieldName is nameof(model.CancelledCheque)
                                        or nameof(model.AuthorizedPersonIdProof)
                    ? new[] { ".pdf", ".jpg", ".jpeg", ".png" }
                    : new[] { ".pdf" };

                if (!allowed.Contains(extension, StringComparer.OrdinalIgnoreCase))
                {
                    ModelState.AddModelError(fieldName, $"{label}: file type not allowed.");
                    continue;
                }

                if (!await HasValidSignatureAsync(file, extension))
                {
                    ModelState.AddModelError(fieldName, $"{label}: file content does not match its type.");
                    continue;
                }

                if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase) &&
                    file.Length > maxPdfSize)
                {
                    ModelState.AddModelError(fieldName, $"{label} PDF must not exceed 2 MB.");
                }
            }
            if (!ModelState.IsValid)
            {
                return await EditViewWithErrorsAsync(model, application.Id);
                //ViewBag.Documents = await _context.TPRegistrationDocuments
                //    .Where(x => x.TPRegistrationId == application.Id)
                //    .ToListAsync();

                //return View(model);
            }

            // =====================================================
            // LOAD EXISTING DOCUMENTS
            // =====================================================

            var existingDocs = await _context.TPRegistrationDocuments
                .Where(x => x.TPRegistrationId == application.Id)
                .ToListAsync();

            // =====================================================
            // DOCUMENTS TO REPLACE
            // =====================================================

            var documentsToReplace = new List<(
                IFormFile File,
                string DocumentType,
                TPRegistrationDocument? ExistingDocument)>();

            void AddDocumentForReplacement(
                IFormFile? file,
                string documentType)
            {
                if (file == null || file.Length == 0)
                    return;

                var existingDocument = existingDocs
                    .FirstOrDefault(x =>
                        x.DocumentType == documentType);

                documentsToReplace.Add((
                    file,
                    documentType,
                    existingDocument));
            }


            AddDocumentForReplacement(model.FinancialDocumentFY1, "Financial Document FY1");
            AddDocumentForReplacement(model.FinancialDocumentFY2, "Financial Document FY2");
            AddDocumentForReplacement(model.FinancialDocumentFY3, "Financial Document FY3");
            AddDocumentForReplacement(
                model.RegistrationCertificate,
                "Registration Certificate");

            AddDocumentForReplacement(
                model.PANCardCopy,
                "PAN Card Copy");

            AddDocumentForReplacement(
                model.GSTCertificate,
                "GST Certificate");

            AddDocumentForReplacement(
                model.AddressProof,
                "Address Proof");

            AddDocumentForReplacement(
                model.CancelledCheque,
                "Cancelled Cheque");

            AddDocumentForReplacement(
                model.UndertakingDocument,
                "Undertaking");

            AddDocumentForReplacement(
                model.AuthorizedPersonIdProof,
                "Authorized Person ID Proof");

            // =====================================================
            // TRANSACTION
            // =====================================================

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            // Newly created physical files.
            // If DB operation fails, only these files are deleted.
            var newlySavedFiles = new List<string>();

            try
            {
                // =================================================
                // UPDATE BASIC DETAILS
                // =================================================

                application.OrganizationName =
                    model.OrganizationName;

                application.OrganizationType =
                    model.OrganizationType;

                application.RegistrationNumber =
                    model.RegistrationNumber;

                application.DateOfIncorporation =
                    model.DateOfIncorporation;

                application.PANNumber =
                    model.PANNumber.ToUpperInvariant();

                application.GSTNumber =
                    model.GSTNumber?.ToUpperInvariant();

                // =================================================
                // UPDATE ORGANIZATION PROFILE
                // =================================================

                application.SectorExperience =
                    model.SectorExperience;

                application.YearsOfExperience =
                    model.YearsOfExperience;

                application.PreviousProjects =
                    model.PreviousProjects;

                application.TrainingCentersCount =
                    model.TrainingCentersCount;

                application.TrainersAvailableCount =
                    model.TrainersAvailableCount;

                // =================================================
                // UPDATE CONTACT DETAILS
                // =================================================

                application.RegisteredOfficeAddress =
                    model.RegisteredOfficeAddress;

                application.State =
                    model.State;

                application.District =
                    model.District;

                application.City =
                    model.City;

                application.PinCode =
                    model.PinCode;

                //application.Email =    model.Email;
                
                application.IsGSTAvailable = model.IsGSTAvailable; 
                application.GSTNumber = model.IsGSTAvailable ? model.GSTNumber?.Trim().ToUpperInvariant() : null;
                
                application.MobileNumber =
                    model.MobileNumber;

                application.AlternateContactPerson =
                    model.AlternateContactPerson;

                application.OwnerEmail = model.OwnerEmail;
                application.OwnerContactNumber = model.OwnerContactNumber;

                // =================================================
                // UPDATE FINANCIAL DETAILS
                // =================================================

                application.AnnualTurnoverFY1 = model.AnnualTurnoverFY1;
                application.AnnualTurnoverYear1 = model.AnnualTurnoverYear1;

                application.AnnualTurnoverFY2 = model.AnnualTurnoverFY2;
                application.AnnualTurnoverYear2 = model.AnnualTurnoverYear2;

                application.AnnualTurnoverFY3 = model.AnnualTurnoverFY3;
                application.AnnualTurnoverYear3 = model.AnnualTurnoverYear3;

                application.BankAccountNumber =
                    model.BankAccountNumber;

                application.IFSCCode =
                    model.IFSCCode;

                application.BankName =
                    model.BankName;

                // =================================================
                // UPDATE AUTHORIZED PERSON
                // =================================================

                application.AuthorizedSignatoryName =
                    model.AuthorizedSignatoryName;

                application.Designation =
                    model.Designation;

                application.AuthorizedPersonEmail =
                    model.AuthorizedPersonEmail;

                application.AuthorizedPersonMobile =
                    model.AuthorizedPersonMobile;

                application.DeclarationAccepted =
                    model.DeclarationAccepted;

                // =================================================
                // RESET APPROVAL WORKFLOW
                // =================================================

                // =====================================================
                // RESET ALL APPROVAL WORKFLOW STAGES
                // =====================================================

                // =================================================
                // RESUBMIT: stay on the same stage, reset it and the stages after it
                // =================================================

//                var stageOrder = new[]
//                {
//    "AFFILIATIONS_ASSIGN", "REGIONAL", "FINANCE", "VERTICAL_HEAD",
//    "SENIOR_REVIEWER_1", "SENIOR_REVIEWER_2", "CEO",
//    "PAYMENT_PROCESS", "FINANCE_CERTIFICATE", "AFFILIATIONS_VERIFY"
//};

//                var stage = application.CurrentStage?.Trim().ToUpperInvariant();
//                var startIndex = Array.IndexOf(stageOrder, stage);

//                if (startIndex < 0)
//                {
//                    ModelState.AddModelError("", $"Unknown current stage: {application.CurrentStage}");
//                    ViewBag.Documents = await _context.TPRegistrationDocuments
//                        .Where(x => x.TPRegistrationId == application.Id).ToListAsync();
//                    return View(model);
//                }

//                for (var i = startIndex; i < stageOrder.Length; i++)
//                    ResetStage(application, stageOrder[i]);

                // The certificate is stamped by the Verify stage, so clear it too
                application.CertificateIssuance_Status = "Pending";
                application.CertificateIssuance_Remarks = null;
                application.CertificateIssuance_ApprovedBy = null;
                application.CertificateIssuance_Date = null;

                // CurrentStage is deliberately NOT changed.
                // AssignedRegionalUserId is deliberately NOT cleared, so the same Regional user gets it back.

                //application.Status = "Under Review";
                //application.OverallApprovalStatus = "In_Progress";
                //application.OverallApprovalStatusUpdatedOn = DateTime.UtcNow;
                //application.UpdatedOn = DateTime.UtcNow;

                //            var rejected = application.RejectedStage ?? application.CurrentStage;
                //            var entry = application.RegistrationRoute == "Referral" ? "REGIONAL" : "AFFILIATIONS_ASSIGN";

                //            var order = new[] { "AFFILIATIONS_ASSIGN","REGIONAL","FINANCE","VERTICAL_HEAD",
                //"SENIOR_REVIEWER_1","SENIOR_REVIEWER_2","CEO","PAYMENT_PROCESS",
                //"FINANCE_CERTIFICATE","AFFILIATIONS_VERIFY" };

                //            // reset the entry stage (for re-review) and the rejected stage onwards
                //            ResetStage(application, entry);
                //            for (var i = Array.IndexOf(order, rejected); i >= 0 && i < order.Length; i++)
                //                ResetStage(application, order[i]);


                var rejected = application.RejectedStage ?? application.CurrentStage;
                bool referral = application.RegistrationRoute == "Referral";
                bool hasRegional = !string.IsNullOrEmpty(application.AssignedRegionalUserId);
                var entry = hasRegional ? "REGIONAL" : "AFFILIATIONS_ASSIGN";

                var order = referral
                    ? new[] { "REGIONAL","AFFILIATIONS_ASSIGN","FINANCE","VERTICAL_HEAD","SENIOR_REVIEWER_1",
              "SENIOR_REVIEWER_2","CEO","PAYMENT_PROCESS","FINANCE_CERTIFICATE","AFFILIATIONS_VERIFY" }
                    : new[] { "AFFILIATIONS_ASSIGN","REGIONAL","FINANCE","VERTICAL_HEAD","SENIOR_REVIEWER_1",
              "SENIOR_REVIEWER_2","CEO","PAYMENT_PROCESS","FINANCE_CERTIFICATE","AFFILIATIONS_VERIFY" };

                var start = Array.IndexOf(order, rejected);
                if (start < 0)
                {
                    ModelState.AddModelError("", $"Unknown rejected stage: {rejected}");
                    return await EditViewWithErrorsAsync(model, application.Id);
                }

                ResetStage(application, entry);                         // Regional re-reviews
                for (var i = start; i < order.Length; i++)
                    ResetStage(application, order[i]);                  // rejected stage onward only

                //if (application.RegistrationRoute == "Referral")
                //    application.Affiliations_Status = "Pending";   // keep the skipped step as is

                application.CurrentStage = entry;
                application.ResumeStage = rejected == entry ? null : rejected;
                application.RejectedStage = null;
                application.Status = "Under Review";
                application.OverallApprovalStatus = "In_Progress";
                // =================================================
                // REPLACE DOCUMENTS
                // =================================================

                foreach (var document in documentsToReplace)
                {
                    var savedFileName = await SaveFileAsync(
                        document.File,
                        application.Id,
                        document.DocumentType);

                    var physicalPath = Path.Combine(
                        _environment.WebRootPath,
                        "uploads",
                        "tp-registrations",
                        application.Id.ToString(),
                        savedFileName);

                    newlySavedFiles.Add(physicalPath);

                    // Remove old DB record.
                    // Physical old file is deleted only after commit.
                    if (document.ExistingDocument != null)
                    {
                        _context.TPRegistrationDocuments.Remove(
                            document.ExistingDocument);
                    }

                    _context.TPRegistrationDocuments.Add(
                        new TPRegistrationDocument
                        {
                            TPRegistrationId = application.Id,
                            DocumentType = document.DocumentType,
                            FileName = savedFileName,
                            UploadedOn = DateTime.UtcNow
                        });
                }

                // =================================================
                // SAVE DATABASE
                // =================================================

                var openLog = await _context.TPRejectionLogs
                .Where(x => x.TPRegistrationId == application.Id && x.ResubmittedOn == null)
                .OrderByDescending(x => x.Id)
                .FirstOrDefaultAsync();

                if (openLog != null)
                    openLog.ResubmittedOn = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                await _tpNotifier.NotifyProgressAsync(application, null, "Resubmitted");

                // =================================================
                // DELETE OLD PHYSICAL FILES
                // =================================================

                foreach (var document in documentsToReplace)
                {
                    if (document.ExistingDocument == null)
                        continue;

                    var oldFilePath = Path.Combine(
                        _environment.WebRootPath,
                        "uploads",
                        "tp-registrations",
                        application.Id.ToString(),
                        document.ExistingDocument.FileName);

                    if (System.IO.File.Exists(oldFilePath))
                    {
                        try
                        {
                            System.IO.File.Delete(oldFilePath);
                        }
                        catch
                        {
                            // Do not fail the successful transaction
                            // because physical cleanup failed.
                        }
                    }
                }

                // =================================================
                // SUCCESS
                // =================================================

                TempData["Success"] =
                    "Application updated and resubmitted successfully.";

                return RedirectToAction(
                    nameof(Details),
                    new { id = application.Id });
            }
            catch (Exception ex)
            {
                // =================================================
                // ROLLBACK DATABASE
                // =================================================

                await transaction.RollbackAsync();

                // =================================================
                // DELETE ONLY NEWLY UPLOADED FILES
                // =================================================

                foreach (var filePath in newlySavedFiles)
                {
                    try
                    {
                        if (System.IO.File.Exists(filePath))
                            System.IO.File.Delete(filePath);
                    }
                    catch
                    {
                        // Ignore cleanup failure.
                    }
                }

                // =================================================
                // RELOAD DOCUMENTS
                // =================================================

                ViewBag.Documents = await _context.TPRegistrationDocuments
                    .Where(x => x.TPRegistrationId == application.Id)
                    .ToListAsync();

                _logger.LogError(ex, "TP registration {Id} resubmission failed.", application.Id);

                var message = _environment.IsDevelopment()
                    ? (ex.InnerException?.Message ?? ex.Message)
                    : "Your application could not be resubmitted. Please try again.";

                ModelState.AddModelError("", message);

                return View(model);
            }
        }
        private async Task<IActionResult> EditViewWithErrorsAsync(TPRegistrationEditVM model, int applicationId)
        {
            LoadFinancialYears();   // refill the FY dropdowns

            ViewBag.Documents = await _context.TPRegistrationDocuments
                .Where(x => x.TPRegistrationId == applicationId)
                .ToListAsync();

            // Also refill the read-only values the GET puts in ViewBag
            var app = await _context.TPRegistrations.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == applicationId);

            if (app != null)
            {
                model.MembershipType = app.MembershipType;
                model.Email = app.Email;

                ViewBag.PlanName = app.MembershipFeePlanId.HasValue
                    ? await _context.MembershipFeePlans
                        .Where(p => p.Id == app.MembershipFeePlanId.Value)
                        .Select(p => p.PlanName + " · " + p.DurationYears + " years")
                        .FirstOrDefaultAsync()
                    : null;

                ViewBag.RejectionReason =
                    app.Affiliations_Status == "Rejected" ? app.Affiliations_Remarks :
                    app.Regional_Head_Status == "Rejected" ? app.Regional_Head_Remarks :
                    app.Finance_Status == "Rejected" ? app.Finance_Remarks :
                    app.Vertical_Head_Status == "Rejected" ? app.Vertical_Head_Remarks :
                    app.SeniorReviewer1_Status == "Rejected" ? app.SeniorReviewer1_Remarks :
                    app.SeniorReviewer2_Status == "Rejected" ? app.SeniorReviewer2_Remarks :
                    app.CEO_Status == "Rejected" ? app.CEO_Remarks :
                    app.AffiliationsVerify_Status == "Rejected" ? app.AffiliationsVerify_Remarks : null;
            }

            return View(model);
        }
        private static void ResetStage(TPRegistration r, string stage)
        {
            switch (stage)
            {
                case "AFFILIATIONS_ASSIGN":
                    r.Affiliations_Status = "Pending"; r.Affiliations_Remarks = null;
                    r.Affiliations_ApprovedBy = null; r.Affiliations_Date = null; break;
                case "REGIONAL":
                    r.Regional_Head_Status = "Pending"; r.Regional_Head_Remarks = null;
                    r.Regional_Head_ApprovedBy = null; r.Regional_Head_Date = null; break;
                case "FINANCE":
                    r.Finance_Status = "Pending"; r.Finance_Remarks = null;
                    r.Finance_ApprovedBy = null; r.Finance_Date = null; break;
                case "VERTICAL_HEAD":
                    r.Vertical_Head_Status = "Pending"; r.Vertical_Head_Remarks = null;
                    r.Vertical_Head_ApprovedBy = null; r.Vertical_Head_Date = null; break;
                case "SENIOR_REVIEWER_1":
                    r.SeniorReviewer1_Status = "Pending"; r.SeniorReviewer1_Remarks = null;
                    r.SeniorReviewer1_ApprovedBy = null; r.SeniorReviewer1_Date = null; break;
                case "SENIOR_REVIEWER_2":
                    r.SeniorReviewer2_Status = "Pending"; r.SeniorReviewer2_Remarks = null;
                    r.SeniorReviewer2_ApprovedBy = null; r.SeniorReviewer2_Date = null; break;
                case "CEO":
                    r.CEO_Status = "Pending"; r.CEO_Remarks = null;
                    r.CEO_ApprovedBy = null; r.CEO_Date = null; break;
                case "PAYMENT_PROCESS":
                    r.PaymentProcess_Status = "Pending"; r.PaymentProcess_Remarks = null;
                    r.PaymentProcess_ApprovedBy = null; r.PaymentProcess_Date = null; break;
                case "FINANCE_CERTIFICATE":
                    r.FinanceCertificate_Status = "Pending"; r.FinanceCertificate_Remarks = null;
                    r.FinanceCertificate_ApprovedBy = null; r.FinanceCertificate_Date = null; break;
                case "AFFILIATIONS_VERIFY":
                    r.AffiliationsVerify_Status = "Pending"; r.AffiliationsVerify_Remarks = null;
                    r.AffiliationsVerify_ApprovedBy = null; r.AffiliationsVerify_Date = null; break;
            }
        }
        [Authorize]
        [HttpGet]
        public async Task<IActionResult> PayNow(int id)
        {
            var user = await _userManager.GetUserAsync(User);

            if (user == null)
                return Challenge();

            var application = await _context.TPRegistrations
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Id == id &&
                    x.ApplicationUserId == user.Id);

            if (application == null)
                return NotFound();

            if (application.CurrentStage != "PAYMENT_PROCESS" ||
                application.OverallApprovalStatus == "Rejected" ||
                application.PaymentProcess_Status == "Approved")
            {
                TempData["ErrorMessage"] =
                    "Payment submission is not available for this application.";

                return RedirectToAction("Index", "Home");
            }

            if (application.PaymentProofStatus == "Pending")
            {
                TempData["InfoMessage"] =
                    "Your payment proof has already been submitted and is awaiting verification.";

                return RedirectToAction("Index", "Home");
            }

            var model = new PayNowVM
            {
                Id = application.Id,
                OrganizationName = application.OrganizationName,
                PaymentProofStatus = application.PaymentProofStatus,
                Amount = application.MembershipFee,
                DurationYears = application.MembershipDurationYears
            };

            return View(model);
        }

        [Authorize]
        [HttpPost]
        [RequestSizeLimit(5 * 1024 * 1024)]
        public async Task<IActionResult> PayNow(PayNowVM model)
        {
            var user = await _userManager.GetUserAsync(User);

            if (user == null)
                return Challenge();

            // Always load the application from the database.
            // Do not trust posted application status or organization details.
            var application = await _context.TPRegistrations
                .FirstOrDefaultAsync(x =>
                    x.Id == model.Id &&
                    x.ApplicationUserId == user.Id);

            if (application == null)
                return NotFound();

            if (application.CurrentStage != "PAYMENT_PROCESS" ||
                application.OverallApprovalStatus == "Rejected" ||
                application.PaymentProcess_Status == "Approved")
            {
                return Forbid();
            }

            if (application.PaymentProofStatus == "Pending")
            {
                TempData["InfoMessage"] =
                    "Your payment proof is already awaiting verification.";

                return RedirectToAction("Index", "Home");
            }

            model.OrganizationName = application.OrganizationName;
            model.PaymentProofStatus = application.PaymentProofStatus;
            model.QRCodePath = "/images/tp-affiliation-payment-qr.png";

            // Validate the screenshot on the server.
            if (model.PaymentScreenshot == null ||
                model.PaymentScreenshot.Length == 0)
            {
                ModelState.AddModelError(
                    nameof(model.PaymentScreenshot),
                    "Please upload your payment screenshot.");
            }
            else if (model.PaymentScreenshot.Length > 5 * 1024 * 1024)
            {
                ModelState.AddModelError(
                    nameof(model.PaymentScreenshot),
                    "Screenshot size cannot exceed 5 MB.");
            }
            else
            {
                var extension = Path.GetExtension(
                    model.PaymentScreenshot.FileName).ToLowerInvariant();

                if (extension != ".jpg" &&
                    extension != ".jpeg" &&
                    extension != ".png")
                {
                    ModelState.AddModelError(
                        nameof(model.PaymentScreenshot),
                        "Only JPG, JPEG and PNG screenshots are allowed.");
                }
                else if (!await IsValidPaymentImageAsync(model.PaymentScreenshot))
                {
                    ModelState.AddModelError(
                        nameof(model.PaymentScreenshot),
                        "The uploaded file is not a valid JPG or PNG image.");
                }
            }

            if (!ModelState.IsValid)
                return View(model);

            // Store proof OUTSIDE wwwroot so it cannot be downloaded
            // directly through a public URL.
            // Store payment proof inside wwwroot.
            var uploadFolder = Path.Combine(
                _environment.WebRootPath,
                "uploads",
                "TPPaymentProofs");

            Directory.CreateDirectory(uploadFolder);



            var extensionToSave =
                Path.GetExtension(model.PaymentScreenshot!.FileName)
                    .ToLowerInvariant();

            var safeFileName = $"{Guid.NewGuid():N}{extensionToSave}";
            var fullPath = Path.Combine(uploadFolder, safeFileName);

            try
            {
                await using (var stream = new FileStream(
                    fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await model.PaymentScreenshot.CopyToAsync(stream);
                }

                var now = DateTime.UtcNow;

                application.PaymentTransactionId = model.PaymentTransactionId.Trim();
                application.PaymentProofFileName = safeFileName;
                application.PaymentProofStatus = "Pending";
                application.PaymentProofSubmittedOn = now;

                // NEW FLOW: hand over to Finance (Richa) for payment confirmation
                application.PaymentProcess_Status = "Submitted";
                application.PaymentProcess_Date = now;
                application.CurrentStage = "FINANCE_CERTIFICATE";
                application.FinanceCertificate_Status = "Pending";
                application.UpdatedOn = now;

                await _context.SaveChangesAsync();
            }
            catch
            {
                if (System.IO.File.Exists(fullPath))
                    System.IO.File.Delete(fullPath);
                throw;
            }
            TempData["SuccessMessage"] =
                "Payment proof submitted successfully. Finance will verify your payment.";

            return RedirectToAction("Index", "Home");
        }

        private static async Task<bool> IsValidPaymentImageAsync(IFormFile file)
        {
            // Verify file signatures, not just the supplied extension.
            var header = new byte[8];

            await using var stream = file.OpenReadStream();

            var bytesRead = await stream.ReadAsync(
                header.AsMemory(0, header.Length));

            // JPEG starts FF D8 FF
            var isJpeg = bytesRead >= 3 &&
                         header[0] == 0xFF &&
                         header[1] == 0xD8 &&
                         header[2] == 0xFF;

            // PNG starts 89 50 4E 47 0D 0A 1A 0A
            var isPng = bytesRead >= 8 &&
                        header[0] == 0x89 &&
                        header[1] == 0x50 &&
                        header[2] == 0x4E &&
                        header[3] == 0x47 &&
                        header[4] == 0x0D &&
                        header[5] == 0x0A &&
                        header[6] == 0x1A &&
                        header[7] == 0x0A;

            var extension = Path.GetExtension(file.FileName)
                .ToLowerInvariant();

            return (isJpeg && (extension == ".jpg" || extension == ".jpeg"))
                || (isPng && extension == ".png");
        }


        //[Authorize]
        //[HttpGet]
        //public async Task<IActionResult> DownloadCertificate(int id)
        //{
        //    var user = await _userManager.GetUserAsync(User);

        //    if (user == null)
        //        return Unauthorized();

        //    // Get only the registration belonging to the logged-in TP.
        //    var registration = await _context.TPRegistrations
        //        .FirstOrDefaultAsync(x =>
        //            x.Id == id &&
        //            x.ApplicationUserId == user.Id);

        //    if (registration == null)
        //        return NotFound("TP registration not found.");

        //    // Certificate must be approved before download.
        //    if (!string.Equals(
        //            registration.AffiliationsVerify_Status,
        //            "Approved",
        //            StringComparison.OrdinalIgnoreCase))
        //    {
        //        return Forbid();
        //    }

        //    // Configure this path to match your actual certificate template.
        //    var templatePath = Path.Combine(
        //     _environment.WebRootPath,
        //     "uploads",
        //     "certificates",
        //     "templates",
        //     "TP_certificate.png");

        //    if (!System.IO.File.Exists(templatePath))
        //        return NotFound("Certificate template file was not found.");

        //    var certificateNo = $"TP-{registration.Id:D5}";
        //    var companyName = registration.OrganizationName ?? "Training Partner";
        //    var membershipType = registration.MembershipType ?? "Certificate";

        //    var description =
        //        "is hereby recognized as an affiliated Training Partner.";

        //    var issuanceDate =
        //        registration.CertificateIssuance_Date ?? DateTime.UtcNow;

        //    var startDate = issuanceDate.ToString("dd MMM yyyy");
        //    var endDate = issuanceDate.AddYears(1).ToString("dd MMM yyyy");

        //    var pdfBytes = GenerateCertificatePdf(
        //        membershipType,
        //        certificateNo,
        //        companyName,
        //        description,
        //        startDate,
        //        endDate,
        //        templatePath);

        //    var fileName = $"TP-Certificate-{registration.Id}.pdf";

        //    return File(
        //        pdfBytes,
        //        "application/pdf",
        //        fileName);
        //}







        //    private byte[] GenerateCertificatePdf(
        //        string certificateNo,
        //        string companyName,
        //        string description,
        //        string startDate,
        //        string endDate,
        //        string templatePath)
        //    {
        //        // =====================================================
        //        // CREATE PDF MEMORY
        //        // =====================================================

        //        using (MemoryStream outputStream =
        //               new MemoryStream())
        //        {
        //            // =================================================
        //            // A4 LANDSCAPE
        //            // =================================================

        //            iText.Kernel.Geom.PageSize pageSize =
        //                iText.Kernel.Geom.PageSize
        //                    .A4
        //                    .Rotate();


        //            // =================================================
        //            // PDF WRITER
        //            // =================================================

        //            PdfWriter writer =
        //                new PdfWriter(
        //                    outputStream
        //                );


        //            // =================================================
        //            // PDF DOCUMENT
        //            // =================================================

        //            PdfDocument pdf =
        //                new PdfDocument(
        //                    writer
        //                );


        //            pdf.SetDefaultPageSize(
        //                pageSize
        //            );


        //            // =================================================
        //            // LAYOUT DOCUMENT
        //            // =================================================

        //            iText.Layout.Document document =
        //                new iText.Layout.Document(
        //                    pdf
        //                );


        //            document.SetMargins(
        //                0,
        //                0,
        //                0,
        //                0
        //            );


        //            float pageWidth =
        //                pageSize.GetWidth();


        //            float pageHeight =
        //                pageSize.GetHeight();


        //            // =================================================
        //            // FONTS
        //            // =================================================
        //            PdfFont regularFont =
        //                PdfFontFactory.CreateFont(
        //                    StandardFonts.HELVETICA
        //                );

        //            PdfFont boldFont =
        //                PdfFontFactory.CreateFont(
        //                    StandardFonts.HELVETICA_BOLD
        //                );

        //            PdfFont timesFont =
        //                PdfFontFactory.CreateFont(
        //                    StandardFonts.TIMES_ROMAN
        //                );
        //            // =================================================
        //            // BACKGROUND IMAGE
        //            // =================================================

        //            ImageData imageData =
        //                ImageDataFactory.Create(
        //                    templatePath
        //                );


        //            Image background =
        //                new Image(
        //                    imageData
        //                );


        //            background
        //                .ScaleAbsolute(
        //                    pageWidth,
        //                    pageHeight
        //                )
        //                .SetFixedPosition(
        //                    0,
        //                    0
        //                );


        //            document.Add(
        //                background
        //            );


        //            // =================================================
        //            // COMPANY NAME
        //            // =================================================
        //            Paragraph company =
        // new Paragraph(companyName)
        //     .SetFont(boldFont)
        //     .SetFontSize(18)
        //     .SetFontColor(ColorConstants.BLACK)
        //     .SetTextAlignment(
        //         iText.Layout.Properties.TextAlignment.CENTER
        //     )
        //     .SetFixedPosition(
        //         0,
        //         290,
        //         pageWidth
        //     );

        //            document.Add(company);

        //            // =================================================
        //            // DESCRIPTION
        //            // =================================================

        //            Paragraph descriptionText =
        // new Paragraph(description)
        //     .SetFont(timesFont)
        //     .SetFontSize(18)
        //     .SetFontColor(ColorConstants.BLACK)
        //     .SetTextAlignment(
        //         iText.Layout.Properties.TextAlignment.CENTER
        //     )
        //     .SetFixedPosition(
        //         0,
        //         252,
        //         pageWidth
        //     );

        //            document.Add(descriptionText);
        //            // =================================================
        //            // DATE
        //            // =================================================

        //            Paragraph dates =
        //new Paragraph()
        //    .SetTextAlignment(
        //        iText.Layout.Properties.TextAlignment.CENTER
        //    )
        //    .SetFixedPosition(
        //        0,
        //        215,
        //        pageWidth
        //    );

        //            dates.Add(
        //                new Text(startDate)
        //                    .SetFont(boldFont)
        //                    .SetFontSize(20)
        //                    .SetFontColor(ColorConstants.BLACK)
        //            );

        //            dates.Add(
        //                new Text("  to  ")
        //                    .SetFont(regularFont)
        //                    .SetFontSize(20)
        //                    .SetFontColor(ColorConstants.BLACK)
        //            );

        //            dates.Add(
        //                new Text(endDate)
        //                    .SetFont(boldFont)
        //                    .SetFontSize(20)
        //                    .SetFontColor(ColorConstants.BLACK)
        //            );

        //            document.Add(dates);
        //            // =================================================
        //            // ID NUMBER
        //            // CertificateNo = ID No.
        //            // =================================================

        //            Paragraph idNumber =
        //                new Paragraph()
        //                    .SetTextAlignment(
        //                        iText.Layout.Properties.TextAlignment.LEFT
        //                    )
        //                    .SetFixedPosition(
        //                        88,
        //                        75,
        //                        220
        //                    );

        //            idNumber.Add(
        //                new Text("ID No.: ")
        //                    .SetFont(regularFont)
        //                    .SetFontSize(10)
        //                    .SetFontColor(
        //                        ColorConstants.BLACK
        //                    )
        //            );

        //            idNumber.Add(
        //                new Text(certificateNo)
        //                    .SetFont(boldFont)
        //                    .SetFontSize(10)
        //                    .SetFontColor(
        //                        ColorConstants.BLACK
        //                    )
        //            );

        //            document.Add(idNumber);
        //            // =================================================
        //            // CLOSE
        //            // =================================================

        //            document.Close();


        //            // =================================================
        //            // RETURN PDF
        //            // =================================================

        //            return outputStream.ToArray();
        //        }
        //    }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> DownloadCertificate(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            // Only the TP who owns this registration
            var registration = await _context.TPRegistrations
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && x.ApplicationUserId == user.Id);

            if (registration == null)
                return NotFound();

            // Same field the dashboard button uses (stamped when Affiliations Verify is approved)
            if (!string.Equals(registration.CertificateIssuance_Status, "Approved",
                    StringComparison.OrdinalIgnoreCase))
            {
                return NotFound();
            }

            var templatePath = Path.Combine(
                _environment.WebRootPath, "uploads", "certificates", "templates", "TP_certificate.png");

            if (!System.IO.File.Exists(templatePath))
                return NotFound("Certificate template file was not found.");

            // ---- Membership type heading ----
            // Stored value is e.g. "Industry Member" / "Platinum Industry Member"
            var membershipType = string.IsNullOrWhiteSpace(registration.MembershipType)
                ? "Training Partner"
                : registration.MembershipType.Trim();

            // ---- Validity: start = issue date (IST), end = start + plan years - 1 day ----
            var istZone = TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"); // "Asia/Kolkata" on Linux
            var issuedUtc = registration.CertificateIssuance_Date ?? registration.UpdatedOn ?? registration.CreatedOn;
            var issuedIst = TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(issuedUtc, DateTimeKind.Utc), istZone);

            var years = registration.MembershipDurationYears is > 0
                ? registration.MembershipDurationYears.Value
                : 1;

            var start = issuedIst.Date;
            var end = start.AddYears(years).AddDays(-1);

            var startDate = start.ToString("dd MMM yyyy");
            var endDate = end.ToString("dd MMM yyyy");

            var certificateNo = $"TP-{registration.Id:D5}";
            var companyName = registration.OrganizationName ?? "Training Partner";
            var description = "is hereby recognized as an affiliated Training Partner.";

            var pdfBytes = GenerateCertificatePdf(
                membershipType, certificateNo, companyName, description,
                startDate, endDate, templatePath);

            return File(pdfBytes, "application/pdf", $"TP-Certificate-{registration.Id}.pdf");
        }

        private byte[] GenerateCertificatePdf(
        string membershipType,
        string certificateNo,
        string companyName,
        string description,
        string startDate,
        string endDate,
        string templatePath)
        {
            // =====================================================
            // CREATE PDF MEMORY
            // =====================================================

            using (MemoryStream outputStream = new MemoryStream())
            {
                // =================================================
                // A4 LANDSCAPE
                // =================================================

                iText.Kernel.Geom.PageSize pageSize =
                    iText.Kernel.Geom.PageSize.A4.Rotate();

                // =================================================
                // PDF WRITER
                // =================================================

                PdfWriter writer = new PdfWriter(outputStream);

                // =================================================
                // PDF DOCUMENT
                // =================================================

                PdfDocument pdf = new PdfDocument(writer);

                pdf.SetDefaultPageSize(pageSize);

                // =================================================
                // LAYOUT DOCUMENT
                // =================================================

                iText.Layout.Document document =
                    new iText.Layout.Document(pdf);

                document.SetMargins(0, 0, 0, 0);

                float pageWidth = pageSize.GetWidth();
                float pageHeight = pageSize.GetHeight();

                // =================================================
                // FONTS
                // =================================================

                PdfFont regularFont =
                    PdfFontFactory.CreateFont(StandardFonts.HELVETICA);

                PdfFont boldFont =
                    PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);

                PdfFont timesFont =
                    PdfFontFactory.CreateFont(StandardFonts.TIMES_ROMAN);


                string webRootPath = _environment.WebRootPath
                ?? Path.Combine(_environment.ContentRootPath, "wwwroot");

                string mariageFontPath = Path.Combine(
                    webRootPath,
                    "Fonts",
                    "Old English Text MT Regular.ttf"
                );

                if (!System.IO.File.Exists(mariageFontPath))
                {
                    throw new FileNotFoundException(
                        "Marriage font file not found.",
                        mariageFontPath
                    );
                }


                PdfFont mariageFont = PdfFontFactory.CreateFont(
                mariageFontPath,
                PdfFontFactory.EmbeddingStrategy.FORCE_EMBEDDED);

                //PdfFont mariageFont = PdfFontFactory.CreateFont(
                //    mariageFontPath,
                //    iText.IO.Font.PdfEncodings.WINANSI,
                //    PdfFontFactory.EmbeddingStrategy.PREFER_EMBEDDED
                //);
                // =================================================
                // BACKGROUND IMAGE
                // =================================================

                ImageData imageData = ImageDataFactory.Create(templatePath);

                Image background = new Image(imageData);

                background
                    .ScaleAbsolute(pageWidth, pageHeight)
                    .SetFixedPosition(0, 0);

                document.Add(background);

                // =================================================
                // MEMBERSHIP TYPE HEADING (NEW)
                // =================================================

                //Paragraph membershipHeading =
                //    new Paragraph(membershipType)
                //        .SetFont(boldFont)
                //        .SetFontSize(22)
                //        .SetFontColor(ColorConstants.BLACK)
                //        .SetTextAlignment(
                //            iText.Layout.Properties.TextAlignment.CENTER
                //        )
                //        .SetFixedPosition(
                //            0,
                //            330,
                //            pageWidth
                //        );
                Paragraph membershipHeading =
     new Paragraph(membershipType)
         .SetFont(mariageFont)
         .SetFontSize(35)
         .SetFontColor(new iText.Kernel.Colors.DeviceRgb(20, 74, 194))   // heading blue #1A46A4
         .SetUnderline(2f, -4f)
         .SetTextAlignment(
             iText.Layout.Properties.TextAlignment.CENTER
         )
         .SetFixedPosition(
             0,
             343,
             pageWidth
         );

                document.Add(membershipHeading);

                
                // =================================================
                // COMPANY NAME
                // =================================================

                Paragraph company =
                    new Paragraph(companyName)
                        .SetFont(boldFont)
                        .SetFontSize(18)
                        .SetFontColor(ColorConstants.BLACK)
                        .SetTextAlignment(
                            iText.Layout.Properties.TextAlignment.CENTER
                        )
                        .SetFixedPosition(0, 290, pageWidth);

                document.Add(company);

                // =================================================
                // DESCRIPTION
                // =================================================

                Paragraph descriptionText =
                    new Paragraph(description)
                        .SetFont(timesFont)
                        .SetFontSize(18)
                        .SetFontColor(ColorConstants.BLACK)
                        .SetTextAlignment(
                            iText.Layout.Properties.TextAlignment.CENTER
                        )
                        .SetFixedPosition(0, 252, pageWidth);

                document.Add(descriptionText);

                // =================================================
                // DATE
                // =================================================

                Paragraph dates =
                    new Paragraph()
                        .SetTextAlignment(
                            iText.Layout.Properties.TextAlignment.CENTER
                        )
                        .SetFixedPosition(0, 215, pageWidth);

                dates.Add(
                    new Text(startDate)
                        .SetFont(boldFont)
                        .SetFontSize(20)
                        .SetFontColor(ColorConstants.BLACK)
                );

                dates.Add(
                    new Text("  to  ")
                        .SetFont(regularFont)
                        .SetFontSize(20)
                        .SetFontColor(ColorConstants.BLACK)
                );

                dates.Add(
                    new Text(endDate)
                        .SetFont(boldFont)
                        .SetFontSize(20)
                        .SetFontColor(ColorConstants.BLACK)
                );

                document.Add(dates);

                // =================================================
                // ID NUMBER
                // CertificateNo = ID No.
                // =================================================

                Paragraph idNumber =
                    new Paragraph()
                        .SetTextAlignment(
                            iText.Layout.Properties.TextAlignment.LEFT
                        )
                        .SetFixedPosition(88, 75, 220);

                idNumber.Add(
                    new Text("ID No.: ")
                        .SetFont(regularFont)
                        .SetFontSize(10)
                        .SetFontColor(ColorConstants.BLACK)
                );

                idNumber.Add(
                    new Text(certificateNo)
                        .SetFont(boldFont)
                        .SetFontSize(10)
                        .SetFontColor(ColorConstants.BLACK)
                );

                document.Add(idNumber);

                // =================================================
                // CLOSE
                // =================================================

                document.Close();

                // =================================================
                // RETURN PDF
                // =================================================

                return outputStream.ToArray();
            }
        }

        private void LoadFinancialYears()
        {
            var today = DateTime.Today;

            int currentFYStart = today.Month >= 4
                ? today.Year
                : today.Year - 1;

            // Latest completed financial year
            int latestCompletedFYStart = currentFYStart - 1;

            ViewBag.FinancialYears = Enumerable.Range(0, 3)
                .Select(i =>
                {
                    int startYear = latestCompletedFYStart - i;

                    return new SelectListItem
                    {
                        Value = $"{startYear}-{(startYear + 1) % 100:D2}",
                        Text = $"FY {startYear}-{(startYear + 1) % 100:D2}"
                    };
                })
                .ToList();
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> InitiatePayment(int Id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            // Verify application ownership
            var registration = await _context.TPRegistrations
                .FirstOrDefaultAsync(x =>
                    x.Id == Id &&
                    x.ApplicationUserId == userId);

            if (registration == null)
                return NotFound();

            // 1. Payment only at the payment stage, never after confirmation or rejection
            //if (registration.CurrentStage != "PAYMENT_PROCESS" ||
            //    registration.OverallApprovalStatus == "Rejected" ||
            //    registration.PaymentProcess_Status == "Approved")
            //{
            //    TempData["Error"] = "Payment is not available for this application.";
            //    return RedirectToAction("Index", "Home");
            //}

            // Payment allowed only after CEO approval
            if (!string.Equals(
                registration.CEO_Status,
                "Approved",
                StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Payment is available only after CEO approval.";
                return RedirectToAction("Index", "Home", new { area = "TP" });
            }

            // Always retrieve amount from database
            if (!registration.MembershipFee.HasValue ||
                registration.MembershipFee.Value <= 0)
            {
                TempData["Error"] = "Invalid membership fee.";
                return RedirectToAction("Index", "Home", new { area = "TP" });
            }

            var key = _configuration["PayU:Key"];
            var salt = _configuration["PayU:Salt"];
            var paymentUrl = _configuration["PayU:PaymentUrl"];

            if (string.IsNullOrWhiteSpace(key) ||
                string.IsNullOrWhiteSpace(salt) ||
                string.IsNullOrWhiteSpace(paymentUrl))
            {
                throw new Exception("PayU configuration is missing.");
            }

            //var amount = registration.MembershipFee.Value
            //    .ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            // Amount = base fee + 18% GST, always calculated on the server
            var fee = FeeCalc.From(registration.MembershipFee);
            var amount = fee.Total.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            //amount = "1";
            // Unique transaction ID (maximum 25 characters)
            var txnid = "TSSC" + Guid.NewGuid().ToString("N")[..20];

            var productInfo = "TSSC Affiliation Fee";

            var firstName = !string.IsNullOrWhiteSpace(registration.SpocName)
                ? registration.SpocName.Trim()
                : registration.AuthorizedSignatoryName?.Trim() ?? "Applicant";

            var email = registration.Email;
            var phone = registration.MobileNumber;

            if (string.IsNullOrWhiteSpace(email) ||
                string.IsNullOrWhiteSpace(phone))
            {
                TempData["Error"] = "Applicant email or mobile number is missing.";
                return RedirectToAction("Index", "Home", new { area = "TP" });
            }

            var successUrl = Url.Action(
                "PayUResponse", "Registration",
                new { area = "TP" }, Request.Scheme)!;

            var failureUrl = successUrl;

            var udf1 = registration.Id.ToString();
            var udf2 = "";
            var udf3 = "";
            var udf4 = "";
            var udf5 = "";

            // PayU SHA-512 request hash
            var hashString =
                $"{key}|{txnid}|{amount}|{productInfo}|{firstName}|{email}|" +
                $"{udf1}|{udf2}|{udf3}|{udf4}|{udf5}||||||{salt}";

            var hash = Convert.ToHexString(
                SHA512.HashData(Encoding.UTF8.GetBytes(hashString)))
                .ToLowerInvariant();

            // Store merchant transaction ID for callback verification
            registration.PayUTransactionId = txnid;
            await _context.SaveChangesAsync();

            var model = new PayUCheckoutViewModel
            {
                PaymentUrl = paymentUrl,
                Parameters = new Dictionary<string, string>
                {
                    ["key"] = key,
                    ["txnid"] = txnid,
                    ["amount"] = amount,
                    ["productinfo"] = productInfo,
                    ["firstname"] = firstName,
                    ["email"] = email,
                    ["phone"] = phone,
                    ["surl"] = successUrl,
                    ["furl"] = failureUrl,
                    ["udf1"] = udf1,
                    ["udf2"] = udf2,
                    ["udf3"] = udf3,
                    ["udf4"] = udf4,
                    ["udf5"] = udf5,
                    ["hash"] = hash
                }
            };

            return View("PayUCheckout", model);
        }

        //[AllowAnonymous]
        //[HttpPost]
        //[IgnoreAntiforgeryToken]
        //public async Task<IActionResult> PayUResponse()
        //{
        //    var form = await Request.ReadFormAsync();
        //    var txnid = form["txnid"].ToString();
        //    var status = form["status"].ToString();
        //    var referenceId = form["mihpayid"].ToString();

        //    var application = await _context.TPRegistrations
        //        .FirstOrDefaultAsync(x => x.PayUTransactionId == txnid);

        //    // Unknown txn or bad hash: don't touch any record
        //    if (application == null || !IsValidPayUHash(form))
        //    {
        //        TempData["ErrorMessage"] = "Payment could not be verified. Please contact support if money was deducted.";
        //        return RedirectToAction("Index", "Home", new { area = "TP" });
        //    }

        //    // Repeat callback or page refresh: never undo a success
        //    if (application.PayUStatus == "Success")
        //        return RedirectToAction("PaymentResult", new { id = application.Id });

        //    var amountOk = decimal.TryParse(form["amount"], NumberStyles.Number,
        //                       CultureInfo.InvariantCulture, out var paid)
        //                   && paid == application.MembershipFee;

        //    if (status.Equals("success", StringComparison.OrdinalIgnoreCase) && amountOk)
        //    {
        //        application.PayUReferenceId = referenceId;
        //        application.PayUStatus = "Success";
        //        application.PaymentProcess_Status = "Submitted";
        //        application.PaymentProcess_Date = DateTime.Now;
        //        application.CurrentStage = "FINANCE_CERTIFICATE";
        //        application.FinanceCertificate_Status = "Pending";
        //        application.UpdatedOn = DateTime.Now;
        //    }
        //    else
        //    {
        //        application.PayUReferenceId = referenceId;
        //        application.PayUStatus = status.Equals("pending", StringComparison.OrdinalIgnoreCase)
        //                                 ? "Pending" : "Failed";
        //    }

        //    await _context.SaveChangesAsync();
        //    await _tpNotifier.NotifyProgressAsync(application, "PAYMENT_PROCESS", "Approved");
        //    return RedirectToAction("PaymentResult", new { id = application.Id });
        //}


        [AllowAnonymous]
        [HttpPost]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> PayUResponse()
        {
            var form = await Request.ReadFormAsync();
            var txnid = form["txnid"].ToString();
            var status = form["status"].ToString();
            var referenceId = form["mihpayid"].ToString();

            var application = await _context.TPRegistrations
                .FirstOrDefaultAsync(x => x.PayUTransactionId == txnid);

            // Unknown txn or bad hash: don't touch any record
            if (application == null || !IsValidPayUHash(form))
            {
                TempData["ErrorMessage"] = "Payment could not be verified. Please contact support if money was deducted.";
                return RedirectToAction("Index", "Home", new { area = "TP" });
            }

            // Repeat callback or page refresh: never undo a success
            if (application.PayUStatus == "Success")
                return RedirectToAction("PaymentResult", new { id = application.Id });

            // A late or replayed callback must not move a registration that is no longer at payment
            if (application.CurrentStage != "PAYMENT_PROCESS")
                return RedirectToAction("PaymentResult", new { id = application.Id });

            // Amount due = base fee + 18% GST (same value InitiatePayment charged)
            var due = FeeCalc.From(application.MembershipFee).Total;

            var amountOk = decimal.TryParse(form["amount"], NumberStyles.Number,
                               CultureInfo.InvariantCulture, out var paid)
                           && paid == due;

            bool gatewaySuccess = status.Equals("success", StringComparison.OrdinalIgnoreCase);
            bool success = gatewaySuccess && amountOk;
            var now = DateTime.UtcNow;

            application.PayUReferenceId = referenceId;

            if (success)
            {
                application.PayUStatus = "Success";
                //application.PayUAmount = paid;                       // only if you added these columns
                //application.PayUPaymentMode = form["mode"];
                //application.PayUBankRefNum = form["bank_ref_num"];

                application.PaymentProcess_Status = "Submitted";
                application.PaymentProcess_Date = now;
                application.CurrentStage = "FINANCE_CERTIFICATE";
                application.FinanceCertificate_Status = "Pending";
                application.UpdatedOn = now;
            }
            else if (gatewaySuccess && !amountOk)
            {
                // Money was taken but the amount is wrong: don't move the stage, flag for follow-up
                application.PayUStatus = "AmountMismatch";
                //application.PayUAmount = decimal.TryParse(form["amount"], NumberStyles.Number,
                //    CultureInfo.InvariantCulture, out var p2) ? p2 : null;
                _logger.LogWarning("PayU amount mismatch for TP {Id}, txn {Txn}: due {Due}, paid {Paid}",
                    application.Id, txnid, due, form["amount"].ToString());
            }
            else
            {
                application.PayUStatus = status.Equals("pending", StringComparison.OrdinalIgnoreCase)
                    ? "Pending" : "Failed";
            }

            await _context.SaveChangesAsync();

            // Email only on a real, verified success
            if (success)
                await _tpNotifier.NotifyProgressAsync(application, "PAYMENT_PROCESS", "Approved");

            return RedirectToAction("PaymentResult", new { id = application.Id });
        }
        private bool IsValidPayUHash(IFormCollection form)
        {
            var salt = _configuration["PayU:Salt"];
            var key = _configuration["PayU:Key"];

            string F(string n) => form[n].ToString();

            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(F("additionalCharges")))
                sb.Append(F("additionalCharges")).Append('|');

            sb.Append(salt).Append('|').Append(F("status")).Append('|');
            for (int i = 10; i >= 1; i--)          // udf10 ... udf1
                sb.Append(F($"udf{i}")).Append('|');

            sb.Append(F("email")).Append('|')
              .Append(F("firstname")).Append('|')
              .Append(F("productinfo")).Append('|')
              .Append(F("amount")).Append('|')
              .Append(F("txnid")).Append('|')
              .Append(key);

            var computed = Convert.ToHexString(
                SHA512.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();

            return string.Equals(computed, F("hash").ToLowerInvariant(),
                                 StringComparison.Ordinal);
        }
        
        [Authorize]
        [HttpGet]
        public async Task<IActionResult> PaymentResult(int id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

            var app = await _context.TPRegistrations
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && x.ApplicationUserId == userId);

            if (app == null) return NotFound();

            var due = FeeCalc.From(app.MembershipFee);

            ViewBag.PaymentStatus = app.PayUStatus;
            ViewBag.TransactionId = app.PayUTransactionId;
            ViewBag.ReferenceId = app.PayUReferenceId;
            ViewBag.RegistrationId = app.Id;
            ViewBag.AmountDue = due.Total;
            //ViewBag.AmountPaid = app.PayUAmount;

            ViewBag.PaymentMessage = app.PayUStatus switch
            {
                "Success" => "Your payment has been received. Finance will confirm it shortly.",
                "Failed" => "Your payment could not be completed. No amount has been charged, or it will be refunded by your bank.",
                "AmountMismatch" => "We received a payment that does not match the amount due. Our team is reviewing it. Please contact affiliations@tsscindia.com with your transaction ID.",
                "Returned" => "Your previous payment was returned by Finance. Please pay again.",
                "Pending" or "Initiated" => "Your payment is being processed. Please check again in a few minutes.",
                _ => "Your payment is being processed."
            };

            // Allow "Pay again" only while the registration is still at the payment stage
            // and the payment did not succeed or is not under review
            ViewBag.CanRetry =
                app.CurrentStage == "PAYMENT_PROCESS" &&
                app.PayUStatus is "Failed" or "Returned" or "Initiated";

            return View("PaymentResult");
        }
        [Authorize, HttpGet]
        public async Task<IActionResult> DownloadInvoice(int id)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Challenge();

            // Ownership filter is part of the query
            var reg = await _context.TPRegistrations
                .AsNoTracking()
                .Include(x => x.Invoice)
                .FirstOrDefaultAsync(x => x.Id == id && x.ApplicationUserId == user.Id);

            if (reg?.Invoice == null) return NotFound();
            var logo = Path.Combine(_environment.WebRootPath, "assets/images", "logo.png"); // your real logo path; skipped if missing
            var bytes = InvoicePdfBuilder.Build(reg.Invoice, reg, logo);
            var fileName = $"Invoice-{reg.Invoice.InvoiceNumber.Replace('/', '-')}.pdf";

            return File(bytes, "application/pdf", fileName);
        }

        private async Task LoadRouteDataAsync()
        {
            var heads = await _context.Employee.AsNoTracking()
                .Where(e => e.Region != null && e.ApplicationUserId != null)
                .OrderBy(e => e.Region).ThenBy(e => e.FirstName)
                .Select(e => new { e.ApplicationUserId, e.FirstName, e.LastName, e.Region })
                .ToListAsync();

            ViewBag.RegionalHeads = heads.Select(e => new SelectListItem(
                $"{e.FirstName} {e.LastName}".Trim(), e.ApplicationUserId)
            { Group = new SelectListGroup { Name = e.Region } }).ToList();

            //var ownerId = _configuration["Affiliation:DefaultOwnerUserId"];
            //ViewBag.IndependentOwnerName = await _context.Employee.AsNoTracking()
            //    .Where(e => e.ApplicationUserId == ownerId)
            //    .Select(e => e.FirstName + " " + e.LastName).FirstOrDefaultAsync();
            ViewBag.IndependentOwnerName = "Affilaition Team";

        }
    }
}
