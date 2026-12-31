using iText.IO.Font.Constants;
using iText.IO.Image;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using iText.Layout;
using iText.Layout.Element;
using iText.Layout.Properties;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using QUIZAPP.Models;
using QUIZAPP.Services;
using System.Globalization;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TSSC.Unified.Models;
using TSSC.Unified.ViewModel;
namespace TSSC.Unified.Areas.TP.Controllers
{
    [Area("TP")]
    public class TrainingCenter :Controller
    {
        private readonly AppdbContext _context;
        private readonly IWebHostEnvironment _environment;
        private readonly UserManager<AppUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly EmailService _emailService;
        private readonly IConfiguration _configuration;
        public TrainingCenter(AppdbContext context,
        IWebHostEnvironment environment,
        UserManager<AppUser> userManager,
        RoleManager<IdentityRole> roleManager, EmailService emailService,
        IConfiguration configuration)
        {
            _context = context;
            _environment = environment;
            _userManager = userManager;
            _roleManager = roleManager;
            _emailService = emailService;
            _configuration = configuration;
        }
        [HttpGet]
        public async Task<IActionResult> SelectJobRole()
        {
            var trainingCenterModel = new TrainingCenterViewModel();
            await LoadSchemes(trainingCenterModel);

            ViewBag.Schemes = trainingCenterModel.Scheme;

            await LoadProjects(trainingCenterModel);

            ViewBag.Projects = trainingCenterModel.Project;
            var jobRoles = await _context.JobRoles
                .AsNoTracking()
                .Where(x => x.Status == "Approved"
                         && x.IsActive
                         && (!x.ValidFrom.HasValue || x.ValidFrom.Value.Date <= DateTime.Today)
                         && (!x.ValidTo.HasValue || x.ValidTo.Value.Date >= DateTime.Today))
                .OrderBy(x => x.JobRoleTitle)
                .Select(x => new JobRoleViewModel
                {
                    Id = x.Id,
                    QPCode = x.QPCode,
                    JobRoleTitle = x.JobRoleTitle,
                    Description = x.Description,
                    SubSectorId = x.SubSectorId,
                    QPVersion = x.QPVersion,
                    NSQFLevel = x.NSQFLevel,
                    EducationQualification = x.EducationQualification,
                    QPHours = x.QPHours,
                    ValidFrom = x.ValidFrom,
                    ValidTo = x.ValidTo
                })
                .ToListAsync();

            return View(jobRoles);
        }
        private async Task LoadSchemes(TrainingCenterViewModel model)
        {
            if (model == null)
                throw new ArgumentNullException(nameof(model));

            model.Scheme = await _context.Scheme
                .AsNoTracking()
                .Where(x => x.IsActive)
                .OrderBy(x => x.SchemeId)
                .Select(x => new SelectListItem
                {
                    Value = x.SchemeId.ToString(),
                    Text = x.SchemeCode
                })
                .ToListAsync();
        }

        //private async Task LoadProjects(TrainingCenterViewModel model)
        //{
        //    if (model == null)
        //        throw new ArgumentNullException(nameof(model));

        //    model.Project = await _context.Project
        //        .AsNoTracking()
        //        .Where(x => x.IsActive)
        //        .OrderBy(x => x.Id)
        //        .Select(x => new SelectListItem
        //        {
        //            Value = x.Id.ToString(),
        //            Text = x.ProjectName
        //        })
        //        .ToListAsync();
        //}
        private async Task LoadProjects(TrainingCenterViewModel model)
        {
            if (model == null)
                throw new ArgumentNullException(nameof(model));

            model.Project = await _context.AdminProjects
                .AsNoTracking()
                .Where(x => x.IsActive)
                .OrderBy(x => x.ProjectId)
                .Select(x => new SelectListItem
                {
                    Value = x.ProjectId.ToString(),
                    Text = x.ProjectName
                })
                .ToListAsync();
        }
        [HttpGet]
        public async Task<IActionResult> Create(int jobRoleId,int? schemeId, int? projectId)
        {
            var jobRole = await _context.JobRoles
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Id == jobRoleId &&
                    x.Status == "Approved" &&
                    x.IsActive &&
                    (!x.ValidFrom.HasValue ||
                     x.ValidFrom.Value.Date <= DateTime.Today) &&
                    (!x.ValidTo.HasValue ||
                     x.ValidTo.Value.Date >= DateTime.Today));

            if (jobRole == null)
            {
                TempData["Error"] = "Selected job role is unavailable.";
                return RedirectToAction(nameof(SelectJobRole));
            }

            var model = new TrainingCenterViewModel
            {
                JobRoleId = jobRole.Id,
                JobRoleTitle = jobRole.JobRoleTitle,
                SchemeId = schemeId,
                ProjectId = projectId
            };

            await LoadJobRoles(model);
            await LoadSchemes(model);
           
