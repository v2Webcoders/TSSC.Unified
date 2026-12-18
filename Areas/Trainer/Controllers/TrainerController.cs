using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.EntityFrameworkCore;
using QUIZAPP;
using QUIZAPP.Models;
using QUIZAPP.Services;
using System.Configuration;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TSSC.Unified.Areas.Admin.Controllers;
using TSSC.Unified.Models;
using TSSC.Unified.Services;
using TSSC.Unified.ViewModel;

namespace TSSC.Unified.Areas.Trainer.Controllers
{
    [Area("Trainer")]
    public class TrainerController :Controller
    {
        private readonly ILogger<TrainerController> _logger;
        private readonly AppdbContext _context;
        private readonly UserManager<AppUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IWebHostEnvironment _environment;
        private readonly EmailService _emailService;
        private readonly IConfiguration _configuration;

        public TrainerController(
            ILogger<TrainerController> logger,
            AppdbContext context,
            UserManager<AppUser> userManager,
            RoleManager<IdentityRole> roleManager,
            IWebHostEnvironment environment,
            EmailService emailService, IConfiguration configuration)
        {
            _logger = logger;
            _context = context;
            _userManager = userManager;
            _roleManager = roleManager;
            _environment = environment;
            _emailService = emailService;
            _configuration = configuration;
        }
        private string GenerateRandomPassword(int length = 10)
        {
            const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
            const string lower = "abcdefghijkmnopqrstuvwxyz";
            const string numbers = "23456789";
            const string special = "@#$!";

            var random = new Random();

            var password =
                upper[random.Next(upper.Length)].ToString() +
                lower[random.Next(lower.Length)] +
                numbers[random.Next(numbers.Length)] +
                special[random.Next(special.Length)];

            const string all = upper + lower + numbers + special;

            for (int i = password.Length; i < length; i++)
            {
                password += all[random.Next(all.Length)];
            }

            return new string(password.OrderBy(x => random.Next()).ToArray());
        }
        [AllowAnonymous]
        [HttpGet]
        public IActionResult GetLocationByPincode(string pincode)
        {
            //if (string.IsNullOrWhiteSpace(pincode))
            //{
            //    return Json(new
            //    {
            //        success = false,
            //        message = "Pincode is required."
            //    });
            //}

            pincode = pincode.Trim();

            if (!System.Text.RegularExpressions.Regex.IsMatch(pincode, @"^\d{6}$"))
            {
                return Json(new
                {
                    success = false,
                    message = "Please enter a valid 6 digit pincode."
                });
            }

            var locations = (
                from city in _context.City
                join district in _context.District
                    on city.DistrictId equals district.Id
                join state in _context.State
                    on district.StateId equals state.Id
                where city.Pincode == pincode
                      && city.IsActive
                      && district.IsActive
                select new
                {
                    cityId = city.Id,
                    cityName = city.CityName,
                    districtId = district.Id,
                    districtName = district.DistrictName,
                    stateId = state.Id,
                    stateName = state.StateName,
                    pincode = city.Pincode
                }
            )
            .OrderBy(x => x.cityName)
            .ToList();

            if (!locations.Any())
            {
                return Json(new
                {
                    success = false,
                    message = "No location found for this pincode."
                });
            }

            return Json(new
            {
                success = true,
                locations = locations
            });
        }
        [AllowAnonymous]
        [HttpGet]
        public IActionResult GetDistricts(int stateId)
        {
            var districts = _context.District
                .Where(x => x.StateId == stateId && x.IsActive)
                .OrderBy(x => x.DistrictName)
                .Select(x => new
                {
                    id = x.Id,
                    name = x.DistrictName
                })
                .ToList();

            return Json(districts);
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult GetCities(int districtId)
        {
            var cities = _context.City
                .Where(x => x.DistrictId == districtId && x.IsActive)
                .OrderBy(x => x.CityName)
                .Select(x => new
                {
                    id = x.Id,
                    name = x.CityName,
                    pincode = x.Pincode
                })
                .ToList();

            return Json(cities);
        }
        [AllowAnonymous]
        [HttpGet]
        public IActionResult Registration()
        {
            var model = new TrainerRegistrationViewModel();
            model.JobRoleList = _context.JobRoles
            .Where(x => x.IsActive)
            .Select(x => new SelectListItem
            {
                Value = x.Id.ToString(),
                Text = x.JobRoleTitle
            })
            .ToList();
            //TP
            model.TPList = _context.TPRegistrations
    .AsNoTracking()
    .OrderBy(x => x.OrganizationName)
    .Select(x => new SelectListItem
    {
        Value = x.Id.ToString(),
        Text = x.OrganizationName
    })
    .ToList();
            // State
            model.StateList = _context.State
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.StateName
                })
                .ToList();
            // First row by default
            model.Qualifications.Add(new TrainerQualificationVM());
            model.Experiences.Add(new TrainerExperienceVM());

            return View(model);
        }
        private void LoadDropdowns(TrainerRegistrationViewModel model)
        {
            // Job Role
            model.JobRoleList = _context.JobRoles
                .Where(x => x.IsActive)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.JobRoleTitle
                })
                .ToList();
            //TP
            model.TPList =  _context.TPRegistrations
    .AsNoTracking()
    .OrderBy(x => x.OrganizationName)
    .Select(x => new SelectListItem
    {
        Value = x.Id.ToString(),
        Text = x.OrganizationName
    })
    .ToList();
            // State
            model.StateList = _context.State
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.StateName
                })
                .ToList();

            // District
            model.DistrictList = new List<SelectListItem>();

            if (model.StateId.HasValue)
            {
                model.DistrictList = _context.District
                    .Where(x =>
                        x.StateId == model.StateId.Value &&
                        x.IsActive)
                    .OrderBy(x => x.DistrictName)
                    .Select(x => new SelectListItem
                    {
                        Value = x.Id.ToString(),
                        Text = x.DistrictName
                    })
                    .ToList();
            }

            //// City
            //model.CityList = new List<SelectListItem>();

            //if (model.DistrictId.HasValue)
            //{
            //    model.CityList = _context.City
            //        .Where(x =>
            //            x.DistrictId == model.DistrictId.Value &&
            //            x.IsActive)
            //        .OrderBy(x => x.CityName)
            //        .Select(x => new SelectListItem
            //        {
            //            Value = x.Id.ToString(),
            //            Text = x.CityName
            //        })
            //        .ToList();
            //}
        }
        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Registration(TrainerRegistrationViewModel model)
        {
            bool isAjaxRequest = string.Equals(
    Request.Headers["X-Requested-With"].ToString(),
    "XMLHttpRequest",
    StringComparison.OrdinalIgnoreCase
);

            IActionResult ReturnValidationFailure()
            {
                if (isAjaxRequest)
                {
                    var errors = ModelState
                        .Where(x => x.Value?.Errors.Count > 0)
                        .SelectMany(x => x.Value!.Errors.Select(e => new
                        {
                            field = x.Key,
                            message = string.IsNullOrWhiteSpace(e.ErrorMessage)
                                ? "Invalid value."
                                : e.ErrorMessage
                        }))
                        .ToList();

                    return BadRequest(new
                    {
                        success = false,
                        errors
                    });
                }

                LoadDropdowns(model);
                return View(model);
            }
            // =====================================================
            // 1. VALIDATE EMAIL
            // =====================================================

            var normalizedEmail = model.Email?.Trim().ToLowerInvariant();

            if (string.IsNullOrWhiteSpace(normalizedEmail))
            {
                ModelState.AddModelError(
                    nameof(model.Email),
                    "Email is required."
                );
            }
            else
            {
                var emailExists = await _context.TrainerRegistration
                    .AnyAsync(x =>
                        x.Email != null &&
                        x.Email.Trim().ToLower() == normalizedEmail);

                if (emailExists)
                {
                    ModelState.AddModelError(
                        nameof(model.Email),
                        "This email is already registered."
                    );
                }
            }
            //added in 01dec2026
            // SIDH Validation
            if (model.SIDHApplied != "Yes")
            {
                ModelState.AddModelError(
                    nameof(model.SIDHApplied),
                    "Applying for a Training Request on SIDH is mandatory."
                );
            }
            if (model.Qualifications == null || !model.Qualifications.Any())
            {
                ModelState.AddModelError(
                    nameof(model.Qualifications),
                    "At least one Qualification is required."
                );
            }

            if (model.Experiences == null || !model.Experiences.Any())
            {
                ModelState.AddModelError(
                    nameof(model.Experiences),
                    "At least one Experience is required."
                );
            }
            bool isExistingRegistration = string.Equals(
    model.RegistrationType,
    "Existing",
    StringComparison.OrdinalIgnoreCase
);

            if (isExistingRegistration)
            {
                if (string.IsNullOrWhiteSpace(model.OldCertificateNo))
                {
                    ModelState.AddModelError(
                        nameof(model.OldCertificateNo),
                        "Old Certificate Number is required."
                    );
                }

                if (model.OldCertificateFile == null ||
                    model.OldCertificateFile.Length == 0)
                {
                    ModelState.AddModelError(
                        nameof(model.OldCertificateFile),
                        "Please upload your old certificate."
                    );
                }
                else
                {
                    var extension = Path.GetExtension(
                        model.OldCertificateFile.FileName
                    ).ToLowerInvariant();

                    if (extension != ".pdf")
                        ModelState.AddModelError(
                            nameof(model.OldCertificateFile),
                            "Only PDF files are allowed."
                        );

                    if (model.OldCertificateFile.Length > 5 * 1024 * 1024)
                        ModelState.AddModelError(
                            nameof(model.OldCertificateFile),
                            "File size must not exceed 5 MB."
                        );
                }
            }
            else
            {
                model.OldCertificateNo = null;
            }
            // Photograph Validation
            if (model.PersonImageFile != null &&
                model.PersonImageFile.Length > 0)
            {
                var extension = Path.GetExtension(
                    model.PersonImageFile.FileName
                ).ToLowerInvariant();

                if (!new[] { ".jpg", ".jpeg", ".png" }.Contains(extension))
                {
                    ModelState.AddModelError(
                        nameof(model.PersonImageFile),
                        "Only JPG, JPEG and PNG images are allowed."
                    );
                }

                if (model.PersonImageFile.Length > 5 * 1024 * 1024)
                {
                    ModelState.AddModelError(
                        nameof(model.PersonImageFile),
                        "Image size must not exceed 5 MB."
                    );
                }
            }

            //for email verification

            var emailOtp = model.Email?.Trim().ToLowerInvariant();

            bool isEmailVerified = await _context.EmailOtpVerifications
                .AnyAsync(x =>
                    x.Email == emailOtp &&
                    x.IsVerified &&
                    x.ExpiryTime >= DateTime.Now);

            if (!isEmailVerified)
            {
                ModelState.AddModelError(
                    nameof(model.Email),
                    "Please verify your email address before registration."
                );
            }
            //added in 01dec2026


            if (!ModelState.IsValid)
            {
                //LoadDropdowns(model);
                //return View(model);

                return ReturnValidationFailure();
            }


            // =====================================================
            // 2. PREPARE LOGIN CREDENTIALS
            // =====================================================

            var email = normalizedEmail!;

            var generatedPassword = GenerateRandomPassword();


            // =====================================================
            // 3. START TRANSACTION
            // =====================================================

            using var transaction =
                await _context.Database.BeginTransactionAsync();

            var uploadedFiles = new List<string>();

            try
            {
                // =====================================================
                // 4. CREATE TRAINER LOGIN ACCOUNT
                // =====================================================

             var user = new AppUser
{
    UserName = email,
    Email = email,
    Name = model.CandidateName,
    MobileNo = model.Mobile,
    UserRole = "Trainer",
    EmailConfirmed = true,
    CreatedOn = DateTime.Now,
    Password= generatedPassword
             };

                var userResult = await _userManager.CreateAsync(
                    user,
                    generatedPassword
                );

                if (!userResult.Succeeded)
                {
                    foreach (var error in userResult.Errors)
                    {
                        ModelState.AddModelError(
                            string.Empty,
                            error.Description
                        );
                    }

                    await transaction.RollbackAsync();

                    //LoadDropdowns(model);
                    //return View(model);

                    return ReturnValidationFailure();
                }


                // =====================================================
                // 5. TRAINER ROLE
                // =====================================================

                if (!await _roleManager.RoleExistsAsync("Trainer"))
                {
                    var createRoleResult =
                        await _roleManager.CreateAsync(
                            new IdentityRole("Trainer")
                        );

                    if (!createRoleResult.Succeeded)
                    {
                        foreach (var error in createRoleResult.Errors)
                        {
                            ModelState.AddModelError(
                                string.Empty,
                                error.Description
                            );
                        }

                        await transaction.RollbackAsync();

                        //LoadDropdowns(model);
                        //return View(model);

                        return ReturnValidationFailure();
                    }
                }

                var roleResult =
                    await _userManager.AddToRoleAsync(
                        user,
                        "Trainer"
                    );

                if (!roleResult.Succeeded)
                {
                    foreach (var error in roleResult.Errors)
                    {
                        ModelState.AddModelError(
                            string.Empty,
                            error.Description
                        );
                    }

                    await transaction.RollbackAsync();

                    //LoadDropdowns(model);
                    // return View(model);

                    return ReturnValidationFailure();
                }


                // =====================================================
                // 6. MAIN REGISTRATION
                // =====================================================

                var registration = new TrainerRegistration
                {
                    EmailOtpVerify = isEmailVerified,
                    RegistrationMode = "Online",
                    //   new added in 01dec2026 
                    RegistrationType = model.RegistrationType,
                    RegistrantType = model.RegistrantType,
                    TRID = model.TRID,
                    ARID = model.ARID,
                    RegistrationPurpose = model.RegistrationPurpose,
                    OldCertificateNo = isExistingRegistration
    ? model.OldCertificateNo?.Trim()
    : null,
                    AadhaarCardNo = model.AadhaarCardNo?.Trim(),

                    TPType = model.TPType,

                    TPId = model.TPType == "TP"
    ? model.TPId
    : null,

                    OtherTPName = model.TPType == "Others"
    ? model.OtherTPName?.Trim()
    : null,
                    // SIDHPortalRegistered = model.SIDHPortalRegistered,
                    //   new added in 01dec2026 
                    CandidateName = model.CandidateName,
                    DateOfBirth = model.DateOfBirth,
                    Gender = model.Gender,

                    JobRoleId = model.JobRoleId,
                   // TPId = model.TPId,


                    SPOCName = model.SPOCName,
                    SIDHApplied = model.SIDHApplied,
                    Scheme = model.Scheme,

                    Address = model.Address,
                    StateId = model.StateId,
                    DistrictId = model.DistrictId,
                    City = model.City,
                    Pincode = model.Pincode,

                    Email = email,
                    Mobile = model.Mobile,
                    MobileVerified = model.MobileVerified,

                    ReferenceName = model.ReferenceName,
                    ReferenceDesignation = model.ReferenceDesignation,
                    ReferenceOrganization = model.ReferenceOrganization,
                    ReferenceEmail = model.ReferenceEmail,
                    ReferenceMobile = model.ReferenceMobile,

                    TermsAccepted = model.TermsAccepted,
                    AuthenticityAccepted = model.AuthenticityAccepted,

                    DeclarationDate = DateTime.Now,
                    Status = "Pending",
                    CreatedDate = DateTime.Now,

                    EmailVerified = true,
                    SIDHPortalRegistered = model.SIDHPortalRegistered ?? false

                };

                _context.TrainerRegistration.Add(registration);

                await _context.SaveChangesAsync();


                // =====================================================
                // 7. REGISTRATION NUMBER
                // =====================================================

                registration.RegistrationNo =
                    $"TRN-{DateTime.Now:yyyy}-{registration.Id:D6}";

                await _context.SaveChangesAsync();


                // =====================================================
                // 3. CREATE UPLOAD FOLDER
                // =====================================================

                string uploadFolder = Path.Combine(
                    _environment.WebRootPath,
                    "uploads",
                    "trainer-registration",
                    registration.Id.ToString()
                );

                if (!Directory.Exists(uploadFolder))
                {
                    Directory.CreateDirectory(uploadFolder);
                }

                // OLD CERTIFICATE UPLOAD

                if (isExistingRegistration &&
                    model.OldCertificateFile != null &&
                    model.OldCertificateFile.Length > 0)
                {
                    registration.OldCertificateFilePath =
                        await SavePdfFile(
                            model.OldCertificateFile,
                            uploadFolder,
                            uploadedFiles
                        );
                }
                // =====================================================
                // 4. AADHAAR
                // =====================================================

                //if (model.AadhaarFile != null &&
                //    model.AadhaarFile.Length > 0)
                //{
                //    string filePath = await SavePdfFile(
                //        model.AadhaarFile,
                //        uploadFolder,
                //        uploadedFiles
                //    );

                //    _context.TrainerRegistrationDocument.Add(
                //        new TrainerRegistrationDocument
                //        {
                //            TrainerRegistrationId = registration.Id,

                //            DocumentType = "Aadhaar",

                //            FileName = Path.GetFileName(
                //                model.AadhaarFile.FileName
                //            ),

                //            FilePath = filePath,

                //            ContentType =
                //                model.AadhaarFile.ContentType,

                //            FileSize =
                //                model.AadhaarFile.Length,

                //            VerificationStatus = "Pending",

                //            CreatedDate = DateTime.Now
                //        }
                //    );
                //}


                // =====================================================
                // 5. PAN CARD
                // =====================================================

                //if (model.PanCardFile != null &&
                //    model.PanCardFile.Length > 0)
                //{
                //    string filePath = await SavePdfFile(
                //        model.PanCardFile,
                //        uploadFolder,
                //        uploadedFiles
                //    );

                //    _context.TrainerRegistrationDocument.Add(
                //        new TrainerRegistrationDocument
                //        {
                //            TrainerRegistrationId = registration.Id,

                //            DocumentType = "PAN",

                //            FileName = Path.GetFileName(
                //                model.PanCardFile.FileName
                //            ),

                //            FilePath = filePath,

                //            ContentType =
                //                model.PanCardFile.ContentType,

                //            FileSize =
                //                model.PanCardFile.Length,

                //            VerificationStatus = "Pending",

                //            CreatedDate = DateTime.Now
                //        }
                //    );
                //}

                // =====================================
                // PHOTOGRAPH UPLOAD
                // =====================================

                if (model.PersonImageFile != null &&
                    model.PersonImageFile.Length > 0)
                {
                    string extension = Path.GetExtension(
                        model.PersonImageFile.FileName
                    ).ToLowerInvariant();

                    string imageFileName =
                        $"Photograph_{Guid.NewGuid():N}{extension}";

                    // Physical file path
                    string imagePhysicalPath = Path.Combine(
                        uploadFolder,
                        imageFileName
                    );

                    // Save image in server folder
                    using (var stream = new FileStream(
                        imagePhysicalPath,
                        FileMode.Create))
                    {
                        await model.PersonImageFile.CopyToAsync(stream);
                    }

                    uploadedFiles.Add(imagePhysicalPath);

                    // Save relative path in database
                    registration.PersonImage = Path.Combine(
                        "uploads",
                        "trainer-registration",
                        registration.Id.ToString(),
                        imageFileName
                    ).Replace("\\", "/");
                }

                // =====================================================
                // 6. QUALIFICATIONS
                // =====================================================

                if (model.Qualifications != null)
                {
                    foreach (var item in model.Qualifications)
                    {
                        // Ignore completely empty row
                        if (string.IsNullOrWhiteSpace(item.Qualification) &&
                            string.IsNullOrWhiteSpace(item.Board) &&
                            string.IsNullOrWhiteSpace(item.PassingYear) &&
                            string.IsNullOrWhiteSpace(item.PercentageOrCGPA) &&
                            item.File == null)
                        {
                            continue;
                        }

                        string? fileName = null;
                        string? filePath = null;


                        // Qualification PDF
                        if (item.File != null &&
                            item.File.Length > 0)
                        {
                            filePath = await SavePdfFile(
                                item.File,
                                uploadFolder,
                                uploadedFiles
                            );

                            fileName = Path.GetFileName(
                                item.File.FileName
                            );
                        }


                        var qualification =
                            new TrainerRegistrationQualification
                            {
                                TrainerRegistrationId =
                                    registration.Id,

                                Qualification =
                                    item.Qualification,

                                Board =
                                    item.Board,

                                PassingYear =
                                    item.PassingYear,

                                PercentageOrCGPA =
                                    item.PercentageOrCGPA,

                                FileName =
                                    fileName,

                                FilePath =
                                    filePath,

                                CreatedDate =
                                    DateTime.Now
                            };

                        _context.TrainerRegistrationQualification
                            .Add(qualification);
                    }
                }


                // =====================================================
                // 7. EXPERIENCES
                // =====================================================

                if (model.Experiences != null)
                {
                    foreach (var item in model.Experiences)
                    {
                        // Ignore completely empty row
                        if (string.IsNullOrWhiteSpace(item.OrganizationName) &&
                            string.IsNullOrWhiteSpace(item.Designation) &&
                            item.FromDate == null &&
                            item.ToDate == null &&
                            string.IsNullOrWhiteSpace(item.Duration) &&
                            item.File == null)
                        {
                            continue;
                        }

                        string? fileName = null;
                        string? filePath = null;


                        // Experience PDF
                        if (item.File != null &&
                            item.File.Length > 0)
                        {
                            filePath = await SavePdfFile(
                                item.File,
                                uploadFolder,
                                uploadedFiles
                            );

                            fileName = Path.GetFileName(
                                item.File.FileName
                            );
                        }


                        var experience =
                            new TrainerRegistrationExperience
                            {
                                TrainerRegistrationId = registration.Id,

                                OrganizationName = item.OrganizationName,

                                Designation = item.Designation,

                                FromDate =item.FromDate,

                                ToDate = item.ToDate,

                                Duration = item.Duration,

                                FileName = fileName,

                                FilePath = filePath,

                                CreatedDate = DateTime.Now
                            };

                        _context.TrainerRegistrationExperience
                            .Add(experience);
                    }
                }

                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                //Email 1  --------------------------------------------------------------------
                try
                {
                    string templatePath = Path.Combine(
                        _environment.WebRootPath,
                        "EmailTemplates",
                        "TrainerRegistrationSubmitted.html"
                    );

                    string baseUrl = $"{Request.Scheme}://{Request.Host}";

                    var replacements = new Dictionary<string, string>
    {
        { "BaseUrl", baseUrl },
        { "Name", model.CandidateName }
    };

                    string result = await _emailService.SendEmailAsync(
                        email,
                        "Trainer Registration Successfully Submitted - TSSC",
                        templatePath,
                        replacements
                    );

                    if (result != "True")
                    {
                        _logger.LogError(
                            "Trainer registration confirmation email failed for {Email}. Error: {Error}",
                            email,
                            result
                        );
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Unable to send trainer registration confirmation email to {Email}",
                        email
                    );
                }
                //Email 2  --------------------------------------------------------------------
                try
                {
                    string templatePath = Path.Combine(
                        _environment.WebRootPath,
                        "EmailTemplates",
                        "TrainerCredentials.html"
                    );

                    string baseUrl = $"{Request.Scheme}://{Request.Host}";

                    var replacements = new Dictionary<string, string>
                {
                    { "BaseUrl", baseUrl },
                    { "Name", model.CandidateName },
                    { "Username", email },
                    { "Password", generatedPassword }
                };

                    string result = await _emailService.SendEmailAsync(
                        email,
                        "Welcome to TSSC - Trainer Account Created",
                        templatePath,
                        replacements
                    );

                    if (result != "True")
                    {
                        _logger.LogError(
                            "Trainer credentials email failed for {Email}. Error: {Error}",
                            email,
                            result
                        );
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Unable to send trainer credentials email to {Email}",
                        email
                    );
                }

                // =====================================================
                // 10. SUCCESS
                // =====================================================

                TempData["msg"] =
                    $"Registration submitted successfully. " +
                    $"Registration No: {registration.RegistrationNo}";

                if (isAjaxRequest)
                {
                    return Json(new
                    {
                        success = true,
                        redirectUrl = Url.Action(
                            nameof(Registration),
                            "Trainer",
                            new { area = "Trainer" }
                        )
                    });
                }

                return RedirectToAction(nameof(Registration));
            }
            catch (Exception ex)
            {
                // Rollback database transaction
                await transaction.RollbackAsync();


                // Delete already uploaded files
                foreach (var file in uploadedFiles)
                {
                    try
                    {
                        if (System.IO.File.Exists(file))
                        {
                            System.IO.File.Delete(file);
                        }
                    }
                    catch
                    {
                        // Ignore cleanup error
                    }
                }


                _logger.LogError(
                    ex,
                    "Trainer registration failed."
                );


                ModelState.AddModelError(
                    "",
                    "Something went wrong while submitting the registration."
                );

                return ReturnValidationFailure();
                //LoadDropdowns(model);

                //return View(model);
            }
        }
        private async Task<string> SavePdfFile( IFormFile file,string uploadFolder,List<string> uploadedFiles)
        {
            // =====================================================
            // MAX FILE SIZE = 5 MB
            // =====================================================

            const long maxFileSize = 5 * 1024 * 1024;

            if (file.Length > maxFileSize)
            {
                throw new Exception(
                    $"File '{file.FileName}' cannot be larger than 5 MB."
                );
            }

            string extension =
                Path.GetExtension(file.FileName)
                    .ToLowerInvariant();

            if (extension != ".pdf")
            {
                throw new Exception(
                    $"Only PDF files are allowed. " +
                    $"Invalid file: {file.FileName}"
                );
            }

            string uniqueFileName =
                $"{Guid.NewGuid():N}.pdf";

            string physicalPath =
                Path.Combine(
                    uploadFolder,
                    uniqueFileName
                );

            await using (var stream = new FileStream(
                physicalPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None))
            {
                await file.CopyToAsync(stream);
            }
            uploadedFiles.Add(physicalPath);

            return
                $"/uploads/trainer-registration/" +
                $"{Path.GetFileName(uploadFolder)}/" +
                $"{uniqueFileName}";
        }

        [HttpGet]
        public async Task<IActionResult> MyApplication()
        {
            var email = User.Identity?.Name;

            if (string.IsNullOrWhiteSpace(email))
            {
                return RedirectToAction("Login", "Account");
            }

            email = email.Trim().ToLower();

            // Logged-in trainer
            var trainer = await _context.TrainerRegistration
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Email != null &&
                    x.Email.Trim().ToLower() == email);

            if (trainer == null)
            {
                return NotFound("Trainer application not found.");
            }

            // ================================
            // Dropdown / Master Names
            // ================================

            var jobRoleName = await _context.JobRoles
                .AsNoTracking()
                .Where(x => x.Id == trainer.JobRoleId)
                .Select(x => x.JobRoleTitle)
                .FirstOrDefaultAsync();

            var stateName = trainer.StateId.HasValue
                ? await _context.State
                    .AsNoTracking()
                    .Where(x => x.Id == trainer.StateId.Value)
                    .Select(x => x.StateName)
                    .FirstOrDefaultAsync()
                : null;

            var districtName = trainer.DistrictId.HasValue
                ? await _context.District
                    .AsNoTracking()
                    .Where(x => x.Id == trainer.DistrictId.Value)
                    .Select(x => x.DistrictName)
                    .FirstOrDefaultAsync()
                : null;

            var cityName = string.IsNullOrWhiteSpace(trainer.City)
     ? null
     : trainer.City.Trim();


            // ================================
            // Child Tables
            // ================================

            var qualifications = await _context.TrainerRegistrationQualification
                .AsNoTracking()
                .Where(x => x.TrainerRegistrationId == trainer.Id)
                .OrderBy(x => x.Id)
                .ToListAsync();

            var experiences = await _context.TrainerRegistrationExperience
                .AsNoTracking()
                .Where(x => x.TrainerRegistrationId == trainer.Id)
                .OrderBy(x => x.Id)
                .ToListAsync();

            var documents = await _context.TrainerRegistrationDocument
                .AsNoTracking()
                .Where(x => x.TrainerRegistrationId == trainer.Id)
                .OrderBy(x => x.Id)
                .ToListAsync();


            // ================================
            // Existing ViewModel
            // ================================

            var model = new TrainerRegistrationViewModel
            {
                AadhaarCardNo=trainer.AadhaarCardNo,
                PersonImage=trainer.PersonImage,
                CandidateName = trainer.CandidateName,
                DateOfBirth = trainer.DateOfBirth,
                Gender = trainer.Gender,

                JobRoleId = trainer.JobRoleId,
                TPId = trainer.TPId,
                SPOCName = trainer.SPOCName,
                SIDHApplied = trainer.SIDHApplied,
                Scheme = trainer.Scheme,

                Address = trainer.Address,
                StateId = trainer.StateId,
                DistrictId = trainer.DistrictId,
                City = trainer.City,
                Pincode = trainer.Pincode,

                Email = trainer.Email ?? "",
                Mobile = trainer.Mobile ?? "",
                MobileVerified = trainer.MobileVerified,

                ReferenceName = trainer.ReferenceName,
                ReferenceDesignation = trainer.ReferenceDesignation,
                ReferenceOrganization = trainer.ReferenceOrganization,
                ReferenceEmail = trainer.ReferenceEmail,
                ReferenceMobile = trainer.ReferenceMobile
            };


            // ================================
            // ViewBag Display Data
            // ================================

            ViewBag.RegistrationNo = trainer.RegistrationNo;
            ViewBag.RegistrationMode = trainer.RegistrationMode;
            ViewBag.Status = trainer.Status;
            ViewBag.Remarks = trainer.Remarks;
            ViewBag.EmailVerified = trainer.EmailVerified;
            ViewBag.CreatedDate = trainer.CreatedDate;

            ViewBag.JobRoleName = jobRoleName;
            ViewBag.StateName = stateName;
            ViewBag.DistrictName = districtName;
            ViewBag.CityName = cityName;

            ViewBag.Qualifications = qualifications;
            ViewBag.Experiences = experiences;
            ViewBag.Documents = documents;

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> ApplicationStatus()
        {
            var email = User.Identity?.Name;

            if (string.IsNullOrWhiteSpace(email))
            {
                return RedirectToAction("Login", "Account");
            }

            email = email.Trim();

            var trainer = await _context.TrainerRegistration
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Email != null &&
                    x.Email.Trim().ToLower() == email.ToLower());

            if (trainer == null)
            {
                return NotFound("Trainer application not found.");
            }

            var jobRoleName = await _context.JobRoles
                .AsNoTracking()
                .Where(x => x.Id == trainer.JobRoleId)
                .Select(x => x.JobRoleTitle)
                .FirstOrDefaultAsync();

            var screening = await _context.ScreeningSchedule
                .AsNoTracking()
                .Where(x => x.TrainerRegistrationId == trainer.Id)
                .OrderByDescending(x => x.Id)
                .FirstOrDefaultAsync();

            // Get trainer's latest assigned batch
            var batchMapping = await _context.BatchMasterTrainers
                .AsNoTracking()
                .Include(x => x.Batch)
                .Where(x => x.TrainerRegistrationId == trainer.Id)
                .OrderByDescending(x => x.Id)
                .FirstOrDefaultAsync();

            var batch = batchMapping?.Batch;

            bool paymentSubmitted =
                string.Equals(
                    trainer.PaymentStatus?.Trim(),
                    "Success",
                    StringComparison.OrdinalIgnoreCase);

            bool paymentVerified = trainer.PaymentVerified;

            bool financeApproved = trainer.FinanceApproved;

            // Trainer information
            ViewBag.TrainerName = trainer.CandidateName;
            ViewBag.RegistrationNo = trainer.RegistrationNo;
            ViewBag.RegistrationDate = trainer.CreatedDate;
            ViewBag.RegistrationStatus = trainer.Status;
            ViewBag.IsActive = trainer.IsActive;
            ViewBag.CertificateUploaded = trainer.CertificateUploaded;
            ViewBag.CertificateFileName = trainer.CertificateFileName;

            ViewBag.JobRole = jobRoleName ?? "-";

            // Payment information
            ViewBag.PaymentPaid = paymentSubmitted;
            ViewBag.PaymentVerified = paymentVerified;
            ViewBag.FinanceApproved = financeApproved;

            ViewBag.PaymentCompleted =
                paymentSubmitted &&
                paymentVerified &&
                financeApproved;

            // Batch information
            bool batchAssigned = batch != null;

            ViewBag.BatchAssigned = batchAssigned;
            ViewBag.BatchCode = batch?.BatchCode ?? "-";
            ViewBag.BatchName = batch?.BatchName ?? "-";

            // Domain dates
            ViewBag.DomainStartDate = batch?.DomainStartDate;
            ViewBag.DomainEndDate = batch?.DomainEndDate;

            // Platform dates
            ViewBag.PlatformStartDate = batch?.PlatformStartDate;
            ViewBag.PlatformEndDate = batch?.PlatformEndDate;


            var trainerInvoice = await _context.TrainerInvoices
    .AsNoTracking()
    .FirstOrDefaultAsync(x =>
        x.TrainerRegistrationId == trainer.Id);

            ViewBag.TrainerInvoiceId = trainerInvoice?.Id;
            // Individual agency result statuses
            bool domainResultUploaded =
                batch != null && batch.DomainResultUploaded;

            bool platformResultUploaded =
                batch != null && batch.PlatformResultUploaded;

            ViewBag.DomainResultUploaded = domainResultUploaded;
            ViewBag.PlatformResultUploaded = platformResultUploaded;

            // Final result is complete only when both agencies upload
            bool resultUploaded =
                domainResultUploaded &&
                platformResultUploaded;

            ViewBag.ResultUploaded = resultUploaded;

            // Certificate request information
            ViewBag.RaiseReq = trainer.RaiseReq;

            if (screening != null)
            {
                ViewBag.ScreeningStatus =
                    string.IsNullOrWhiteSpace(screening.Status)
                        ? "Scheduled"
                        : screening.Status;

                if (string.Equals(
                        screening.Status,
                        "Success",
                        StringComparison.OrdinalIgnoreCase))
                {
                    if (!paymentSubmitted)
                    {
                        ViewBag.PaymentStatus = "Payment Pending";
                    }
                    else if (!paymentVerified)
                    {
                        ViewBag.PaymentStatus = "Verification Pending";
                    }
                    else if (!financeApproved)
                    {
                        ViewBag.PaymentStatus = "Finance Approval Pending";
                    }
                    else
                    {
                        ViewBag.PaymentStatus = "Completed";
                    }
                }
                else
                {
                    ViewBag.PaymentStatus = "Not Applicable";
                }

                return View(new ScreeningScheduleVM
                {
                    TrainerRegistrationId = screening.TrainerRegistrationId,
                    ScreeningDate = screening.ScreeningDate,
                    StartTime = screening.StartTime,
                    EndTime = screening.EndTime,
                    ScreeningMode = screening.ScreeningMode,
                    Location = screening.Location,
                    MeetingLink = screening.MeetingLink,
                    Remarks = screening.Remarks
                });
            }

            ViewBag.ScreeningStatus = "Awaiting Schedule";
            ViewBag.PaymentStatus = "Not Applicable";

            return View(new ScreeningScheduleVM
            {
                TrainerRegistrationId = trainer.Id
            });
        }


        //[HttpGet]
        //public async Task<IActionResult> Payment()
        //{
        //    var email = User.Identity?.Name;

        //    if (string.IsNullOrWhiteSpace(email))
        //        return RedirectToAction("Login", "Account");

        //    email = email.Trim().ToLower();

        //    var trainer = await _context.TrainerRegistration
        //        .FirstOrDefaultAsync(x =>
        //            x.Email != null &&
        //            x.Email.Trim().ToLower() == email);

        //    if (trainer == null)
        //        return NotFound("Trainer application not found.");

        //    var screening = await _context.ScreeningSchedule
        //        .Where(x => x.TrainerRegistrationId == trainer.Id)
        //        .OrderByDescending(x => x.Id)
        //        .FirstOrDefaultAsync();

        //    // Payment only after screening success
        //    if (screening == null ||
        //        !string.Equals(
        //            screening.Status,
        //            "Success",
        //            StringComparison.OrdinalIgnoreCase))
        //    {
        //        TempData["error"] =
        //            "Payment is available only after successful screening.";

        //        return RedirectToAction(nameof(ApplicationStatus));
        //    }

        //    // Already paid
        //    if (trainer.PaymentStatus == "Success" &&
        //        trainer.PaymentVerified)
        //    {
        //        return RedirectToAction(nameof(ApplicationStatus));
        //    }

        //    ViewBag.TrainerName = trainer.CandidateName;
        //    ViewBag.RegistrationNo = trainer.RegistrationNo;
        //    ViewBag.PaymentStatus = trainer.PaymentStatus ?? "Pending";

        //    return View();
        //}


        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> CompletePayment()
        //{
        //    var email = User.Identity?.Name;

        //    if (string.IsNullOrWhiteSpace(email))
        //        return RedirectToAction("Login", "Account");

        //    email = email.Trim().ToLower();

        //    var trainer = await _context.TrainerRegistration
        //        .FirstOrDefaultAsync(x =>
        //            x.Email != null &&
        //            x.Email.Trim().ToLower() == email);

        //    if (trainer == null)
        //        return NotFound("Trainer application not found.");

        //    var screening = await _context.ScreeningSchedule
        //        .Where(x => x.TrainerRegistrationId == trainer.Id)
        //        .OrderByDescending(x => x.Id)
        //        .FirstOrDefaultAsync();

        //    if (screening == null ||
        //        !string.Equals(
        //            screening.Status,
        //            "Success",
        //            StringComparison.OrdinalIgnoreCase))
        //    {
        //        TempData["error"] =
        //            "Payment cannot be completed before screening success.";

        //        return RedirectToAction(nameof(ApplicationStatus));
        //    }

        //    // Mock payment success
        //    trainer.PaymentStatus = "Success";
        //    trainer.PaymentDate = DateTime.Now;
        //    trainer.PaymentVerified = false;
        //    trainer.UpdatedDate = DateTime.Now;

        //    await _context.SaveChangesAsync();

        //    TempData["msg"] = "Payment completed successfully.";

        //    return RedirectToAction(nameof(ApplicationStatus));
        //}



      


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
            string hashString = string.Join("|", new[]
            {
        key, txnid, amount, productInfo,
        firstName, email,
        udf1, udf2, udf3, udf4, udf5,
        udf6, udf7, udf8, udf9, udf10,
        _configuration["PayU:Salt"]
    });

            using (var sha512 = SHA512.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(hashString);
                byte[] hashBytes = sha512.ComputeHash(bytes);

                return Convert.ToHexString(hashBytes).ToLowerInvariant();
            }
        }



        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> InitiateTrainerPayment()
        {
            // 1. Get logged-in trainer email
            var email = User.Identity?.Name;

            if (string.IsNullOrWhiteSpace(email))
                return RedirectToAction("Login", "Account");

            email = email.Trim().ToLowerInvariant();

            // 2. Get trainer registration
            var trainer = await _context.TrainerRegistration
                .FirstOrDefaultAsync(x =>
                    x.Email != null &&
                    x.Email.Trim().ToLower() == email);

            if (trainer == null)
                return NotFound("Trainer registration not found.");

            // 3. Check registration approval
            if (!string.Equals(
                trainer.Status, "Approved",
                StringComparison.OrdinalIgnoreCase))
            {
                TempData["error"] = "Your registration is not approved.";
                return RedirectToAction(nameof(ApplicationStatus));
            }

            // 4. Check existing payment
            if (string.Equals(
                trainer.PaymentStatus, "Success",
                StringComparison.OrdinalIgnoreCase))
            {
                TempData["msg"] = "Payment already completed.";
                return RedirectToAction(nameof(ApplicationStatus));
            }

            // 5. Check screening status
            var screeningSuccess = await _context.ScreeningSchedule
                .AnyAsync(x =>
                    x.TrainerRegistrationId == trainer.Id &&
                    x.Status == "Success");

            if (!screeningSuccess)
            {
                TempData["error"] = "Successful screening is required.";
                return RedirectToAction(nameof(ApplicationStatus));
            }

            // 6. Calculate registration amount if not already saved
            if (!trainer.RegistrationAmount.HasValue ||
                trainer.RegistrationAmount.Value <= 0)
            {
                var jobRole = await _context.JobRoles
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == trainer.JobRoleId);

                if (jobRole == null ||
                    string.IsNullOrWhiteSpace(jobRole.JobRoleCategory))
                {
                    TempData["ErrorMessage"] = "Job Role category not found.";
                    return RedirectToAction(nameof(PaymentResponseError));
                }

                //string purpose =
                //    string.Equals(
                //        trainer.RegistrationType,
                //        "New",
                //        StringComparison.OrdinalIgnoreCase)
                //    ? "NA"
                //    : trainer.RegistrationPurpose?.Trim() ?? "";
                string purpose = trainer.RegistrationPurpose?.Trim() ?? "";

                if (string.Equals(
                    trainer.RegistrationType,
                    "New",
                    StringComparison.OrdinalIgnoreCase))
                {
                    purpose = "NA";
                }
                else if (string.Equals(
                    purpose,
                    "JobRoleUpgrade",
                    StringComparison.OrdinalIgnoreCase))
                {
                    purpose = "QP Addition";
                }
                else if (string.Equals(
                    purpose,
                    "CertificateRenewal",
                    StringComparison.OrdinalIgnoreCase))
                {
                    purpose = "Renewal";
                }

                var amount = await _context.RegistrationFeeMaster
                    .AsNoTracking()
                    .Where(x =>
                        x.RegistrantCategory == trainer.RegistrantType &&
                        x.RegistrationType == trainer.RegistrationType &&
                        x.RegistrationPurpose == purpose &&
                        x.JobRoleCategory == jobRole.JobRoleCategory &&
                        x.IsActive)
                    .Select(x => (decimal?)x.Amount)
                    .SingleOrDefaultAsync();

                if (!amount.HasValue || amount.Value <= 0)
                {
                    TempData["ErrorMessage"] =
                        "Registration fee not configured in RegistrationFeeMaster.";

                    return RedirectToAction(nameof(PaymentResponseError));
                }

                trainer.RegistrationAmount = amount.Value;

                await _context.SaveChangesAsync();
            }

            // 7. PayU configuration
            string key = _configuration["PayU:Key"];
            string salt = _configuration["PayU:Salt"];
            string paymentUrl = _configuration["PayU:PaymentUrl"];

            if (string.IsNullOrWhiteSpace(key) ||
                string.IsNullOrWhiteSpace(salt) ||
                string.IsNullOrWhiteSpace(paymentUrl))
            {
                return BadRequest("PayU configuration is missing.");
            }

            // 8. Generate transaction ID
            string txnid = "TRN" + Guid.NewGuid()
                .ToString("N")
                .Substring(0, 20);

            trainer.PayUTransactionId = txnid;

            await _context.SaveChangesAsync();

            // 9. Payment details
            string amountText = trainer.RegistrationAmount.Value.ToString(
                "0.00",
                CultureInfo.InvariantCulture);

            string productInfo = "Trainer Registration Fee";
            string firstName = trainer.CandidateName?.Trim() ?? "Trainer";
            string udf1 = trainer.Id.ToString();

            // 10. Generate PayU hash
            string hash = GeneratePayUHash(
                key,
                txnid,
                amountText,
                productInfo,
                firstName,
                email,
                udf1
            );

            // 11. Prepare PayU parameters
            var parameters = new Dictionary<string, string>
    {
        { "key", key },
        { "txnid", txnid },
        { "amount", amountText },
        { "productinfo", productInfo },
        { "firstname", firstName },
        { "email", email },
        { "phone", trainer.Mobile ?? "" },

        { "udf1", udf1 },
        { "udf2", "" },
        { "udf3", "" },
        { "udf4", "" },
        { "udf5", "" },
        { "udf6", "" },
        { "udf7", "" },
        { "udf8", "" },
        { "udf9", "" },
        { "udf10", "" },

        { "surl", Url.Action(
            "PayUTrainerResponse",
            "Trainer",
            new { area = "Trainer" },
            Request.Scheme) },

        { "furl", Url.Action(
            "PayUTrainerResponse",
            "Trainer",
            new { area = "Trainer" },
            Request.Scheme) },

        { "hash", hash }
    };

            // 12. Create checkout model
            var checkoutModel = new PayUTrainerCheckoutViewModel
            {
                PaymentUrl = paymentUrl,
                Parameters = parameters
            };

            // 13. Store checkout details in TempData
            TempData["PayUParameters"] =
                System.Text.Json.JsonSerializer.Serialize(checkoutModel);

            // 14. Redirect to GET checkout action
            return RedirectToAction(nameof(PayUTrainerCheckout));
        }

        [HttpGet]
        public IActionResult PayUTrainerCheckout()
        {
            var json = TempData["PayUParameters"] as string;

            if (string.IsNullOrWhiteSpace(json))
            {
                TempData["error"] = "Payment session expired. Please try again.";
                return RedirectToAction(nameof(ApplicationStatus));
            }

            var model =
                System.Text.Json.JsonSerializer
                .Deserialize<PayUTrainerCheckoutViewModel>(json);

            if (model == null ||
                string.IsNullOrWhiteSpace(model.PaymentUrl) ||
                model.Parameters == null ||
                model.Parameters.Count == 0)
            {
                TempData["error"] = "Invalid payment details.";
                return RedirectToAction(nameof(ApplicationStatus));
            }

            return View(model);
        }
        [AllowAnonymous]
        [HttpPost]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> PayUTrainerResponse()
        {
            var form = await Request.ReadFormAsync();

            string txnid = form["txnid"].ToString();
            string status = form["status"].ToString();
            string referenceId = form["mihpayid"].ToString();

            if (string.IsNullOrWhiteSpace(txnid))
                return BadRequest("Transaction ID missing.");

            var trainer = await _context.TrainerRegistration
                .FirstOrDefaultAsync(x => x.PayUTransactionId == txnid);

            if (trainer == null || !IsValidTrainerPayUHash(form))
            {
                TempData["ErrorMessage"] =
                    "Payment could not be verified. Please contact support if money was deducted.";

                return RedirectToAction(nameof(PaymentResponseError));
            }

            if (string.Equals(
                trainer.PaymentStatus,
                "Success",
                StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction(
                    nameof(PaymentResult),
                    new { txnid = txnid });
            }

            var amountOk = decimal.TryParse(
                form["amount"],
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out decimal paid
            ) && trainer.RegistrationAmount.HasValue
              && paid == trainer.RegistrationAmount.Value;

            if (status.Equals("success", StringComparison.OrdinalIgnoreCase)
                && amountOk)
            {
                trainer.PayUReferenceId = referenceId;
                trainer.PaymentStatus = "Success";
                trainer.PaymentDate = DateTime.Now;
               
            }
            else
            {
                trainer.PayUReferenceId = referenceId;

                trainer.PaymentStatus =
                    status.Equals("pending", StringComparison.OrdinalIgnoreCase)
                        ? "Pending"
                        : "Failed";
            }

            await _context.SaveChangesAsync();

            return RedirectToAction(
                nameof(PaymentResult),
                new { txnid = txnid });
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> PaymentResult(string txnid)
        {
            if (string.IsNullOrWhiteSpace(txnid))
                return RedirectToAction(nameof(PaymentResponseError));

            var trainer = await _context.TrainerRegistration
                .FirstOrDefaultAsync(x => x.PayUTransactionId == txnid);

            if (trainer == null)
                return RedirectToAction(nameof(PaymentResponseError));

            ViewBag.PaymentStatus = trainer.PaymentStatus ?? "Pending";

            ViewBag.PaymentMessage =
                trainer.PaymentStatus == "Success"
                    ? "Your payment has been received successfully. Finance verification is pending."
                    : trainer.PaymentStatus == "Failed"
                        ? "Your payment could not be completed. Please try again."
                        : "Your payment is being processed. Please check again later.";

            ViewBag.TransactionId = trainer.PayUTransactionId;
            ViewBag.ReferenceId = trainer.PayUReferenceId;

            return View();
        }

        private bool IsValidTrainerPayUHash(IFormCollection form)
        {
            var salt = _configuration["PayU:Salt"];
            var key = _configuration["PayU:Key"];

            string F(string n) => form[n].ToString();

            var sb = new StringBuilder();

            if (!string.IsNullOrEmpty(F("additionalCharges")))
                sb.Append(F("additionalCharges")).Append('|');

            sb.Append(salt).Append('|').Append(F("status")).Append('|');

            for (int i = 10; i >= 1; i--)
                sb.Append(F($"udf{i}")).Append('|');

            sb.Append(F("email")).Append('|')
              .Append(F("firstname")).Append('|')
              .Append(F("productinfo")).Append('|')
              .Append(F("amount")).Append('|')
              .Append(F("txnid")).Append('|')
              .Append(key);

            var computed = Convert.ToHexString(
                SHA512.HashData(Encoding.UTF8.GetBytes(sb.ToString())))
                .ToLowerInvariant();

            return string.Equals(
                computed,
                F("hash").ToLowerInvariant(),
                StringComparison.Ordinal);
        }


        
        private string GenerateVerifyPaymentHash(
       string key,
       string txnid,
       string salt)
        {
            string hashString =
                $"{key}|verify_payment|{txnid}|{salt}";

            using (var sha512 = SHA512.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(hashString);
                byte[] hashBytes = sha512.ComputeHash(bytes);

                return Convert.ToHexString(hashBytes).ToLowerInvariant();
            }
        }
        [AllowAnonymous]
        [HttpGet]
        public IActionResult PaymentResponseError()
        {
            ViewBag.PaymentStatus = "Pending";
            ViewBag.PaymentMessage = TempData["ErrorMessage"]?.ToString()
                ?? "Payment status could not be verified. Please contact support if money was deducted.";

            return View("PaymentResult");
        }
       
        //[HttpGet]
        //public async Task<IActionResult> Payment()
        //{
        //    var email = User.Identity?.Name;

        //    if (string.IsNullOrWhiteSpace(email))
        //        return RedirectToAction("Login", "Account");

        //    email = email.Trim().ToLowerInvariant();

        //    // 1. Get trainer registration
        //    var trainer = await _context.TrainerRegistration
        //        .FirstOrDefaultAsync(x =>
        //            x.Email != null &&
        //            x.Email.Trim().ToLower() == email);

        //    if (trainer == null)
        //        return NotFound("Trainer registration not found.");

        //    // 2. Check approval status
        //    if (!string.Equals(
        //        trainer.Status, "Approved",
        //        StringComparison.OrdinalIgnoreCase))
        //    {
        //        TempData["error"] = "Your registration is not approved.";
        //        return RedirectToAction(nameof(ApplicationStatus));
        //    }

        //    // 3. Check existing payment
        //    if (string.Equals(
        //        trainer.PaymentStatus, "Success",
        //        StringComparison.OrdinalIgnoreCase))
        //    {
        //        TempData["msg"] = "Payment already completed.";
        //        return RedirectToAction(nameof(ApplicationStatus));
        //    }

        //    // 4. Check screening success
        //    var screeningSuccess = await _context.ScreeningSchedule
        //        .AnyAsync(x =>
        //            x.TrainerRegistrationId == trainer.Id &&
        //            x.Status == "Success");

        //    if (!screeningSuccess)
        //    {
        //        TempData["error"] =
        //            "Payment is available only after successful screening.";

        //        return RedirectToAction(nameof(ApplicationStatus));
        //    }

        //    // 5. Get Job Role
        //    var jobRole = await _context.JobRoles
        //        .AsNoTracking()
        //        .FirstOrDefaultAsync(x => x.Id == trainer.JobRoleId);

        //    if (jobRole == null ||
        //        string.IsNullOrWhiteSpace(jobRole.JobRoleCategory))
        //    {
        //        return BadRequest("Job Role category not found.");
        //    }

        //    // 6. Determine registration purpose
        //    string purpose =
        //        string.Equals(
        //            trainer.RegistrationType,
        //            "New",
        //            StringComparison.OrdinalIgnoreCase)
        //        ? "NA"
        //        : trainer.RegistrationPurpose?.Trim() ?? "";

        //    // 7. Fetch amount from RegistrationFeeMaster
        //    var amount = await _context.RegistrationFeeMaster
        //        .AsNoTracking()
        //        .Where(x =>
        //            x.RegistrantCategory == trainer.RegistrantType &&
        //            x.RegistrationType == trainer.RegistrationType &&
        //            x.RegistrationPurpose == purpose &&
        //            x.JobRoleCategory == jobRole.JobRoleCategory &&
        //            x.IsActive)
        //        .Select(x => (decimal?)x.Amount)
        //        .SingleOrDefaultAsync();

        //    if (amount == null)
        //    {
        //        return BadRequest("Registration fee not configured.");
        //    }

        //    // 8. Use saved amount if available
        //    decimal payableAmount =
        //        trainer.RegistrationAmount ?? amount.Value;

        //    // 9. Display payment details
        //    ViewBag.TrainerName = trainer.CandidateName;
        //    ViewBag.RegistrationNo = trainer.RegistrationNo;
        //    ViewBag.RegistrationId = trainer.Id;
        //    ViewBag.Amount = payableAmount;

        //    return View();
        //}


        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> CompletePayment()
        //{
        //    var email = User.Identity?.Name;

        //    if (string.IsNullOrWhiteSpace(email))
        //        return RedirectToAction("Login", "Account");

        //    email = email.Trim().ToLowerInvariant();

        //    // 1. Get trainer
        //    var trainer = await _context.TrainerRegistration
        //        .FirstOrDefaultAsync(x =>
        //            x.Email != null &&
        //            x.Email.Trim().ToLower() == email);

        //    if (trainer == null)
        //        return NotFound("Trainer registration not found.");

        //    // 2. Check approval
        //    if (!string.Equals(
        //        trainer.Status, "Approved",
        //        StringComparison.OrdinalIgnoreCase))
        //    {
        //        TempData["error"] = "Registration is not approved.";
        //        return RedirectToAction(nameof(ApplicationStatus));
        //    }

        //    // 3. Prevent duplicate payment
        //    if (string.Equals(
        //        trainer.PaymentStatus, "Success",
        //        StringComparison.OrdinalIgnoreCase))
        //    {
        //        TempData["msg"] = "Payment already completed.";
        //        return RedirectToAction(nameof(ApplicationStatus));
        //    }

        //    // 4. Verify screening
        //    var screeningSuccess = await _context.ScreeningSchedule
        //        .AnyAsync(x =>
        //            x.TrainerRegistrationId == trainer.Id &&
        //            x.Status == "Success");

        //    if (!screeningSuccess)
        //    {
        //        TempData["error"] =
        //            "Payment cannot proceed before screening success.";

        //        return RedirectToAction(nameof(ApplicationStatus));
        //    }

        //    // 5. Get Job Role
        //    var jobRole = await _context.JobRoles
        //        .AsNoTracking()
        //        .FirstOrDefaultAsync(x => x.Id == trainer.JobRoleId);

        //    if (jobRole == null ||
        //        string.IsNullOrWhiteSpace(jobRole.JobRoleCategory))
        //    {
        //        return BadRequest("Job Role category not found.");
        //    }

        //    // 6. Determine purpose
        //    string purpose =
        //        string.Equals(
        //            trainer.RegistrationType,
        //            "New",
        //            StringComparison.OrdinalIgnoreCase)
        //        ? "NA"
        //        : trainer.RegistrationPurpose?.Trim() ?? "";

        //    // 7. Fetch fee from master table
        //    var amount = await _context.RegistrationFeeMaster
        //        .AsNoTracking()
        //        .Where(x =>
        //            x.RegistrantCategory == trainer.RegistrantType &&
        //            x.RegistrationType == trainer.RegistrationType &&
        //            x.RegistrationPurpose == purpose &&
        //            x.JobRoleCategory == jobRole.JobRoleCategory &&
        //            x.IsActive)
        //        .Select(x => (decimal?)x.Amount)
        //        .SingleOrDefaultAsync();

        //    if (amount == null)
        //    {
        //        return BadRequest("Registration fee not configured.");
        //    }

        //    // 8. Save registration amount permanently
        //    if (trainer.RegistrationAmount == null)
        //    {
        //        trainer.RegistrationAmount = amount.Value;
        //    }

        //    // 9. MOCK PAYMENT ONLY
        //    // Actual payment gateway verification is not implemented here.

        //    trainer.PaymentStatus = "Success";
        //    trainer.PaymentDate = DateTime.Now;
        //    trainer.PaymentVerified = false;
        //    trainer.UpdatedDate = DateTime.Now;

        //    await _context.SaveChangesAsync();

        //    TempData["msg"] =
        //        $"Payment of ₹{trainer.RegistrationAmount.Value:N2} completed successfully.";

        //    return RedirectToAction(nameof(ApplicationStatus));
        //}


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RaiseCertificateRequest()
        {
            var email = User.Identity?.Name;

            if (string.IsNullOrWhiteSpace(email))
            {
                return RedirectToAction("Login", "Account");
            }

            email = email.Trim();

            var trainer = await _context.TrainerRegistration
                .FirstOrDefaultAsync(x =>
                    x.Email != null &&
                    x.Email.Trim().ToLower() == email.ToLower());

            if (trainer == null)
            {
                TempData["error"] = "Trainer application not found.";
                return RedirectToAction(nameof(ApplicationStatus));
            }

            var batchMapping = await _context.BatchMasterTrainers
                .AsNoTracking()
                .Where(x => x.TrainerRegistrationId == trainer.Id)
                .OrderByDescending(x => x.Id)
                .FirstOrDefaultAsync();

            if (batchMapping == null || !batchMapping.ResultUploaded)
            {
                TempData["error"] =
                    "Certificate request cannot be raised because the result has not been uploaded.";

                return RedirectToAction(nameof(ApplicationStatus));
            }

            if (trainer.RaiseReq)
            {
                TempData["msg"] =
                    "Certificate request has already been raised.";

                return RedirectToAction(nameof(ApplicationStatus));
            }

            trainer.RaiseReq = true;
            trainer.UpdatedDate = DateTime.Now;

            await _context.SaveChangesAsync();

            TempData["msg"] =
                "Certificate request raised successfully.";

            return RedirectToAction(nameof(ApplicationStatus));
        }


        [HttpGet]
        public async Task<IActionResult> GetRegistrationFee(int id)
        {
            // 1. Get registration
            var registration = await _context.TrainerRegistration
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id);

            if (registration == null)
                return NotFound("Registration not found.");

            // 2. Check screening approval
            if (registration.Status != "Approved")
                return BadRequest("Registration is not approved for payment.");

            // 3. Get selected Job Role
            var jobRole = await _context.JobRoles
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == registration.JobRoleId);

            if (jobRole == null ||
                string.IsNullOrWhiteSpace(jobRole.JobRoleCategory))
                return BadRequest("Job Role category not found.");

            // 4. Determine registration purpose
            //string purpose = string.Equals(
            //    registration.RegistrationType,
            //    "New",
            //    StringComparison.OrdinalIgnoreCase)
            //    ? "NA"
            //    : registration.RegistrationPurpose ?? "";
            string purpose = registration.RegistrationPurpose?.Trim() ?? "";

            if (string.Equals(
                registration.RegistrationType,
                "New",
                StringComparison.OrdinalIgnoreCase))
            {
                purpose = "NA";
            }
            else if (string.Equals(
                purpose,
                "JobRoleUpgrade",
                StringComparison.OrdinalIgnoreCase))
            {
                purpose = "QP Addition";
            }
            else if (string.Equals(
                purpose,
                "CertificateRenewal",
                StringComparison.OrdinalIgnoreCase))
            {
                purpose = "Renewal";
            }

            // 5. Fetch fee from master table
            var fee = await _context.RegistrationFeeMaster
                .AsNoTracking()
                .Where(x =>
                    x.RegistrantCategory == registration.RegistrantType &&
                    x.RegistrationType == registration.RegistrationType &&
                    x.RegistrationPurpose == purpose &&
                    x.JobRoleCategory == jobRole.JobRoleCategory &&
                    x.IsActive)
                .Select(x => (decimal?)x.Amount)
                .FirstOrDefaultAsync();

            if (fee == null)
                return BadRequest("Registration fee not configured.");

            // 6. Return payment details
            return Json(new
            {
                success = true,
                registrationId = registration.Id,
                registrationNo = registration.RegistrationNo,
                candidateName = registration.CandidateName,
                registrationType = registration.RegistrationType,
                registrationPurpose = purpose,
                jobRoleCategory = jobRole.JobRoleCategory,
                amount = fee.Value
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GenerateTrainerPI()
        {
            // 1. Logged-in trainer email
            var email = User.Identity?.Name;

            if (string.IsNullOrWhiteSpace(email))
                return RedirectToAction("Login", "Account");

            email = email.Trim().ToLowerInvariant();

            // 2. Get trainer registration
            var trainer = await _context.TrainerRegistration
                .FirstOrDefaultAsync(x =>
                    x.Email != null &&
                    x.Email.Trim().ToLower() == email);

            if (trainer == null)
                return NotFound("Trainer registration not found.");

            // 3. Check approval
            if (!string.Equals(
                trainer.Status, "Approved",
                StringComparison.OrdinalIgnoreCase))
            {
                TempData["error"] = "Your registration is not approved.";
                return RedirectToAction(nameof(ApplicationStatus));
            }

            // 4. Check screening
            var screeningSuccess = await _context.ScreeningSchedule
                .AnyAsync(x =>
                    x.TrainerRegistrationId == trainer.Id &&
                    x.Status == "Success");

            if (!screeningSuccess)
            {
                TempData["error"] = "Successful screening is required.";
                return RedirectToAction(nameof(ApplicationStatus));
            }

            // 5. Check existing PI
            var existingInvoice = await _context.TrainerInvoices
                .FirstOrDefaultAsync(x =>
                    x.TrainerRegistrationId == trainer.Id);

            if (existingInvoice != null)
            {
                return RedirectToAction(
                    nameof(DownloadTrainerInvoice),
                    new { id = existingInvoice.Id });
            }

            // 6. Get Job Role Category
            var jobRole = await _context.JobRoles
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == trainer.JobRoleId);

            if (jobRole == null ||
                string.IsNullOrWhiteSpace(jobRole.JobRoleCategory))
            {
                TempData["error"] = "Job Role category not found.";
                return RedirectToAction(nameof(ApplicationStatus));
            }

            // 7. Registration Purpose
            //string purpose =
            //    string.Equals(
            //        trainer.RegistrationType,
            //        "New",
            //        StringComparison.OrdinalIgnoreCase)
            //    ? "NA"
            //    : trainer.RegistrationPurpose?.Trim() ?? "";
            // 7. Registration Purpose Mapping
            string purpose = trainer.RegistrationPurpose?.Trim() ?? "";

            if (string.Equals(
                trainer.RegistrationType,
                "New",
                StringComparison.OrdinalIgnoreCase))
            {
                purpose = "NA";
            }
            else if (string.Equals(
                purpose,
                "JobRoleUpgrade",
                StringComparison.OrdinalIgnoreCase))
            {
                purpose = "QP Addition";
            }
            else if (string.Equals(
                purpose,
                "CertificateRenewal",
                StringComparison.OrdinalIgnoreCase))
            {
                purpose = "Renewal";
            }

            // 8. Fetch amount from RegistrationFeeMaster
            var amount = await _context.RegistrationFeeMaster
                .AsNoTracking()
                .Where(x =>
                    x.RegistrantCategory == trainer.RegistrantType &&
                    x.RegistrationType == trainer.RegistrationType &&
                    x.RegistrationPurpose == purpose &&
                    x.JobRoleCategory == jobRole.JobRoleCategory &&
                    x.IsActive)
                .Select(x => (decimal?)x.Amount)
                .SingleOrDefaultAsync();

            if (!amount.HasValue || amount.Value <= 0)
            {
                TempData["error"] =
                    "Registration fee not configured in RegistrationFeeMaster.";

                return RedirectToAction(nameof(ApplicationStatus));
            }

            // 9. Create Trainer Invoice
            var invoice = new TrainerInvoice
            {
                InvoiceNumber = "TEMP",
                TrainerRegistrationId = trainer.Id,

                BaseAmount = amount.Value,
                TotalAmount = amount.Value,

                GeneratedOn = DateTime.Now,
                GeneratedBy = trainer.CandidateName,
                PdfFileName = null
            };

            _context.TrainerInvoices.Add(invoice);

            await _context.SaveChangesAsync();

            // 10. Generate Invoice Number
            var today = DateTime.Today;

            int startYear = today.Month >= 4
                ? today.Year
                : today.Year - 1;

            string financialYear =
                $"{startYear}-{(startYear + 1).ToString().Substring(2)}";

            invoice.InvoiceNumber =
                $"TSSC/TRN/{financialYear}/{invoice.Id:D5}";

            await _context.SaveChangesAsync();

            // 11. Redirect to PDF download
            return RedirectToAction(nameof(ApplicationStatus));
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> DownloadTrainerInvoice(int id)
        {
            // 1. Logged-in trainer
            var email = User.Identity?.Name;

            if (string.IsNullOrWhiteSpace(email))
                return Challenge();

            email = email.Trim().ToLowerInvariant();

            // 2. Fetch invoice with trainer details
            var invoice = await _context.TrainerInvoices
                .Include(x => x.TrainerRegistration)
                .FirstOrDefaultAsync(x =>
                    x.Id == id &&
                    x.TrainerRegistration != null &&
                    x.TrainerRegistration.Email != null &&
                    x.TrainerRegistration.Email.Trim().ToLower() == email);

            if (invoice == null)
                return NotFound();

            // 3. PDF folder path
            var folder = Path.Combine(
                _environment.WebRootPath,
                "uploads",
                "TrainerInvoices");

            if (!Directory.Exists(folder))
                Directory.CreateDirectory(folder);

            // 4. PDF filename
            var fileName = string.IsNullOrWhiteSpace(invoice.PdfFileName)
                ? $"PI-{invoice.InvoiceNumber.Replace('/', '-')}.pdf"
                : invoice.PdfFileName;

            var filePath = Path.Combine(folder, fileName);

            // 5. Check whether PDF already exists
            if (!System.IO.File.Exists(filePath))
            {
                var logo = Path.Combine(
                    _environment.WebRootPath,
                    "assets",
                    "images",
                    "logo.png");

                // Generate PDF using service
                var bytes = InvoicePdfBuilder.BuildTrainerInvoice(
                    invoice,
                    invoice.TrainerRegistration!,
                    logo);

                // Save PDF on server
                await System.IO.File.WriteAllBytesAsync(filePath, bytes);

                // Save filename in database
                invoice.PdfFileName = fileName;

                await _context.SaveChangesAsync();
            }

            // 6. Return PDF for viewing
            return PhysicalFile(
                filePath,
                "application/pdf",
                enableRangeProcessing: true);
        }


        [HttpGet]
        public async Task<IActionResult> EditForm()
        {
            // 1. Get logged-in trainer
            var currentUser = await _userManager.GetUserAsync(User);

            if (currentUser == null || string.IsNullOrWhiteSpace(currentUser.Email))
                return Challenge();

            string email = currentUser.Email.Trim().ToLower();

            // 2. Get rejected registration of logged-in trainer
            var registration = await _context.TrainerRegistration
                .FirstOrDefaultAsync(x =>
                    x.Email != null &&
                    x.Email.Trim().ToLower() == email &&
                    x.EmployeeApprovalStatus == "Rejected");

            if (registration == null)
            {
                TempData["error"] = "No rejected registration found.";
                return RedirectToAction(nameof(Registration));
            }

            // 3. Map registration details into ViewModel
            var model = new TrainerRegistrationViewModel
            {
                AadhaarCardNo=registration.AadhaarCardNo,
                RegistrationType = registration.RegistrationType,
                RegistrantType = registration.RegistrantType,
                TRID = registration.TRID,
                ARID = registration.ARID,
                RegistrationPurpose = registration.RegistrationPurpose,
                OldCertificateNo = registration.OldCertificateNo,
                //SIDHPortalRegistered = registration.SIDHPortalRegistered,

                CandidateName = registration.CandidateName,
                DateOfBirth = registration.DateOfBirth,
                Gender = registration.Gender,

                JobRoleId = registration.JobRoleId,
                TPId = registration.TPId,
                SPOCName = registration.SPOCName,
                SIDHApplied = registration.SIDHApplied,
                Scheme = registration.Scheme,

                Address = registration.Address,
                StateId = registration.StateId,
                DistrictId = registration.DistrictId,
                City = registration.City,
                Pincode = registration.Pincode,

                Email = registration.Email,
                Mobile = registration.Mobile,
                MobileVerified = registration.MobileVerified,

                ReferenceName = registration.ReferenceName,
                ReferenceDesignation = registration.ReferenceDesignation,
                ReferenceOrganization = registration.ReferenceOrganization,
                ReferenceEmail = registration.ReferenceEmail,
                ReferenceMobile = registration.ReferenceMobile,

                TermsAccepted = registration.TermsAccepted,
                AuthenticityAccepted = registration.AuthenticityAccepted
            };

            // 4. Load Qualifications
            var qualifications = await _context.TrainerRegistrationQualification
                .Where(x => x.TrainerRegistrationId == registration.Id)
                .ToListAsync();

            model.Qualifications = qualifications.Select(x => new TrainerQualificationVM
            {
                Qualification = x.Qualification,
                Board = x.Board,
                PassingYear = x.PassingYear,
                PercentageOrCGPA = x.PercentageOrCGPA
            }).ToList();

            // 5. Load Experiences
            var experiences = await _context.TrainerRegistrationExperience
                .Where(x => x.TrainerRegistrationId == registration.Id)
                .ToListAsync();

            model.Experiences = experiences.Select(x => new TrainerExperienceVM
            {
                OrganizationName = x.OrganizationName,
                Designation = x.Designation,
                FromDate = x.FromDate,
                ToDate = x.ToDate,
                Duration = x.Duration
            }).ToList();

            // 6. Load existing documents for displaying links in view
            var documents = await _context.TrainerRegistrationDocument
                .Where(x => x.TrainerRegistrationId == registration.Id)
                .ToListAsync();

            //ViewBag.AadhaarFilePath = documents
            //    .FirstOrDefault(x => x.DocumentType == "Aadhaar")?.FilePath;

            //ViewBag.PanFilePath = documents
            //    .FirstOrDefault(x => x.DocumentType == "PAN")?.FilePath;

            ViewBag.OldCertificateFilePath = registration.OldCertificateFilePath;
            ViewBag.PersonImage = registration.PersonImage;

            // 7. Registration ID and rejection remarks
            ViewBag.RegistrationId = registration.Id;
            ViewBag.RejectionRemarks = registration.EmployeeRemarks;
            ViewBag.QualificationFilePaths = qualifications
            .Select(x => x.FilePath)
            .ToList();

            ViewBag.ExperienceFilePaths = experiences
                .Select(x => x.FilePath)
                .ToList();

            // 8. Load dropdowns
            LoadDropdowns(model);

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditForm(int id, TrainerRegistrationViewModel model)
        {
            bool isAjaxRequest = string.Equals(
                Request.Headers["X-Requested-With"].ToString(),
                "XMLHttpRequest",
                StringComparison.OrdinalIgnoreCase
            );

            IActionResult ReturnValidationFailure()
            {
                if (isAjaxRequest)
                {
                    var errors = ModelState
                        .Where(x => x.Value?.Errors.Count > 0)
                        .SelectMany(x => x.Value!.Errors.Select(e => new
                        {
                            field = x.Key,
                            message = string.IsNullOrWhiteSpace(e.ErrorMessage)
                                ? "Invalid value."
                                : e.ErrorMessage
                        }))
                        .ToList();

                    return BadRequest(new
                    {
                        success = false,
                        errors
                    });
                }

                LoadDropdowns(model);
                return View(model);
            }

            // 1. GET LOGGED-IN TRAINER
            var currentUser = await _userManager.GetUserAsync(User);

            if (currentUser == null || string.IsNullOrWhiteSpace(currentUser.Email))
                return Challenge();

            string email = currentUser.Email.Trim().ToLowerInvariant();

            // 2. FETCH ONLY THIS TRAINER'S REJECTED REGISTRATION
            var registration = await _context.TrainerRegistration
                .FirstOrDefaultAsync(x =>
                    x.Id == id &&
                    x.Email != null &&
                    x.Email.Trim().ToLower() == email &&
                    x.EmployeeApprovalStatus == "Rejected");

            if (registration == null)
            {
                if (isAjaxRequest)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "Registration not found or it is not available for editing."
                    });
                }

                return NotFound();
            }

            // 3. VALIDATIONS
            if (model.SIDHApplied != "Yes")
            {
                ModelState.AddModelError(
                    nameof(model.SIDHApplied),
                    "Applying for a Training Request on SIDH is mandatory."
                );
            }

            if (model.Qualifications == null || !model.Qualifications.Any())
            {
                ModelState.AddModelError(
                    nameof(model.Qualifications),
                    "At least one Qualification is required."
                );
            }

            if (model.Experiences == null || !model.Experiences.Any())
            {
                ModelState.AddModelError(
                    nameof(model.Experiences),
                    "At least one Experience is required."
                );
            }

            // Old certificate number is required for Existing registration.
            bool isExistingRegistration = string.Equals(
                model.RegistrationType,
                "Existing",
                StringComparison.OrdinalIgnoreCase
            );


            bool isQPAddition = isExistingRegistration &&
                model.RegistrationPurpose == "JobRoleUpgrade";

            bool isReCertification = isExistingRegistration &&
                model.RegistrationPurpose == "CertificateRenewal";

            TrainerRegistration? oldCertificateRegistration = null;

            // Old Certificate Number se previous registration fetch karein
            if (isQPAddition || isReCertification)
            {
                oldCertificateRegistration = await _context.TrainerRegistration
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x =>
                        x.CertificateNo == model.OldCertificateNo.Trim());

                if (oldCertificateRegistration == null)
                {
                    ModelState.AddModelError(
                        nameof(model.OldCertificateNo),
                        "Invalid Old Certificate Number."
                    );
                }
                else if (isReCertification)
                {
                    // Re-Certification mein old JobRoleId hi save hoga
                    model.JobRoleId = oldCertificateRegistration.JobRoleId;
                }
            }


            if (isExistingRegistration &&
                string.IsNullOrWhiteSpace(model.OldCertificateNo))
            {
                ModelState.AddModelError(
                    nameof(model.OldCertificateNo),
                    "Old Certificate Number is required."
                );
            }

            // PDF validation helper
            void ValidatePdf(IFormFile? file, string fieldName)
            {
                if (file == null || file.Length == 0)
                    return;

                string extension = Path.GetExtension(file.FileName)
                    .ToLowerInvariant();

                if (extension != ".pdf")
                {
                    ModelState.AddModelError(fieldName, "Only PDF files are allowed.");
                }

                if (file.Length > 5 * 1024 * 1024)
                {
                    ModelState.AddModelError(fieldName, "File size must not exceed 5 MB.");
                }
            }

           // ValidatePdf(model.AadhaarFile, nameof(model.AadhaarFile));
           // ValidatePdf(model.PanCardFile, nameof(model.PanCardFile));
            ValidatePdf(model.OldCertificateFile, nameof(model.OldCertificateFile));

            if (model.Qualifications != null)
            {
                for (int i = 0; i < model.Qualifications.Count; i++)
                {
                    ValidatePdf(
                        model.Qualifications[i].File,
                        $"Qualifications[{i}].File"
                    );
                }
            }

            if (model.Experiences != null)
            {
                for (int i = 0; i < model.Experiences.Count; i++)
                {
                    ValidatePdf(
                        model.Experiences[i].File,
                        $"Experiences[{i}].File"
                    );
                }
            }

            // Photograph validation
            if (model.PersonImageFile != null && model.PersonImageFile.Length > 0)
            {
                string extension = Path.GetExtension(model.PersonImageFile.FileName)
                    .ToLowerInvariant();

                if (!new[] { ".jpg", ".jpeg", ".png" }.Contains(extension))
                {
                    ModelState.AddModelError(
                        nameof(model.PersonImageFile),
                        "Only JPG, JPEG and PNG images are allowed."
                    );
                }

                if (model.PersonImageFile.Length > 5 * 1024 * 1024)
                {
                    ModelState.AddModelError(
                        nameof(model.PersonImageFile),
                        "Image size must not exceed 5 MB."
                    );
                }
            }

            if (!ModelState.IsValid)
                return ReturnValidationFailure();

            // 4. START TRANSACTION
            using var transaction = await _context.Database.BeginTransactionAsync();

            var uploadedFiles = new List<string>();

            try
            {
                // 5. UPDATE MAIN REGISTRATION DETAILS
                registration.RegistrationType = model.RegistrationType;
                registration.RegistrantType = model.RegistrantType;
                registration.TRID = model.TRID;
                registration.ARID = model.ARID;
                registration.RegistrationPurpose = model.RegistrationPurpose;

                registration.OldCertificateNo = isExistingRegistration
                    ? model.OldCertificateNo?.Trim()
                    : null;

               // registration.SIDHPortalRegistered = model.SIDHPortalRegistered;

                registration.CandidateName = model.CandidateName;
                registration.DateOfBirth = model.DateOfBirth;
                registration.Gender = model.Gender;

                registration.JobRoleId = model.JobRoleId;
                registration.TPId = model.TPId;
                registration.SPOCName = model.SPOCName;
                registration.SIDHApplied = model.SIDHApplied;
                registration.Scheme = model.Scheme;

                registration.Address = model.Address;
                registration.StateId = model.StateId;
                registration.DistrictId = model.DistrictId;
                registration.City = model.City;
                registration.Pincode = model.Pincode;

                registration.Mobile = model.Mobile;
                registration.MobileVerified = model.MobileVerified;

                registration.ReferenceName = model.ReferenceName;
                registration.ReferenceDesignation = model.ReferenceDesignation;
                registration.ReferenceOrganization = model.ReferenceOrganization;
                registration.ReferenceEmail = model.ReferenceEmail;
                registration.ReferenceMobile = model.ReferenceMobile;

                registration.TermsAccepted = model.TermsAccepted;
                registration.AuthenticityAccepted = model.AuthenticityAccepted;

                registration.DeclarationDate = DateTime.Now;

                // Registration goes back for review
                registration.Status = "Pending";
                registration.EmployeeApprovalStatus = "Pending";
                registration.EmployeeRemarks = null;
                registration.EmployeeReviewedBy = null;
                registration.EmployeeReviewedOn = null;
                registration.AadhaarCardNo = model.AadhaarCardNo?.Trim();
                // 6. UPLOAD FOLDER
                string uploadFolder = Path.Combine(
                    _environment.WebRootPath,
                    "uploads",
                    "trainer-registration",
                    registration.Id.ToString()
                );

                if (!Directory.Exists(uploadFolder))
                    Directory.CreateDirectory(uploadFolder);

                // 7. OLD CERTIFICATE
                // Keep existing file if no new file is uploaded.
                if (isExistingRegistration &&
                    model.OldCertificateFile != null &&
                    model.OldCertificateFile.Length > 0)
                {
                    registration.OldCertificateFilePath = await SavePdfFile(
                        model.OldCertificateFile,
                        uploadFolder,
                        uploadedFiles
                    );
                }
                else if (!isExistingRegistration)
                {
                    registration.OldCertificateFilePath = null;
                }

                // 8. AADHAAR AND PAN DOCUMENTS
                //var existingDocuments = await _context.TrainerRegistrationDocument
                //    .Where(x => x.TrainerRegistrationId == registration.Id)
                //    .ToListAsync();

                //async Task UpdateDocument(IFormFile? file, string documentType)
                //{
                //    if (file == null || file.Length == 0)
                //        return;

                //    string filePath = await SavePdfFile(
                //        file,
                //        uploadFolder,
                //        uploadedFiles
                //    );

                //    var document = existingDocuments
                //        .FirstOrDefault(x => x.DocumentType == documentType);

                //    if (document == null)
                //    {
                //        document = new TrainerRegistrationDocument
                //        {
                //            TrainerRegistrationId = registration.Id,
                //            DocumentType = documentType,
                //            CreatedDate = DateTime.Now
                //        };

                //        _context.TrainerRegistrationDocument.Add(document);
                //    }

                //    document.FileName = Path.GetFileName(file.FileName);
                //    document.FilePath = filePath;
                //    document.ContentType = file.ContentType;
                //    document.FileSize = file.Length;
                //    document.VerificationStatus = "Pending";
                //}

                //await UpdateDocument(model.AadhaarFile, "Aadhaar");
               // await UpdateDocument(model.PanCardFile, "PAN");

                // 9. PHOTOGRAPH
                if (model.PersonImageFile != null &&
                    model.PersonImageFile.Length > 0)
                {
                    string extension = Path.GetExtension(
                        model.PersonImageFile.FileName
                    ).ToLowerInvariant();

                    string imageFileName =
                        $"Photograph_{Guid.NewGuid():N}{extension}";

                    string imagePhysicalPath = Path.Combine(
                        uploadFolder,
                        imageFileName
                    );

                    using (var stream = new FileStream(
                        imagePhysicalPath,
                        FileMode.Create))
                    {
                        await model.PersonImageFile.CopyToAsync(stream);
                    }

                    uploadedFiles.Add(imagePhysicalPath);

                    registration.PersonImage = Path.Combine(
                        "uploads",
                        "trainer-registration",
                        registration.Id.ToString(),
                        imageFileName
                    ).Replace("\\", "/");
                }

                // 10. QUALIFICATIONS
                var oldQualifications = await _context.TrainerRegistrationQualification
                    .Where(x => x.TrainerRegistrationId == registration.Id)
                    .OrderBy(x => x.Id)
                    .ToListAsync();

                var updatedQualifications =
                    new List<TrainerRegistrationQualification>();

                if (model.Qualifications != null)
                {
                    for (int i = 0; i < model.Qualifications.Count; i++)
                    {
                        var item = model.Qualifications[i];

                        if (string.IsNullOrWhiteSpace(item.Qualification) &&
                            string.IsNullOrWhiteSpace(item.Board) &&
                            string.IsNullOrWhiteSpace(item.PassingYear) &&
                            string.IsNullOrWhiteSpace(item.PercentageOrCGPA) &&
                            (item.File == null || item.File.Length == 0))
                        {
                            continue;
                        }

                        // Preserve previous file by row index if no new file is uploaded.
                        var oldItem = i < oldQualifications.Count
                            ? oldQualifications[i]
                            : null;

                        string? fileName = oldItem?.FileName;
                        string? filePath = oldItem?.FilePath;

                        if (item.File != null && item.File.Length > 0)
                        {
                            filePath = await SavePdfFile(
                                item.File,
                                uploadFolder,
                                uploadedFiles
                            );

                            fileName = Path.GetFileName(item.File.FileName);
                        }

                        var qualification = new TrainerRegistrationQualification
                        {
                            TrainerRegistrationId = registration.Id,
                            Qualification = item.Qualification,
                            Board = item.Board,
                            PassingYear = item.PassingYear,
                            PercentageOrCGPA = item.PercentageOrCGPA,
                            FileName = fileName,
                            FilePath = filePath,
                            CreatedDate = oldItem?.CreatedDate ?? DateTime.Now
                        };

                        updatedQualifications.Add(qualification);
                    }
                }

                _context.TrainerRegistrationQualification.RemoveRange(oldQualifications);
                await _context.TrainerRegistrationQualification.AddRangeAsync(updatedQualifications);

                // 11. EXPERIENCES
                var oldExperiences = await _context.TrainerRegistrationExperience
                    .Where(x => x.TrainerRegistrationId == registration.Id)
                    .OrderBy(x => x.Id)
                    .ToListAsync();

                var updatedExperiences =
                    new List<TrainerRegistrationExperience>();

                if (model.Experiences != null)
                {
                    for (int i = 0; i < model.Experiences.Count; i++)
                    {
                        var item = model.Experiences[i];

                        if (string.IsNullOrWhiteSpace(item.OrganizationName) &&
                            string.IsNullOrWhiteSpace(item.Designation) &&
                            item.FromDate == null &&
                            item.ToDate == null &&
                            string.IsNullOrWhiteSpace(item.Duration) &&
                            (item.File == null || item.File.Length == 0))
                        {
                            continue;
                        }

                        var oldItem = i < oldExperiences.Count
                            ? oldExperiences[i]
                            : null;

                        string? fileName = oldItem?.FileName;
                        string? filePath = oldItem?.FilePath;

                        if (item.File != null && item.File.Length > 0)
                        {
                            filePath = await SavePdfFile(
                                item.File,
                                uploadFolder,
                                uploadedFiles
                            );

                            fileName = Path.GetFileName(item.File.FileName);
                        }

                        var experience = new TrainerRegistrationExperience
                        {
                            TrainerRegistrationId = registration.Id,
                            OrganizationName = item.OrganizationName,
                            Designation = item.Designation,
                            FromDate = item.FromDate,
                            ToDate = item.ToDate,
                            Duration = item.Duration,
                            FileName = fileName,
                            FilePath = filePath,
                            CreatedDate = oldItem?.CreatedDate ?? DateTime.Now
                        };

                        updatedExperiences.Add(experience);
                    }
                }

                _context.TrainerRegistrationExperience.RemoveRange(oldExperiences);
                await _context.TrainerRegistrationExperience.AddRangeAsync(updatedExperiences);

                // 12. SAVE AND COMMIT
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                // 13. SUCCESS RESPONSE
                TempData["msg"] = "Registration resubmitted successfully.";

                if (isAjaxRequest)
                {
                    return Json(new
                    {
                        success = true,
                        redirectUrl = Url.Action(
                            nameof(EditForm),
                            "Trainer",
                            new { area = "Trainer" }
                        )
                    });
                }

                return RedirectToAction(nameof(EditForm));
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();

                // Delete newly uploaded files if saving failed.
                foreach (var file in uploadedFiles)
                {
                    try
                    {
                        if (System.IO.File.Exists(file))
                            System.IO.File.Delete(file);
                    }
                    catch
                    {
                        // Ignore cleanup errors.
                    }
                }

                _logger.LogError(ex, "Trainer registration resubmission failed.");

                ModelState.AddModelError(
                    string.Empty,
                    "Something went wrong while resubmitting your registration."
                );

                return ReturnValidationFailure();
            }
        }



        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendEmailOtp(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return Json(new { success = false, message = "Please enter email." });

            email = email.Trim().ToLowerInvariant();

            if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute()
                .IsValid(email))
            {
                return Json(new { success = false, message = "Invalid email address." });
            }

            // Check duplicate email
            bool emailExists = await _context.TrainerRegistration
                .AnyAsync(x => x.Email != null && x.Email.ToLower() == email);

            if (emailExists)
                return Json(new { success = false, message = "This email is already registered." });

            // Get latest OTP
            var previousOtp = await _context.Set<EmailOtpVerification>()
      .Where(x => x.Email == email)
      .OrderByDescending(x => x.Id)
      .FirstOrDefaultAsync();

            // Resend cooldown: 30 seconds
            if (previousOtp != null &&
                previousOtp.CreatedDate.AddSeconds(30) > DateTime.Now)
            {
                return Json(new
                {
                    success = false,
                    message = "Please wait 30 seconds before requesting another OTP."
                });
            }

            // Invalidate previous OTP
            if (previousOtp != null)
            {
                previousOtp.IsVerified = false;
            }

            // Generate secure 6-digit OTP
            string otp = System.Security.Cryptography.RandomNumberGenerator
                .GetInt32(100000, 1000000).ToString();

            var otpRecord = new EmailOtpVerification
            {
                Email = email,
                OTP = otp,
                ExpiryTime = DateTime.Now.AddMinutes(5),
                IsVerified = false,
                Attempts = 0,
                CreatedDate = DateTime.Now
            };

            _context.EmailOtpVerifications.Add(otpRecord);
            await _context.SaveChangesAsync();

            try
            {
                string templatePath = Path.Combine(
                    _environment.WebRootPath,
                    "EmailTemplates",
                    "EmailOtp.html"
                );

                if (!System.IO.File.Exists(templatePath))
                {
                    _logger.LogError("OTP Template not found: {Path}", templatePath);

                    return Json(new
                    {
                        success = false,
                        message = "OTP email template not found."
                    });
                }

                var replacements = new Dictionary<string, string>
    {
        { "OTP", otp },
        { "ExpiryMinutes", "5" }
    };

                string result = await _emailService.SendEmailAsync(
                    email,
                    "Email Verification OTP - TSSC",
                    templatePath,
                    replacements
                );

                if (result != "True")
                {
                    _logger.LogError(
                        "OTP Email failed. Service returned: {Result}",
                        result
                    );

                    return Json(new
                    {
                        success = false,
                        message = "OTP email could not be sent. Please check logs."
                    });
                }

                return Json(new
                {
                    success = true,
                    message = "OTP sent successfully to your email."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "OTP email sending error.");

                return Json(new
                {
                    success = false,
                    message = "OTP email sending failed."
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyEmailOtp(string email, string otp)
        {
            email = email?.Trim().ToLowerInvariant() ?? "";
            otp = otp?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(email) ||
                !System.Text.RegularExpressions.Regex.IsMatch(otp, @"^\d{6}$"))
            {
                return Json(new
                {
                    success = false,
                    message = "Please enter a valid 6-digit OTP."
                });
            }

            // Get latest OTP only
            var otpRecord = await _context.EmailOtpVerifications
                .Where(x => x.Email == email)
                .OrderByDescending(x => x.Id)
                .FirstOrDefaultAsync();

            if (otpRecord == null || otpRecord.IsVerified)
            {
                return Json(new
                {
                    success = false,
                    message = "Please request a new OTP."
                });
            }

            if (otpRecord.ExpiryTime < DateTime.Now)
            {
                return Json(new
                {
                    success = false,
                    message = "OTP has expired. Please resend OTP."
                });
            }

            if (otpRecord.Attempts >= 5)
            {
                return Json(new
                {
                    success = false,
                    message = "Maximum attempts reached. Please request a new OTP."
                });
            }

            otpRecord.Attempts++;

            if (otpRecord.OTP != otp)
            {
                await _context.SaveChangesAsync();

                return Json(new
                {
                    success = false,
                    message = "Incorrect OTP. Please try again."
                });
            }

            otpRecord.IsVerified = true;

            await _context.SaveChangesAsync();

            return Json(new
            {
                success = true,
                message = "Email verified successfully."
            });
        }
        [HttpGet]
        public async Task<IActionResult> GetJobRoleByCertificateNo(string certificateNo)
        {
            if (string.IsNullOrWhiteSpace(certificateNo))
            {
                return Json(new
                {
                    success = false,
                    message = "Please enter Old Certificate No."
                });
            }

            var trainer = await _context.TrainerRegistration
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.CertificateNo == certificateNo.Trim());

            if (trainer == null)
            {
                return Json(new
                {
                    success = false,
                    message = "Certificate No. not found."
                });
            }

            var jobRole = await _context.JobRoles
                .AsNoTracking()
                .Where(x => x.Id == trainer.JobRoleId)
                .Select(x => new
                {
                    x.Id,
                    x.JobRoleTitle
                })
                .FirstOrDefaultAsync();

            if (jobRole == null)
            {
                return Json(new
                {
                    success = false,
                    message = "Job Role not found."
                });
            }

            return Json(new
            {
                success = true,
                jobRoleId = jobRole.Id,
                jobRoleName = jobRole.JobRoleTitle
            });
        }
    }
}