            return View(model);
        }

        private async Task LoadJobRoles(TrainingCenterViewModel model)
        {
            model.JobRoles = await _context.JobRoles
                .AsNoTracking()
                .Where(x => x.Status == "Approved" && x.IsActive)
                .OrderBy(x => x.JobRoleTitle)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.JobRoleTitle
                })
                .ToListAsync();
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(TrainingCenterViewModel model)
        {
            var uploadedFiles = new List<string>();

            try
            {
                // 1. Validate Job Role
                var jobRole = await _context.JobRoles
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x =>
                        x.Id == model.JobRoleId &&
                        x.Status == "Approved" &&
                        x.IsActive &&
                        (!x.ValidFrom.HasValue ||
                         x.ValidFrom.Value.Date <= DateTime.Today) &&
                        (!x.ValidTo.HasValue ||
                         x.ValidTo.Value.Date >= DateTime.Today));

                if (jobRole == null)
                {
                    ModelState.AddModelError(
                        nameof(model.JobRoleId),
                        "Please select a valid approved job role.");
                }

                model.JobRoleTitle = jobRole?.JobRoleTitle;

                // 2. Validate uploaded image files
                var imageFiles = new Dictionary<string, IFormFile?>
                {
                    [nameof(model.ApproachRoadPhoto)] = model.ApproachRoadPhoto,
                    [nameof(model.OutsideClassroomPhoto)] = model.OutsideClassroomPhoto,
                    [nameof(model.InsideClassroomPhoto)] = model.InsideClassroomPhoto,
                    [nameof(model.LabPhoto)] = model.LabPhoto,
                    [nameof(model.CCTVPhoto)] = model.CCTVPhoto
                };

                var allowedImageExtensions = new HashSet<string>(
                    StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".webp"
        };

                foreach (var item in imageFiles)
                {
                    var file = item.Value;

                    if (file == null || file.Length == 0)
                        continue;

                    var extension = System.IO.Path.GetExtension(file.FileName);

                    if (!allowedImageExtensions.Contains(extension))
                    {
                        ModelState.AddModelError(
                            item.Key,
                            "Only JPG, JPEG, PNG and WEBP images are allowed.");
                    }

                    if (file.Length > 5 * 1024 * 1024)
                    {
                        ModelState.AddModelError(
                            item.Key,
                            "Image size cannot exceed 5 MB.");
                    }
                }

                // Company Seal upload validation
                if (model.CompanySeal != null &&
                    model.CompanySeal.Length > 0)
                {
                    var extension = System.IO.Path.GetExtension(
                        model.CompanySeal.FileName);

                    var allowedSealExtensions = new HashSet<string>(
                        StringComparer.OrdinalIgnoreCase)
            {
                ".jpg", ".jpeg", ".png", ".webp", ".pdf"
            };

                    if (!allowedSealExtensions.Contains(extension))
                    {
                        ModelState.AddModelError(
                            nameof(model.CompanySeal),
                            "Company Seal must be an image or PDF.");
                    }

                    if (model.CompanySeal.Length > 5 * 1024 * 1024)
                    {
                        ModelState.AddModelError(
                            nameof(model.CompanySeal),
                            "Company Seal cannot exceed 5 MB.");
                    }
                }

                if (!ModelState.IsValid)
                {
                    await LoadJobRoles(model);
                    return View(model);
                }

                //for additional images
                // Validate additional images
                if (model.AdditionalImages != null)
                {
                    foreach (var file in model.AdditionalImages)
                    {
                        if (file == null || file.Length == 0)
                            continue;

                        var extension = System.IO.Path.GetExtension(file.FileName);

                        if (!allowedImageExtensions.Contains(extension))
                        {
                            ModelState.AddModelError(
                                nameof(model.AdditionalImages),
                                "Only JPG, JPEG, PNG and WEBP images are allowed.");
                        }

                        if (file.Length > 5 * 1024 * 1024)
                        {
                            ModelState.AddModelError(
                                nameof(model.AdditionalImages),
                                "Each additional image cannot exceed 5 MB.");
                        }
                    }
                }
                //for additional images


                // 3. Upload files
                var uploadFolder = System.IO.Path.Combine(
                    _environment.WebRootPath,
                    "Uploads",
                    "TrainingCenters");

                Directory.CreateDirectory(uploadFolder);

                async Task<string?> SaveFileAsync(IFormFile? file)
                {
                    if (file == null || file.Length == 0)
                        return null;

                    var extension = System.IO.Path.GetExtension(file.FileName)
                        .ToLowerInvariant();

                    var fileName = $"{Guid.NewGuid():N}{extension}";
                    var physicalPath = System.IO.Path.Combine(uploadFolder, fileName);

                    await using (var stream = new FileStream(
                        physicalPath,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None))
                    {
                        await file.CopyToAsync(stream);
                    }

                    uploadedFiles.Add(physicalPath);

                    return "/Uploads/TrainingCenters/" + fileName;
                }

                var approachRoadPath =
                    await SaveFileAsync(model.ApproachRoadPhoto);

                var outsideClassroomPath =
                    await SaveFileAsync(model.OutsideClassroomPhoto);

                var insideClassroomPath =
                    await SaveFileAsync(model.InsideClassroomPhoto);

                var labPhotoPath =
                    await SaveFileAsync(model.LabPhoto);

                var cctvPhotoPath =
                    await SaveFileAsync(model.CCTVPhoto);

                var companySealPath =
                    await SaveFileAsync(model.CompanySeal);

                // 4. Create database entity
                var currentUser = await _userManager.GetUserAsync(User);

                if (currentUser == null)
                    return Challenge();

                // Find employee linked to the logged-in Identity user
                var TrainingPartner = await _context.TPRegistrations
                    .FirstOrDefaultAsync(x =>
                        x.ApplicationUserId == currentUser.Id);

                if (TrainingPartner == null)
                {
                    TempData["Error"] =
                        "Employee record not found for the logged-in user.";

                    return RedirectToAction(nameof(CenterList));
                }
                var center = new TSSC.Unified.Models.TrainingCenter
                {
                    SchemeId = model.SchemeId,
                    ProjectId = model.ProjectId,
                    JobRoleId = model.JobRoleId,

                    TrainingCenterName = model.TrainingCenterName,
                    TrainingCenterCode = model.TrainingCenterCode,
                    TrainingCenterSPOCName = model.TrainingCenterSPOCName,
                    TrainingCenterSPOCEmail = model.TrainingCenterSPOCEmail,
                    SPOCContactNumber = model.SPOCContactNumber,
                    TrainingCenterPhoneNumber = model.TrainingCenterPhoneNumber,

                    CompleteAddress = model.CompleteAddress,
                    CenterFloor = model.CenterFloor,
                    Landmark = model.Landmark,
                    CenterOwnershipType = model.CenterOwnershipType,
                    FranchisePartnerName = model.FranchisePartnerName,
                    CenterType = model.CenterType,

                    SelfFunded = model.SelfFunded,
                    NSDC = model.NSDC,
                    STAR = model.STAR,
                    MoRD = model.MoRD,
                    StateGovernmentSchemes = model.StateGovernmentSchemes,
                    OtherCentralGovernmentSchemes =
                        model.OtherCentralGovernmentSchemes,

                    UsableAreaSqFt = model.UsableAreaSqFt,
                    NumberOfClassrooms = model.NumberOfClassrooms,
                    NumberOfFloors = model.NumberOfFloors,
                    NumberOfLabs = model.NumberOfLabs,
                    CenterDescription = model.CenterDescription,
                    EquipmentDetails = model.EquipmentDetails,

                    // File path columns in the entity
                    ApproachRoadPhotoPath = approachRoadPath,
                    OutsideClassroomPhotoPath = outsideClassroomPath,
                    InsideClassroomPhotoPath = insideClassroomPath,
                    LabPhotoPath = labPhotoPath,
                    CCTVPhotoPath = cctvPhotoPath,
                    CompanySealPath = companySealPath,

                    OrganizationName = model.OrganizationName,
                    SigningAuthorityName = model.SigningAuthorityName,
                    MobileNumber = model.MobileNumber,
                    PANNumber = model.PANNumber,
                    EmailId = model.EmailId,
                    CreatedBy = TrainingPartner.Email,
                    Status = "Pending"

                };

                // 5. Save record
                _context.TrainingCenter.Add(center);

                await _context.SaveChangesAsync();

                // Save additional images
                if (model.AdditionalImages != null &&
                    model.AdditionalImages.Any())
                {
                    var additionalImageRecords = new List<TrainingCenterImage>();

                    foreach (var file in model.AdditionalImages)
                    {
                        if (file == null || file.Length == 0)
                            continue;

                        var imagePath = await SaveFileAsync(file);

                        if (!string.IsNullOrEmpty(imagePath))
                        {
                            additionalImageRecords.Add(new TrainingCenterImage
                            {
                                TrainingCenterId = center.Id,
                                ImagePath = imagePath,
                                CreatedDate = DateTime.Now
                            });
                        }
                    }

                    if (additionalImageRecords.Any())
                    {
                        _context.TrainingCenterImages.AddRange(
                            additionalImageRecords);

                        await _context.SaveChangesAsync();
                    }
                }
                // Save additional images

                TempData["Success"] =
                    "Training Center submitted successfully for approval.";

                return RedirectToAction(nameof(CenterList));
            }
            catch (Exception ex)
            {
                foreach (var filePath in uploadedFiles)
                {
                    try
                    {
                        if (System.IO.File.Exists(filePath))
                            System.IO.File.Delete(filePath);
                    }
                    catch
                    {
                    }
                }
                ModelState.AddModelError(
                    string.Empty,
                    "Unable to save Training Center. Please check the details and try again.");

                await LoadJobRoles(model);
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> CenterList()
        {
            var currentUser = await _userManager.GetUserAsync(User);

            if (currentUser == null)
                return Unauthorized();

            var centers = await (
                from center in _context.TrainingCenter.AsNoTracking()

                join jobRole in _context.JobRoles.AsNoTracking()
                    on center.JobRoleId equals jobRole.Id

                join schemeData in _context.Scheme.AsNoTracking()
                    on center.SchemeId equals (int?)schemeData.SchemeId
                    into schemeGroup

                from scheme in schemeGroup.DefaultIfEmpty()

                where center.CreatedBy == currentUser.Email

                orderby center.CreatedDate descending

                select new TrainingCenterViewModel
                {
                    Id = center.Id,
                    TrainingCenterName = center.TrainingCenterName,

                    JobRoleId = center.JobRoleId,
                    JobRoleTitle = jobRole.JobRoleTitle,
                    QPHours = jobRole.QPHours,

                    SchemeId = center.SchemeId,
                    SchemeName = scheme != null
                        ? scheme.SchemeCode
                        : "-",

                    Status = center.Status,
                    PaymentStatus = center.PaymentStatus,
                    InspectionDate = center.InspectionDate,
                    FinanceStatus = center.FinanceStatus,
                    FinanceRemark=center.FinanceRemark,
                    RegionalHeadStatus = center.RegionalHeadStatus,
                    VerticalHeadStatus = center.VerticalHeadStatus,
                    BusinessHeadStatus = center.BusinessHeadStatus,
                    CEOStatus = center.CEOStatus
                }
            ).ToListAsync();

            return View(centers);
        }
        //[HttpGet]
        //public async Task<IActionResult> CenterList()
        //{
        //    var centers = await (
        //        from center in _context.TrainingCenter.AsNoTracking()

        //        join jobRole in _context.JobRoles.AsNoTracking()
        //            on center.JobRoleId equals jobRole.Id

        //        join schemeData in _context.Scheme.AsNoTracking()
        //            on center.SchemeId equals (int?)schemeData.SchemeId
        //            into schemeGroup

        //        from scheme in schemeGroup.DefaultIfEmpty()

        //        orderby center.CreatedDate descending

        //        select new TrainingCenterViewModel
        //        {
        //            Id = center.Id,
        //            TrainingCenterName = center.TrainingCenterName,

        //            JobRoleId = center.JobRoleId,
        //            JobRoleTitle = jobRole.JobRoleTitle,
        //            QPHours = jobRole.QPHours,

        //            SchemeId = center.SchemeId,
        //            SchemeName = scheme != null
        //                ? scheme.SchemeCode
        //                : "-",

        //            Status = center.Status,
        //            PaymentStatus = center.PaymentStatus,
        //            InspectionDate = center.InspectionDate,
        //            FinanceStatus=center.FinanceStatus
        //        }
        //    ).ToListAsync();

        //    return View(centers);
        //}
        //[HttpGet]
        //public async Task<IActionResult> Payment(int id)
        //{
        //    var center = await _context.TrainingCenter
        //        .AsNoTracking()
        //        .FirstOrDefaultAsync(x => x.Id == id);

        //    if (center == null)
        //        return NotFound();

        //    var model = new TrainingCenterViewModel
        //    {
        //        Id = center.Id,
        //        TrainingCenterName = center.TrainingCenterName,
        //        PaymentStatus = center.PaymentStatus
        //    };

        //    return View(model);
        //}


        [HttpGet]
        public async Task<IActionResult> Payment(int id)
        {
            var email = User.Identity?.Name;

            if (string.IsNullOrWhiteSpace(email))
                return RedirectToAction("Login", "Account");

            email = email.Trim().ToLowerInvariant();

            var center = await _context.TrainingCenter
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Id == id &&
                    x.CreatedBy != null &&
                    x.CreatedBy.Trim().ToLower() == email);

            if (center == null)
                return NotFound();

            var model = new TrainingCenterViewModel
            {
                Id = center.Id,
                TrainingCenterName = center.TrainingCenterName,
                PaymentStatus = center.PaymentStatus,
                FinanceStatus = center.FinanceStatus
            };

            return View(model);
        }

        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> Payment(int id,TrainingCenterViewModel model)
        //{
        //    var center = await _context.TrainingCenter
        //        .FirstOrDefaultAsync(x => x.Id == id);

        //    if (center == null)
        //        return NotFound();

        //    if (string.Equals(center.PaymentStatus, "Success",
        //        StringComparison.OrdinalIgnoreCase))
        //    {
        //        TempData["Error"] = "Payment is already recorded.";
        //        return RedirectToAction(nameof(CenterList));
        //    }

        //    var currentUser = await _userManager.GetUserAsync(User);

        //    if (currentUser == null)
        //        return Challenge();

        //    // Find employee linked to the logged-in Identity user
        //    var TrainingPartner = await _context.TPRegistrations
        //        .FirstOrDefaultAsync(x =>
        //            x.ApplicationUserId == currentUser.Id);

        //    if (TrainingPartner == null)
        //    {
        //        TempData["Error"] =
        //            "Employee record not found for the logged-in user.";

        //        return RedirectToAction(nameof(CenterList));
        //    }

        //    // Save payment details
        //    center.PaymentBy = TrainingPartner.Id.ToString();
        //    center.PaymentDate = DateTime.Now;
        //    center.PaymentStatus = "Success";
        //    center.FinanceStatus = "Pending";
        //    await _context.SaveChangesAsync();

        //    TempData["Success"] = "Payment details saved successfully.";

        //    return RedirectToAction(nameof(CenterList));
        //}
        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var center = await _context.TrainingCenter
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id);

            if (center == null)
                return NotFound();

            var model = new TrainingCenterViewModel
            {
                Id = center.Id,
                SchemeId = center.SchemeId,
                ProjectId = center.ProjectId,
                JobRoleId = center.JobRoleId,

                // Partner Information
                TrainingCenterName = center.TrainingCenterName,
                TrainingCenterCode = center.TrainingCenterCode,
                TrainingCenterSPOCName = center.TrainingCenterSPOCName,
                TrainingCenterSPOCEmail = center.TrainingCenterSPOCEmail,
                SPOCContactNumber = center.SPOCContactNumber,
                TrainingCenterPhoneNumber = center.TrainingCenterPhoneNumber,
                CompleteAddress = center.CompleteAddress,
                CenterFloor = center.CenterFloor,
                Landmark = center.Landmark,

                // Center Information
                CenterOwnershipType = center.CenterOwnershipType,
                FranchisePartnerName = center.FranchisePartnerName,
                CenterType = center.CenterType,
                SelfFunded = center.SelfFunded,
                NSDC = center.NSDC,
                STAR = center.STAR,
                MoRD = center.MoRD,
                StateGovernmentSchemes = center.StateGovernmentSchemes,
                OtherCentralGovernmentSchemes = center.OtherCentralGovernmentSchemes,
                UsableAreaSqFt = center.UsableAreaSqFt,
                NumberOfClassrooms = center.NumberOfClassrooms,
                NumberOfFloors = center.NumberOfFloors,
                NumberOfLabs = center.NumberOfLabs,
                CenterDescription = center.CenterDescription,
                EquipmentDetails = center.EquipmentDetails,

                // Organization Information
                OrganizationName = center.OrganizationName,
                SigningAuthorityName = center.SigningAuthorityName,
                MobileNumber = center.MobileNumber,
                PANNumber = center.PANNumber,
                EmailId = center.EmailId,

                PaymentStatus = center.PaymentStatus,
                FinanceStatus = center.FinanceStatus,
                Status = center.Status,

                InspectionDate = center.InspectionDate,
                InspectionStatus = center.InspectionStatus,
                InspectionCreatedDate = center.InspectionCreatedDate,
                InspectionRemarks = center.InspectionRemarks,
                InspectionMode = center.InspectionMode,

                SchemeName = await _context.Scheme
                    .Where(s => s.SchemeId == center.SchemeId)
                    .Select(s => s.SchemeName)
                    .FirstOrDefaultAsync(),

                JobRoleTitle = await _context.JobRoles
                    .Where(j => j.Id == center.JobRoleId)
                    .Select(j => j.JobRoleTitle)
                    .FirstOrDefaultAsync(),

                QPHours = await _context.JobRoles
                    .Where(j => j.Id == center.JobRoleId)
                    .Select(j => (decimal?)j.QPHours)
                    .FirstOrDefaultAsync()
            };
            model.AdditionalImagePaths = await _context.TrainingCenterImages
       .AsNoTracking()
       .Where(x => x.TrainingCenterId == id)
       .Select(x => x.ImagePath)
       .ToListAsync();

            ViewBag.ApproachRoadPhotoPath = center.ApproachRoadPhotoPath;
            ViewBag.OutsideClassroomPhotoPath = center.OutsideClassroomPhotoPath;
            ViewBag.InsideClassroomPhotoPath = center.InsideClassroomPhotoPath;
            ViewBag.LabPhotoPath = center.LabPhotoPath;
            ViewBag.CCTVPhotoPath = center.CCTVPhotoPath;
            ViewBag.CompanySealPath = center.CompanySealPath;

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> DownloadCertificate(int id)
        {
            try
            {
                var currentUser = await _userManager.GetUserAsync(User);

                if (currentUser == null)
                    return Unauthorized();

                // Get Training Center
                var center = await _context.TrainingCenter
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == id);

                if (center == null)
                    return NotFound("Training Center not found.");

                // Verify Training Partner
                if (center.CreatedBy != currentUser.Email)
                    return Forbid();

                // Verify all approvals
                if (center.RegionalHeadStatus != "Approved" ||
                    center.VerticalHeadStatus != "Approved" ||
                    center.BusinessHeadStatus != "Approved" ||
                    center.CEOStatus != "Approved")
                {
                    return Forbid();
                }

                // Get Job Role Title
                var jobRoleTitle = await _context.JobRoles
                    .AsNoTracking()
                    .Where(x => x.Id == center.JobRoleId)
                    .Select(x => x.JobRoleTitle)
                    .FirstOrDefaultAsync();

                if (string.IsNullOrWhiteSpace(jobRoleTitle))
                    return NotFound("Job Role not found.");

                // Certificate Template Path
                string imagePath = System.IO.Path.Combine(
                    _environment.WebRootPath,
                    "uploads",
                    "certificates",
                    "TrainingCenterCertificate.png"
                );

                if (!System.IO.File.Exists(imagePath))
                    return NotFound("Certificate template not found.");

                // A4 Portrait Page Size
                var pageSize = iText.Kernel.Geom.PageSize.A4;

                float pageWidth = pageSize.GetWidth();
                float pageHeight = pageSize.GetHeight();

                // Load Background Image
                var imageData = ImageDataFactory.Create(imagePath);

                using (var memoryStream = new System.IO.MemoryStream())
                {
                    var writer = new PdfWriter(memoryStream);
                    var pdf = new PdfDocument(writer);

                    // Create A4 Page
                    var page = pdf.AddNewPage(pageSize);

                    // Draw Background Image
                    var pdfCanvas = new PdfCanvas(page);

                    var pageRectangle = new iText.Kernel.Geom.Rectangle(
                        0, 0, pageWidth, pageHeight
                    );

                    pdfCanvas.AddImageFittedIntoRectangle(
                        imageData,
                        pageRectangle,
                        false
                    );
                    var canvas = new Canvas(pdfCanvas, pageRectangle);

                    var font = PdfFontFactory.CreateFont(
                        StandardFonts.HELVETICA
                    );

                    // 1. Training Center Code - Top Right
                    canvas.ShowTextAligned(
                        new Paragraph(center.TrainingCenterCode ?? "")
                            .SetFont(font)
                            .SetFontSize(9),
                        pageWidth * 0.885f,
                        pageHeight * 0.935f,
                        TextAlignment.CENTER
                    );

                    // 2. Training Center Name - Below Heading
                    canvas.ShowTextAligned(
                        new Paragraph(center.TrainingCenterName ?? "")
                            .SetFont(font)
                            .SetFontSize(15),
                        pageWidth / 2,
                        pageHeight * 0.620f,
                        TextAlignment.CENTER
                    );

                    // 3. Job Role - Below Center Address
                    canvas.ShowTextAligned(
                        new Paragraph(jobRoleTitle)
                            .SetFont(font)
                            .SetFontSize(15),
                        pageWidth / 2,
                        pageHeight * 0.325f,
                        TextAlignment.CENTER
                    );

                    canvas.Close();
                    pdf.Close();

                    return File(
                        memoryStream.ToArray(),
                        "application/pdf",
                        $"TrainingCenterCertificate_{center.Id}.pdf"
                    );
                }
            }
            catch (Exception ex)
            {
                // Add your existing logger here if available.
                return StatusCode(
                    500,
                    "Unable to generate certificate."
                );
            }
        }


        //initiate payment 

        private string GeneratePayUHash(
     string key,
     string txnid,
     string amount,
     string productInfo,
     string firstName,
     string email,
     string udf1 = "",
     string udf2 = "",
     string udf3 = "",
     string udf4 = "",
     string udf5 = "",
     string udf6 = "",
     string udf7 = "",
     string udf8 = "",
     string udf9 = "",
     string udf10 = "")
        {
            string salt = _configuration["PayU:Salt"];

            string hashString = string.Join("|", new[]
            {
        key, txnid, amount, productInfo,
        firstName, email,
        udf1, udf2, udf3, udf4, udf5,
        udf6, udf7, udf8, udf9, udf10,
        salt
    });

            using var sha512 = SHA512.Create();

            byte[] hashBytes = sha512.ComputeHash(
                Encoding.UTF8.GetBytes(hashString));

            return Convert.ToHexString(hashBytes).ToLowerInvariant();
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> InitiateTrainingCenterPayment(int id)
        {
            var email = User.Identity?.Name;

            if (string.IsNullOrWhiteSpace(email))
                return RedirectToAction("Login", "Account");

            email = email.Trim().ToLowerInvariant();

            var center = await _context.TrainingCenter
                .FirstOrDefaultAsync(x =>
                    x.Id == id &&
                    x.CreatedBy != null &&
                    x.CreatedBy.Trim().ToLower() == email);

            if (center == null)
                return NotFound("Training Center not found.");

            if (string.Equals(center.PaymentStatus, "Success",
                StringComparison.OrdinalIgnoreCase) && center.PaymentVerified)
            {
                TempData["msg"] = "Payment already completed.";

                return RedirectToAction("Payment", new { id });
            }

            var amount = await _context.AdminProjects
                .AsNoTracking()
                .Where(x => x.ProjectId == center.ProjectId && x.IsActive)
                .Select(x => (decimal?)x.CenterAmount)
                .FirstOrDefaultAsync();

            if (!amount.HasValue || amount.Value <= 0)
            {
                TempData["error"] = "Center amount is not configured.";
                return RedirectToAction("Payment", new { id });
            }

            string key = _configuration["PayU:Key"];
            string salt = _configuration["PayU:Salt"];
            string paymentUrl = _configuration["PayU:PaymentUrl"];

            if (string.IsNullOrWhiteSpace(key) ||
                string.IsNullOrWhiteSpace(salt) ||
                string.IsNullOrWhiteSpace(paymentUrl))
            {
                return BadRequest("PayU configuration is missing.");
            }

            string txnid = "TC" + Guid.NewGuid()
                .ToString("N").Substring(0, 20);

            string amountText = amount.Value.ToString(
                "0.00", CultureInfo.InvariantCulture);

            string productInfo = "Training Center Registration Fee";
            string firstName = "Training Partner";
            string udf1 = center.Id.ToString();

            string hash = GeneratePayUHash(
                key, txnid, amountText,
                productInfo, firstName, email, udf1);

            var parameters = new Dictionary<string, string>
            {
                ["key"] = key,
                ["txnid"] = txnid,
                ["amount"] = amountText,
                ["productinfo"] = productInfo,
                ["firstname"] = firstName,
                ["email"] = email,
                ["phone"] = "",

                ["udf1"] = udf1,
                ["udf2"] = "",
                ["udf3"] = "",
                ["udf4"] = "",
                ["udf5"] = "",
                ["udf6"] = "",
                ["udf7"] = "",
                ["udf8"] = "",
                ["udf9"] = "",
                ["udf10"] = "",

                ["surl"] = Url.Action(
                    nameof(PayUTrainingCenterResponse),
                    "TrainingCenter",
                    new { area = "TP" },
                    Request.Scheme),

                ["furl"] = Url.Action(
                    nameof(PayUTrainingCenterResponse),
                    "TrainingCenter",
                    new { area = "TP" },
                    Request.Scheme),

                ["hash"] = hash
            };

            // Save pending transaction before redirecting to PayU.
            center.PaymentAmount = amount.Value;
            center.PaymentTransactionId = txnid;
            center.PaymentReferenceId = null;
            center.PaymentStatus = "Pending";
            center.PaymentVerified = false;

            await _context.SaveChangesAsync();

            var checkoutModel = new PayUTrainerCheckoutViewModel
            {
                PaymentUrl = paymentUrl,
                Parameters = parameters
            };

            TempData["PayUParameters"] =
                System.Text.Json.JsonSerializer.Serialize(checkoutModel);

            return RedirectToAction(nameof(PayUTrainingCenterCheckout));
        }
        [HttpGet]
        public IActionResult PayUTrainingCenterCheckout()
        {
            var json = TempData["PayUParameters"] as string;

            if (string.IsNullOrWhiteSpace(json))
            {
                TempData["error"] = "Payment session expired.";
                return RedirectToAction("CenterList");
            }

            var model =
                System.Text.Json.JsonSerializer
                .Deserialize<PayUTrainerCheckoutViewModel>(json);

            if (model == null ||
                string.IsNullOrWhiteSpace(model.PaymentUrl) ||
                model.Parameters == null ||
                model.Parameters.Count == 0)
            {
                return BadRequest("Invalid payment details.");
            }

            return View("PayUTrainingCenterCheckout", model);
        }
        private bool IsValidTrainerPayUHash(IFormCollection form)
        {
            string salt = _configuration["PayU:Salt"];
            string key = _configuration["PayU:Key"];

            if (string.IsNullOrWhiteSpace(salt) ||
                string.IsNullOrWhiteSpace(key) ||
                string.IsNullOrWhiteSpace(form["hash"]))
                return false;

            string F(string name) => form[name].ToString();

            string hashString;

            if (!string.IsNullOrWhiteSpace(F("additionalCharges")))
            {
                hashString =
                    F("additionalCharges") + "|" +
                    salt + "|" +
                    F("status") + "||||||" +
                    F("udf5") + "|" +
                    F("udf4") + "|" +
                    F("udf3") + "|" +
                    F("udf2") + "|" +
                    F("udf1") + "|" +
                    F("email") + "|" +
                    F("firstname") + "|" +
                    F("productinfo") + "|" +
                    F("amount") + "|" +
                    F("txnid") + "|" +
                    key;
            }
            else
            {
                hashString =
                    salt + "|" +
                    F("status") + "||||||" +
                    F("udf5") + "|" +
                    F("udf4") + "|" +
                    F("udf3") + "|" +
                    F("udf2") + "|" +
                    F("udf1") + "|" +
                    F("email") + "|" +
                    F("firstname") + "|" +
                    F("productinfo") + "|" +
                    F("amount") + "|" +
                    F("txnid") + "|" +
                    key;
            }

            using var sha512 = SHA512.Create();

            var computed = Convert.ToHexString(
                sha512.ComputeHash(Encoding.UTF8.GetBytes(hashString)))
                .ToLowerInvariant();

            return CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(computed),
                Encoding.ASCII.GetBytes(F("hash").ToLowerInvariant()));
        }
        [AllowAnonymous]
        [HttpPost]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> PayUTrainingCenterResponse()
        {
            var form = await Request.ReadFormAsync();

            string txnid = form["txnid"].ToString();
            string status = form["status"].ToString();
            string referenceId = form["mihpayid"].ToString();

            if (string.IsNullOrWhiteSpace(status))
            {
                return BadRequest("Payment status missing.");
            }
            if (string.IsNullOrWhiteSpace(txnid))
                return BadRequest("Transaction ID missing.");

            var center = await _context.TrainingCenter
                .FirstOrDefaultAsync(x => x.PaymentTransactionId == txnid);

            if (center == null)
                return BadRequest("Training Center payment not found.");

            // Validate PayU response hash
            if (!IsValidTrainerPayUHash(form))
            {
                TempData["ErrorMessage"] =
                    "Payment could not be verified. Please contact support.";

                return RedirectToAction(
                    nameof(TrainingCenterPaymentError));
            }
            if (form["udf1"].ToString() != center.Id.ToString())
            {
                return BadRequest("Training Center mismatch.");
            }

            // Validate payment amount
            bool amountOk = decimal.TryParse(
                form["amount"],
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out decimal paidAmount)
                && center.PaymentAmount.HasValue
                && paidAmount == center.PaymentAmount.Value;

            if (!amountOk)
                return BadRequest("Payment amount mismatch.");

            // Prevent duplicate successful callback
            if (center.PaymentStatus == "Success" && center.PaymentVerified)
            {
                return RedirectToAction(
                    nameof(TrainingCenterPaymentResult),
                    new { txnid });
            }

            var currentUser = await _userManager.GetUserAsync(User);

            var trainingPartner = await _context.TPRegistrations
                .FirstOrDefaultAsync(x => x.ApplicationUserId == currentUser.Id);

            if (status.Equals("success",
                StringComparison.OrdinalIgnoreCase))
            {
                center.PaymentReferenceId = referenceId;
                center.PaymentStatus = "Success";
                center.PaymentDate = DateTime.Now;
                center.PaymentVerified = true;
                center.PaymentBy = trainingPartner.Id.ToString();
            }
            else
            {
                center.PaymentReferenceId = referenceId;

                center.PaymentStatus =
                    status.Equals("pending",
                        StringComparison.OrdinalIgnoreCase)
                        ? "Pending"
                        : "Failed";

                center.PaymentVerified = false;
            }

            await _context.SaveChangesAsync();

            return RedirectToAction(
                nameof(TrainingCenterPaymentResult),
                new { txnid });
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> TrainingCenterPaymentResult(string txnid)
        {
            if (string.IsNullOrWhiteSpace(txnid))
                return BadRequest("Transaction ID missing.");

            var center = await _context.TrainingCenter
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.PaymentTransactionId == txnid);

            if (center == null)
                return NotFound("Payment record not found.");

            ViewBag.PaymentStatus = center.PaymentStatus ?? "Pending";
            ViewBag.PaymentAmount = center.PaymentAmount ?? 0;
            ViewBag.TransactionId = center.PaymentTransactionId ?? "N/A";
            ViewBag.ReferenceId = center.PaymentReferenceId ?? "N/A";
            ViewBag.PaymentVerified = center.PaymentVerified;

            ViewBag.PaymentMessage =
                center.PaymentStatus == "Success" && center.PaymentVerified
                    ? "Payment completed successfully."
                    : center.PaymentStatus == "Failed"
                        ? "Payment failed. Please try again."
                        : "Payment is awaiting confirmation.";

            return View("PaymentResult");
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult TrainingCenterPaymentError()
        {
            ViewBag.PaymentStatus = "Pending";
            ViewBag.PaymentMessage = TempData["ErrorMessage"]?.ToString()
                ?? "Payment status could not be verified. Please contact support.";

            return View("PaymentResult");
        }
    }
}
